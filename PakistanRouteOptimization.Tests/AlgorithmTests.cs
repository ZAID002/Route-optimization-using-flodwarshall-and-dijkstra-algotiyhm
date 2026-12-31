using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.GraphEngine;

namespace PakistanRouteOptimization.Tests;

public sealed class AlgorithmTests
{
    private static AdjacencyList BuildMultiPathGraph()
    {
        var g = new AdjacencyList();
        foreach (var id in new[] { "B001", "B002", "B003", "B004", "B005", "B006" })
        {
            g.AddNode(new GraphNode { NodeId = id, Name = $"Branch {id}", NodeType = GraphNodeType.Branch });
        }

        // Direct B001 -> B005 = 50 km, but B001 -> B002 -> B003 -> B005 = 10 + 12 + 8 = 30 km!
        g.AddUndirectedEdge("B001", "B005", 50.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B001", "B002", 10.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B002", "B003", 12.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B003", "B005", 8.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        // Equal-weight alternative path B001 -> B004 -> B005 = 15 + 15 = 30 km
        g.AddUndirectedEdge("B001", "B004", 15.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B004", "B005", 15.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        // B006 is disconnected
        return g;
    }

    [Fact]
    public void Dijkstra_FindsShortestMultiHopPath_AndHandlesDisconnectedNodes()
    {
        var g = BuildMultiPathGraph();
        var dijkstra = new DijkstraAlgorithm();

        var result = dijkstra.Run(g, "B001");

        Assert.True(result.PathsByDestination["B005"].IsReachable);
        Assert.Equal(30.0, result.PathsByDestination["B005"].TotalDistanceKm, 3);
        Assert.False(result.PathsByDestination["B006"].IsReachable);
        Assert.True(double.IsPositiveInfinity(result.PathsByDestination["B006"].TotalDistanceKm));
        Assert.NotEmpty(result.RelaxationSteps);
    }

    [Fact]
    public void FloydWarshall_ReconstructsAllPairsPaths_AndEnforcesVertexLimit()
    {
        var g = BuildMultiPathGraph();
        var fw = new FloydWarshallAlgorithm();

        var result = fw.Run(g);
        var path = result.ReconstructPath("B001", "B005");
        var disconnected = result.ReconstructPath("B001", "B006");

        Assert.True(path.IsReachable);
        Assert.Equal(30.0, path.TotalDistanceKm, 3);
        Assert.Equal("B001", path.PathSequence.First());
        Assert.Equal("B005", path.PathSequence.Last());
        Assert.False(disconnected.IsReachable);
        Assert.True(result.IntermediateUpdateCount > 0);

        // Enforce vertex limit guard (never run on 1,500 customers by default)
        Assert.Throws<InvalidOperationException>(() => fw.Run(g, maxVerticesLimit: 4));
    }

    [Fact]
    public void ComparisonService_MatchesDijkstraAndFloydWarshall_OnSameGraph()
    {
        var g = BuildMultiPathGraph();
        var comp = new AlgorithmComparisonService();

        var nodes = g.Nodes.Select(n => n.NodeId).ToList();
        foreach (var src in nodes)
        {
            foreach (var dst in nodes)
            {
                var res = comp.Compare(g, src, dst);
                Assert.True(res.DistancesMatch, $"Mismatch for {src}->{dst}: D={res.DijkstraDistanceKm}, FW={res.FloydWarshallDistanceKm}");
            }
        }
    }

    [Fact]
    public void RoundTripRouteService_VisitsOutboundFirst_SkipsReturnOnlyOnOutbound_AndMatchesDijkstraWithFloydWarshall()
    {
        var g = new AdjacencyList();
        g.AddNode(new GraphNode { NodeId = "HO-001", Name = "Head Office", NodeType = GraphNodeType.HeadOffice });
        foreach (var id in new[] { "B001", "B002", "B003" })
            g.AddNode(new GraphNode { NodeId = id, Name = $"Branch {id}", NodeType = GraphNodeType.Branch });

        // Shorter outbound path via B002 (5 + 5 = 10 km), vs bypass via B001 (12 + 8 = 20 km)
        g.AddUndirectedEdge("HO-001", "B002", 5.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("HO-001", "B001", 12.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("B002", "B003", 5.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B001", "B003", 8.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);

        var service = new RoundTripRouteService();
        var plan = service.PlanRoundTrip(
            g,
            "HO-001",
            outboundBranchIds: new[] { "B001", "B003" },
            returnOnlyBranchIds: new[] { "B002" },
            strictBypassReturnNodesOnOutbound: true);

        Assert.True(plan.IsFeasible);
        Assert.True(plan.AllLegsMatchBetweenAlgorithms);
        Assert.Equal(plan.TotalDijkstraDistanceKm, plan.TotalFloydWarshallDistanceKm!.Value, 3);
        Assert.Equal("HO-001", plan.FullVisitSequence.First());
        Assert.Equal("HO-001", plan.FullVisitSequence.Last());

        // B002 must not appear in Outbound expanded path, and must appear in Return legs
        Assert.DoesNotContain("B002", plan.OutboundExpandedNodes);
        Assert.Contains("B002", plan.ReturnExpandedNodes);
        Assert.Equal(new[] { "HO-001", "B001", "B003", "B002", "HO-001" }, plan.FullVisitSequence);
        // Outbound: HO->B001 (12) + B001->B003 (8) = 20; Return: B003->B002 (5) + B002->HO (5) = 10 -> Total = 30
        Assert.Equal(20.0, plan.OutboundDistanceKm, 3);
        Assert.Equal(10.0, plan.ReturnDistanceKm, 3);
        Assert.Equal(30.0, plan.TotalDijkstraDistanceKm, 3);
    }

    [Fact]
    public void RoundTripRouteService_ReportsBlockedOutboundWhenOnlyBridgeIsReturnOnly()
    {
        var g = new AdjacencyList();
        g.AddNode(new GraphNode { NodeId = "HO-001", Name = "Head Office", NodeType = GraphNodeType.HeadOffice });
        g.AddNode(new GraphNode { NodeId = "B001", Name = "Bridge", NodeType = GraphNodeType.Branch });
        g.AddNode(new GraphNode { NodeId = "B002", Name = "Target", NodeType = GraphNodeType.Branch });

        g.AddUndirectedEdge("HO-001", "B001", 6.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("B001", "B002", 4.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);

        var service = new RoundTripRouteService();
        var plan = service.PlanRoundTrip(
            g,
            "HO-001",
            outboundBranchIds: new[] { "B002" },
            returnOnlyBranchIds: new[] { "B001" },
            strictBypassReturnNodesOnOutbound: true);

        Assert.False(plan.IsFeasible);
        Assert.Contains("unreachable", plan.SummaryMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RoundTripRouteService_StopsAtLastBranch_WhenReturnToHeadOfficeIsFalse()
    {
        var g = new AdjacencyList();
        g.AddNode(new GraphNode { NodeId = "HO-001", Name = "Head Office", NodeType = GraphNodeType.HeadOffice });
        foreach (var id in new[] { "B001", "B002", "B003" })
            g.AddNode(new GraphNode { NodeId = id, Name = $"Branch {id}", NodeType = GraphNodeType.Branch });

        g.AddUndirectedEdge("HO-001", "B001", 10.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("B001", "B002", 6.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B002", "B003", 8.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);

        var service = new RoundTripRouteService();
        var plan = service.PlanRoundTrip(
            g,
            "HO-001",
            outboundBranchIds: new[] { "B001", "B002", "B003" },
            returnOnlyBranchIds: Array.Empty<string>(),
            strictBypassReturnNodesOnOutbound: true,
            returnToHeadOffice: false);

        Assert.True(plan.IsFeasible);
        Assert.False(plan.ReturnToHeadOfficeEnabled);
        Assert.True(plan.AllLegsMatchBetweenAlgorithms);
        Assert.Equal(new[] { "HO-001", "B001", "B002", "B003" }, plan.FullVisitSequence);
        Assert.DoesNotContain(plan.Legs, l => l.Phase == "Return to H.O.");
        Assert.Equal(24.0, plan.OutboundDistanceKm, 3);
        Assert.Equal(0.0, plan.ReturnDistanceKm, 3);
        Assert.Equal(24.0, plan.TotalDijkstraDistanceKm, 3);
        Assert.Equal(24.0, plan.TotalFloydWarshallDistanceKm!.Value, 3);
    }

    [Fact]
    public void RoundTripRouteService_FloydWarshallOnly_ComputesOutboundAndReturnWithoutDijkstra()
    {
        var g = new AdjacencyList();
        g.AddNode(new GraphNode { NodeId = "HO-001", Name = "Head Office", NodeType = GraphNodeType.HeadOffice });
        foreach (var id in new[] { "B001", "B002", "B003" })
            g.AddNode(new GraphNode { NodeId = id, Name = $"Branch {id}", NodeType = GraphNodeType.Branch });

        g.AddUndirectedEdge("HO-001", "B002", 5.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("HO-001", "B001", 12.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("B002", "B003", 5.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B001", "B003", 8.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);

        var service = new RoundTripRouteService();
        var plan = service.PlanRoundTrip(
            g,
            "HO-001",
            outboundBranchIds: new[] { "B001", "B003" },
            returnOnlyBranchIds: new[] { "B002" },
            strictBypassReturnNodesOnOutbound: true,
            returnToHeadOffice: true,
            algorithmMode: RouteAlgorithmMode.FloydWarshallOnly);

        Assert.True(plan.IsFeasible);
        Assert.Equal(RouteAlgorithmMode.FloydWarshallOnly, plan.AlgorithmMode);
        Assert.Equal(0, plan.TotalDijkstraTimeMs);
        Assert.NotNull(plan.TotalFloydWarshallTimeMs);
        Assert.Equal(30.0, plan.EffectiveTotalDistanceKm, 3);
        Assert.Equal(30.0, plan.TotalFloydWarshallDistanceKm!.Value, 3);
        Assert.Equal(new[] { "HO-001", "B001", "B003", "B002", "HO-001" }, plan.FullVisitSequence);
        Assert.All(plan.Legs, l =>
        {
            Assert.Equal("Floyd-Warshall", l.Status);
            Assert.Null(l.DijkstraDisplayDistanceKm);
            Assert.NotNull(l.FloydWarshallDistanceKm);
            Assert.NotEmpty(l.PathNodes);
        });
    }

    [Fact]
    public void RoundTripRouteService_DijkstraOnly_ComputesOutboundOneWayWithoutFloydWarshall()
    {
        var g = new AdjacencyList();
        g.AddNode(new GraphNode { NodeId = "HO-001", Name = "Head Office", NodeType = GraphNodeType.HeadOffice });
        foreach (var id in new[] { "B001", "B002", "B003" })
            g.AddNode(new GraphNode { NodeId = id, Name = $"Branch {id}", NodeType = GraphNodeType.Branch });

        g.AddUndirectedEdge("HO-001", "B001", 10.0, GraphEdgeType.HeadOfficeToBranch, "Test", DistanceStatus.UserConfigured);
        g.AddUndirectedEdge("B001", "B002", 6.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);
        g.AddUndirectedEdge("B002", "B003", 8.0, GraphEdgeType.BranchToBranch, "Test", DistanceStatus.EstimatedHaversine125);

        var service = new RoundTripRouteService();
        var plan = service.PlanRoundTrip(
            g,
            "HO-001",
            outboundBranchIds: new[] { "B001", "B002", "B003" },
            returnOnlyBranchIds: Array.Empty<string>(),
            strictBypassReturnNodesOnOutbound: true,
            returnToHeadOffice: false,
            algorithmMode: RouteAlgorithmMode.DijkstraOnly);

        Assert.True(plan.IsFeasible);
        Assert.Equal(RouteAlgorithmMode.DijkstraOnly, plan.AlgorithmMode);
        Assert.Null(plan.TotalFloydWarshallDistanceKm);
        Assert.Null(plan.TotalFloydWarshallTimeMs);
        Assert.Equal(24.0, plan.EffectiveTotalDistanceKm, 3);
        Assert.Equal(new[] { "HO-001", "B001", "B002", "B003" }, plan.FullVisitSequence);
        Assert.All(plan.Legs, l =>
        {
            Assert.Equal("Dijkstra", l.Status);
            Assert.NotNull(l.DijkstraDisplayDistanceKm);
            Assert.Null(l.FloydWarshallDistanceKm);
        });
    }
}
