namespace PakistanRouteOptimization.Core.GraphEngine;

public sealed class GraphSelectionCriteria
{
    public GraphSelectionMode Mode { get; set; } = GraphSelectionMode.ModeB_BranchToBranch;
    public string? CityHubFilter { get; set; }
    public bool IncludeHeadOffice { get; set; }
    public List<string> BranchIds { get; set; } = [];
    public List<string> CustomerIds { get; set; } = [];
    public bool IncludeBranchToBranchEdges { get; set; } = true;
    public bool IncludeBranchToCustomerEdges { get; set; } = true;
    public bool IncludeCustomerToCustomerEdges { get; set; } = false;
    public bool OnlyAssignedBranchCustomerEdges { get; set; } = false;
    /// <summary>
    /// Optional K-nearest neighbor edge pruning per edge type so users can explore sparse vs complete topologies.
    /// Null means load all valid database edges between selected vertices.
    /// </summary>
    public int? MaxNeighborsPerNode { get; set; }
}

public sealed class SubgraphDistanceMatrix
{
    public string[] NodeIds { get; init; } = [];
    public Dictionary<string, int> IndexById { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public double[,] Matrix { get; init; } = new double[0, 0];
    public int[,] NextHop { get; init; } = new int[0, 0];
    public int VertexCount => NodeIds.Length;
}

/// <summary>
/// Builds a V x V distance matrix and next-hop predecessor matrix from a selected NetworkGraph.
/// Uses +Infinity for missing/unavailable edges and 0 on the main diagonal.
/// </summary>
public static class DistanceMatrixBuilder
{
    public static SubgraphDistanceMatrix BuildMatrix(AdjacencyList adjacency)
    {
        var nodes = adjacency.Nodes.OrderBy(n => n.NodeId, StringComparer.OrdinalIgnoreCase).Select(n => n.NodeId).ToArray();
        int n = nodes.Length;
        var indexById = new Dictionary<string, int>(n, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < n; i++) indexById[nodes[i]] = i;

        var dist = new double[n, n];
        var next = new int[n, n];

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                if (i == j)
                {
                    dist[i, j] = 0.0;
                    next[i, j] = i;
                }
                else
                {
                    dist[i, j] = double.PositiveInfinity;
                    next[i, j] = -1;
                }
            }
        }

        foreach (var edge in adjacency.GetAllDirectedEdges())
        {
            if (indexById.TryGetValue(edge.SourceNodeId, out int u) &&
                indexById.TryGetValue(edge.DestinationNodeId, out int v) &&
                edge.DistanceKm < dist[u, v])
            {
                dist[u, v] = edge.DistanceKm;
                next[u, v] = v;
            }
        }

        return new SubgraphDistanceMatrix
        {
            NodeIds = nodes,
            IndexById = indexById,
            Matrix = dist,
            NextHop = next
        };
    }
}
