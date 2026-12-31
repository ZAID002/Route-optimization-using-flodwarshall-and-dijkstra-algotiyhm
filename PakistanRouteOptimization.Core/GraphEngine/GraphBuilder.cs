using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.GraphEngine;

/// <summary>
/// Builds dynamic weighted subgraphs directly from PakistanDistribution.db.
/// Never loads all 2.25M customer distances into memory or fabricates Head Office distances.
/// </summary>
public sealed class GraphBuilder
{
    private readonly BranchRepository _branchRepo;
    private readonly CustomerRepository _customerRepo;
    private readonly DistanceRepository _distanceRepo;

    public GraphBuilder(DatabaseContext context)
    {
        _branchRepo = new BranchRepository(context);
        _customerRepo = new CustomerRepository(context);
        _distanceRepo = new DistanceRepository(context);
    }

    public NetworkGraph BuildGraph(GraphSelectionCriteria criteria)
    {
        var adjacency = new AdjacencyList();
        var network = new NetworkGraph
        {
            Mode = criteria.Mode,
            Graph = adjacency
        };

        var branches = ResolveBranches(criteria);
        var customers = ResolveCustomers(criteria, branches);

        // 1. Head Office Node (Mode A or Custom with IncludeHeadOffice)
        bool useHeadOffice = criteria.IncludeHeadOffice || criteria.Mode == GraphSelectionMode.ModeA_HeadOfficeToBranches;
        HeadOfficeProfile? hoProfile = null;
        if (useHeadOffice)
        {
            hoProfile = _distanceRepo.GetHeadOfficeProfile();
            adjacency.AddNode(new GraphNode
            {
                NodeId = hoProfile.HeadOfficeId,
                Name = hoProfile.Name,
                NodeType = GraphNodeType.HeadOffice,
                CityHub = hoProfile.CityHub,
                DatabaseSourceId = hoProfile.HeadOfficeId,
                Latitude = hoProfile.Latitude,
                Longitude = hoProfile.Longitude,
                IsSynthetic = false,
                RecordStatus = hoProfile.IsConfigured ? "Configured Head Office" : "Unconfigured Head Office"
            });

            if (!hoProfile.IsConfigured)
                network.Warnings.Add("Head Office profile is not configured yet.");
        }

        // 2. Branch Nodes
        foreach (var b in branches)
        {
            adjacency.AddNode(new GraphNode
            {
                NodeId = b.BranchId,
                Name = b.BranchName,
                NodeType = GraphNodeType.Branch,
                CityHub = b.CityHub,
                DatabaseSourceId = b.BranchId,
                Latitude = b.Latitude,
                Longitude = b.Longitude,
                IsSynthetic = b.IsSynthetic,
                RecordStatus = b.RecordStatus
            });
        }

        // 3. Customer Nodes
        foreach (var c in customers)
        {
            adjacency.AddNode(new GraphNode
            {
                NodeId = c.CustomerId,
                Name = c.CustomerName,
                NodeType = GraphNodeType.Customer,
                CityHub = c.CityHub,
                DatabaseSourceId = c.CustomerId,
                Latitude = c.Latitude,
                Longitude = c.Longitude,
                IsSynthetic = c.IsSynthetic,
                RecordStatus = c.RecordStatus
            });
        }

        // 4. Head Office -> Branch Edges (from HeadOfficeConnections only; never invented)
        var branchIdList = branches.Select(b => b.BranchId).ToList();
        var branchIdSet = new HashSet<string>(branchIdList, StringComparer.OrdinalIgnoreCase);

        if (useHeadOffice && hoProfile is not null)
        {
            var hoConns = _distanceRepo.GetHeadOfficeConnections(hoProfile.HeadOfficeId)
                .Where(c => branchIdSet.Contains(c.BranchId))
                .ToList();

            if (hoConns.Count == 0)
            {
                network.Warnings.Add("Head Office has no configured connections to the selected branches in HeadOfficeConnections.");
            }
            else
            {
                foreach (var hc in hoConns)
                {
                    adjacency.AddUndirectedEdge(
                        hoProfile.HeadOfficeId,
                        hc.BranchId,
                        hc.DistanceKm,
                        GraphEdgeType.HeadOfficeToBranch,
                        hc.DistanceSource,
                        DistanceStatus.UserConfigured);
                }
            }
        }

        // 5. Branch -> Branch Edges
        if (criteria.IncludeBranchToBranchEdges && branchIdList.Count > 1)
        {
            var bbEdges = _distanceRepo.GetBranchDistancesForSubset(branchIdList);
            AddFilteredEdges(adjacency, bbEdges, GraphEdgeType.BranchToBranch, DistanceStatus.EstimatedHaversine125, criteria.MaxNeighborsPerNode);
        }

        // 6. Branch -> Customer Edges
        var customerIdList = customers.Select(c => c.CustomerId).ToList();
        if (criteria.IncludeBranchToCustomerEdges && branchIdList.Count > 0 && customerIdList.Count > 0)
        {
            if (criteria.OnlyAssignedBranchCustomerEdges)
            {
                foreach (var c in customers)
                {
                    if (branchIdSet.Contains(c.AssignedBranch) && c.AssignedDistanceKm.HasValue)
                    {
                        adjacency.AddUndirectedEdge(
                            c.AssignedBranch,
                            c.CustomerId,
                            c.AssignedDistanceKm.Value,
                            GraphEdgeType.BranchToCustomer,
                            "Customers.Assigned_distance_km",
                            DistanceStatus.EstimatedHaversine125);
                    }
                }
            }
            else
            {
                var bcEdges = _distanceRepo.GetBranchCustomerDistancesForSubset(branchIdList, customerIdList);
                foreach (var e in bcEdges)
                {
                    adjacency.AddUndirectedEdge(
                        e.SourceId,
                        e.DestinationId,
                        e.DistanceKm,
                        GraphEdgeType.BranchToCustomer,
                        e.SourceDataset,
                        DistanceStatus.EstimatedHaversine125);
                }
            }
        }

        // 7. Customer -> Customer Edges
        if (criteria.IncludeCustomerToCustomerEdges && customerIdList.Count > 1)
        {
            if (customerIdList.Count > 150)
            {
                network.Warnings.Add($"Large customer selection ({customerIdList.Count} customers): SQLite query may return many edges. Consider narrowing by branch or city hub.");
            }

            var ccEdges = _distanceRepo.GetCustomerDistancesForSubset(customerIdList);
            AddFilteredEdges(adjacency, ccEdges, GraphEdgeType.CustomerToCustomer, DistanceStatus.EstimatedHaversine125, criteria.MaxNeighborsPerNode);
        }

        return new NetworkGraph
        {
            Mode = criteria.Mode,
            Graph = adjacency,
            Summary = $"{criteria.Mode}: {adjacency.VertexCount} vertices, {adjacency.DirectedEdgeCount} directed edges"
        }.WithWarnings(network.Warnings);
    }

    private List<Branch> ResolveBranches(GraphSelectionCriteria criteria)
    {
        if (criteria.Mode == GraphSelectionMode.ModeD_CustomerToCustomer && criteria.BranchIds.Count == 0)
            return [];

        var allBranches = _branchRepo.GetAll(criteria.CityHubFilter);
        if (criteria.BranchIds.Count > 0)
        {
            var wanted = new HashSet<string>(criteria.BranchIds, StringComparer.OrdinalIgnoreCase);
            return allBranches.Where(b => wanted.Contains(b.BranchId)).ToList();
        }

        if (criteria.Mode == GraphSelectionMode.ModeE_CustomNetwork && criteria.BranchIds.Count == 0 && string.IsNullOrWhiteSpace(criteria.CityHubFilter))
            return [];

        return allBranches.ToList();
    }

    private List<Customer> ResolveCustomers(GraphSelectionCriteria criteria, List<Branch> resolvedBranches)
    {
        if (criteria.Mode is GraphSelectionMode.ModeA_HeadOfficeToBranches or GraphSelectionMode.ModeB_BranchToBranch)
            return [];

        if (criteria.CustomerIds.Count > 0)
        {
            var wanted = new HashSet<string>(criteria.CustomerIds, StringComparer.OrdinalIgnoreCase);
            return _customerRepo.Query(limit: 2000).Where(c => wanted.Contains(c.CustomerId)).ToList();
        }

        if (criteria.Mode == GraphSelectionMode.ModeC_BranchToCustomers)
        {
            if (resolvedBranches.Count == 0) return [];
            var brIds = new HashSet<string>(resolvedBranches.Select(b => b.BranchId), StringComparer.OrdinalIgnoreCase);
            return _customerRepo.Query(cityHub: criteria.CityHubFilter, limit: 2000)
                .Where(c => brIds.Contains(c.AssignedBranch))
                .ToList();
        }

        if (criteria.Mode == GraphSelectionMode.ModeD_CustomerToCustomer && !string.IsNullOrWhiteSpace(criteria.CityHubFilter))
        {
            return _customerRepo.Query(cityHub: criteria.CityHubFilter, limit: 200).ToList();
        }

        return [];
    }

    private static void AddFilteredEdges(
        AdjacencyList adjacency,
        IReadOnlyList<DistanceEntry> edges,
        GraphEdgeType edgeType,
        DistanceStatus status,
        int? maxNeighborsPerNode)
    {
        if (!maxNeighborsPerNode.HasValue || maxNeighborsPerNode.Value <= 0)
        {
            foreach (var e in edges)
            {
                adjacency.AddDirectedEdge(new GraphEdge
                {
                    SourceNodeId = e.SourceId,
                    DestinationNodeId = e.DestinationId,
                    DistanceKm = e.DistanceKm,
                    EdgeType = edgeType,
                    SourceDataset = e.SourceDataset,
                    DistanceStatus = status
                });
            }
            return;
        }

        int k = maxNeighborsPerNode.Value;
        foreach (var grp in edges.GroupBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var e in grp.OrderBy(x => x.DistanceKm).Take(k))
            {
                adjacency.AddUndirectedEdge(e.SourceId, e.DestinationId, e.DistanceKm, edgeType, e.SourceDataset, status);
            }
        }
    }
}

internal static class NetworkGraphExtensions
{
    public static NetworkGraph WithWarnings(this NetworkGraph g, IEnumerable<string> warnings)
    {
        g.Warnings.AddRange(warnings);
        return g;
    }
}
