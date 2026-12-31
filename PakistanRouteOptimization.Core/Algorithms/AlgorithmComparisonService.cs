using PakistanRouteOptimization.Core.GraphEngine;

namespace PakistanRouteOptimization.Core.Algorithms;

public sealed class AlgorithmComparisonResult
{
    public string SourceNodeId { get; init; } = string.Empty;
    public string DestinationNodeId { get; init; } = string.Empty;
    public int VertexCount { get; init; }
    public int DirectedEdgeCount { get; init; }

    public bool DijkstraReachable { get; init; }
    public double DijkstraDistanceKm { get; init; }
    public string DijkstraPathDisplay { get; init; } = string.Empty;
    public double DijkstraTimeMs { get; init; }
    public int DijkstraVisitedNodesCount { get; init; }

    public bool FloydWarshallReachable { get; init; }
    public double FloydWarshallDistanceKm { get; init; }
    public string FloydWarshallPathDisplay { get; init; } = string.Empty;
    public double FloydWarshallTimeMs { get; init; }
    public int FloydWarshallIntermediateUpdates { get; init; }

    public bool DistancesMatch =>
        DijkstraReachable == FloydWarshallReachable &&
        (!DijkstraReachable || Math.Abs(DijkstraDistanceKm - FloydWarshallDistanceKm) <= 0.002);

    public string DijkstraComplexity => "O((V + E) log V) — Single-source shortest paths";
    public string FloydWarshallComplexity => "O(V³) time, O(V²) space — All-pairs shortest paths";
}

/// <summary>
/// Executes Dijkstra and Floyd-Warshall on the exact same selected graph and edge weights for fair AOA comparison.
/// </summary>
public sealed class AlgorithmComparisonService
{
    private readonly DijkstraAlgorithm _dijkstra = new();
    private readonly FloydWarshallAlgorithm _floydWarshall = new();

    public AlgorithmComparisonResult Compare(
        AdjacencyList graph,
        string sourceNodeId,
        string destinationNodeId,
        int floydMaxVertices = FloydWarshallAlgorithm.DefaultMaxVerticesLimit)
    {
        var dijkstraRes = _dijkstra.Run(graph, sourceNodeId, new[] { destinationNodeId }, captureTrace: false);
        var fwRes = _floydWarshall.Run(graph, floydMaxVertices, captureUpdateSamples: false);

        var dPath = dijkstraRes.PathsByDestination[destinationNodeId];
        var fwPath = fwRes.ReconstructPath(sourceNodeId, destinationNodeId);

        return new AlgorithmComparisonResult
        {
            SourceNodeId = sourceNodeId,
            DestinationNodeId = destinationNodeId,
            VertexCount = graph.VertexCount,
            DirectedEdgeCount = graph.DirectedEdgeCount,
            DijkstraReachable = dPath.IsReachable,
            DijkstraDistanceKm = dPath.TotalDistanceKm,
            DijkstraPathDisplay = dPath.PathDisplay,
            DijkstraTimeMs = dijkstraRes.ExecutionTimeMs,
            DijkstraVisitedNodesCount = dijkstraRes.VisitedOrder.Count,
            FloydWarshallReachable = fwPath.IsReachable,
            FloydWarshallDistanceKm = fwPath.TotalDistanceKm,
            FloydWarshallPathDisplay = fwPath.PathDisplay,
            FloydWarshallTimeMs = fwRes.ExecutionTimeMs,
            FloydWarshallIntermediateUpdates = fwRes.IntermediateUpdateCount
        };
    }
}
