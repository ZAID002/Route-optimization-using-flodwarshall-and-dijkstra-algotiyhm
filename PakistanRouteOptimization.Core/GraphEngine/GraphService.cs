using PakistanRouteOptimization.Core.DataAccess;

namespace PakistanRouteOptimization.Core.GraphEngine;

public sealed class ConnectivityReport
{
    public string SourceNodeId { get; init; } = string.Empty;
    public int TotalVertices { get; init; }
    public int ReachableCount { get; init; }
    public bool IsFullyConnected => TotalVertices > 0 && ReachableCount == TotalVertices;
    public List<string> UnreachableNodeIds { get; init; } = [];
}

/// <summary>
/// High-level facade coordinating graph construction, connectivity inspection, and matrix building.
/// </summary>
public sealed class GraphService
{
    private readonly GraphBuilder _builder;

    public GraphService(DatabaseContext context)
    {
        _builder = new GraphBuilder(context);
    }

    public NetworkGraph BuildSubgraph(GraphSelectionCriteria criteria) => _builder.BuildGraph(criteria);

    public SubgraphDistanceMatrix BuildMatrix(NetworkGraph graph) => DistanceMatrixBuilder.BuildMatrix(graph.Graph);

    public ConnectivityReport AnalyzeConnectivity(NetworkGraph graph, string sourceNodeId)
    {
        var reachable = graph.GetReachableNodes(sourceNodeId);
        var unreachable = graph.Graph.Nodes
            .Select(n => n.NodeId)
            .Where(id => !reachable.Contains(id))
            .OrderBy(id => id)
            .ToList();

        return new ConnectivityReport
        {
            SourceNodeId = sourceNodeId,
            TotalVertices = graph.Graph.VertexCount,
            ReachableCount = reachable.Count,
            UnreachableNodeIds = unreachable
        };
    }
}
