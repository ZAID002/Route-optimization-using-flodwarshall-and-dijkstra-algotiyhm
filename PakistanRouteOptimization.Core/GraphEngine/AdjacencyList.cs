namespace PakistanRouteOptimization.Core.GraphEngine;

/// <summary>
/// Adjacency list representation supporting O(1) vertex lookup and O(deg(v)) neighbor iteration.
/// </summary>
public sealed class AdjacencyList
{
    private readonly Dictionary<string, GraphNode> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<GraphEdge>> _adjacency = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<GraphNode> Nodes => _nodes.Values;
    public int VertexCount => _nodes.Count;
    public int DirectedEdgeCount { get; private set; }

    public void AddNode(GraphNode node)
    {
        if (!_nodes.ContainsKey(node.NodeId))
        {
            _nodes[node.NodeId] = node;
            _adjacency[node.NodeId] = [];
        }
    }

    public void AddDirectedEdge(GraphEdge edge)
    {
        if (edge.DistanceKm < 0)
            throw new ArgumentOutOfRangeException(nameof(edge), "Graph edge weight cannot be negative.");
        if (!_nodes.ContainsKey(edge.SourceNodeId) || !_nodes.ContainsKey(edge.DestinationNodeId))
            return;

        var list = _adjacency[edge.SourceNodeId];
        var existing = list.FindIndex(e => e.DestinationNodeId.Equals(edge.DestinationNodeId, StringComparison.OrdinalIgnoreCase) && e.EdgeType == edge.EdgeType);
        if (existing >= 0)
        {
            if (edge.DistanceKm < list[existing].DistanceKm)
                list[existing] = edge;
            return;
        }

        list.Add(edge);
        DirectedEdgeCount++;
    }

    public void AddUndirectedEdge(
        string nodeA,
        string nodeB,
        double distanceKm,
        GraphEdgeType edgeType,
        string sourceDataset,
        DistanceStatus status)
    {
        AddDirectedEdge(new GraphEdge
        {
            SourceNodeId = nodeA,
            DestinationNodeId = nodeB,
            DistanceKm = distanceKm,
            EdgeType = edgeType,
            SourceDataset = sourceDataset,
            DistanceStatus = status
        });
        if (!nodeA.Equals(nodeB, StringComparison.OrdinalIgnoreCase))
        {
            AddDirectedEdge(new GraphEdge
            {
                SourceNodeId = nodeB,
                DestinationNodeId = nodeA,
                DistanceKm = distanceKm,
                EdgeType = edgeType,
                SourceDataset = sourceDataset,
                DistanceStatus = status
            });
        }
    }

    public bool ContainsNode(string nodeId) => _nodes.ContainsKey(nodeId);

    public GraphNode? GetNode(string nodeId) => _nodes.TryGetValue(nodeId, out var n) ? n : null;

    public IReadOnlyList<GraphEdge> GetNeighbors(string nodeId)
        => _adjacency.TryGetValue(nodeId, out var list) ? list : Array.Empty<GraphEdge>();

    public IEnumerable<GraphEdge> GetAllDirectedEdges()
        => _adjacency.Values.SelectMany(list => list);
}

public sealed class NetworkGraph
{
    public GraphSelectionMode Mode { get; init; }
    public AdjacencyList Graph { get; init; } = new();
    public string Summary { get; init; } = string.Empty;
    public List<string> Warnings { get; } = [];

    public HashSet<string> GetReachableNodes(string sourceNodeId)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!Graph.ContainsNode(sourceNodeId))
            return visited;

        var queue = new Queue<string>();
        visited.Add(sourceNodeId);
        queue.Enqueue(sourceNodeId);

        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            foreach (var edge in Graph.GetNeighbors(curr))
            {
                if (visited.Add(edge.DestinationNodeId))
                    queue.Enqueue(edge.DestinationNodeId);
            }
        }
        return visited;
    }

    public bool IsConnectedFrom(string sourceNodeId)
        => Graph.VertexCount > 0 && GetReachableNodes(sourceNodeId).Count == Graph.VertexCount;
}
