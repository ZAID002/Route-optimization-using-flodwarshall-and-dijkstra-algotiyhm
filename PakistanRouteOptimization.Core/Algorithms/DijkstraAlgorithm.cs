using System.Diagnostics;
using PakistanRouteOptimization.Core.GraphEngine;

namespace PakistanRouteOptimization.Core.Algorithms;

public sealed class RelaxationStep
{
    public int StepNumber { get; init; }
    public string FromNodeId { get; init; } = string.Empty;
    public string ToNodeId { get; init; } = string.Empty;
    public double EdgeWeightKm { get; init; }
    public double PreviousDistanceKm { get; init; }
    public double UpdatedDistanceKm { get; init; }
}

public sealed class DijkstraPathResult
{
    public string SourceNodeId { get; init; } = string.Empty;
    public string DestinationNodeId { get; init; } = string.Empty;
    public bool IsReachable { get; init; }
    public double TotalDistanceKm { get; init; }
    public List<string> PathSequence { get; init; } = [];
    public List<GraphEdge> PathEdges { get; init; } = [];
    public string PathDisplay => IsReachable ? string.Join(" → ", PathSequence) : "Unreachable";
}

public sealed class DijkstraResult
{
    public string SourceNodeId { get; init; } = string.Empty;
    public int VertexCount { get; init; }
    public int DirectedEdgeCount { get; init; }
    public double ExecutionTimeMs { get; init; }
    public Dictionary<string, double> Distances { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string?> Predecessors { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> VisitedOrder { get; init; } = [];
    public List<RelaxationStep> RelaxationSteps { get; init; } = [];
    public Dictionary<string, DijkstraPathResult> PathsByDestination { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// From-scratch implementation of Dijkstra's Shortest Path Algorithm using an adjacency list
/// and binary-heap PriorityQueue: O((V + E) log V) for non-negative edge weights.
/// </summary>
public sealed class DijkstraAlgorithm
{
    public DijkstraResult Run(
        AdjacencyList graph,
        string sourceNodeId,
        IEnumerable<string>? targetDestinationIds = null,
        bool captureTrace = true)
    {
        if (!graph.ContainsNode(sourceNodeId))
            throw new ArgumentException($"Source node '{sourceNodeId}' does not exist in the selected graph.", nameof(sourceNodeId));

        long startTick = Stopwatch.GetTimestamp();

        var dist = new Dictionary<string, double>(graph.VertexCount, StringComparer.OrdinalIgnoreCase);
        var prev = new Dictionary<string, string?>(graph.VertexCount, StringComparer.OrdinalIgnoreCase);
        var prevEdge = new Dictionary<string, GraphEdge?>(graph.VertexCount, StringComparer.OrdinalIgnoreCase);
        var settled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visitedOrder = new List<string>(graph.VertexCount);
        var relaxations = new List<RelaxationStep>();

        foreach (var node in graph.Nodes)
        {
            dist[node.NodeId] = double.PositiveInfinity;
            prev[node.NodeId] = null;
            prevEdge[node.NodeId] = null;
        }
        dist[sourceNodeId] = 0.0;

        var pq = new PriorityQueue<string, double>();
        pq.Enqueue(sourceNodeId, 0.0);

        int stepCounter = 1;
        while (pq.Count > 0)
        {
            if (!pq.TryDequeue(out var u, out var uDist))
                break;

            if (settled.Contains(u))
                continue;

            // Skip stale heap entries
            if (uDist > dist[u])
                continue;

            settled.Add(u);
            visitedOrder.Add(u);

            foreach (var edge in graph.GetNeighbors(u))
            {
                if (edge.DistanceKm < 0)
                    throw new InvalidOperationException($"Negative edge weight ({edge.DistanceKm} km) detected on {edge.SourceNodeId} -> {edge.DestinationNodeId}. Dijkstra requires non-negative weights.");

                string v = edge.DestinationNodeId;
                if (settled.Contains(v))
                    continue;

                double alt = uDist + edge.DistanceKm;
                if (alt < dist[v])
                {
                    if (captureTrace && relaxations.Count < 500)
                    {
                        relaxations.Add(new RelaxationStep
                        {
                            StepNumber = stepCounter++,
                            FromNodeId = u,
                            ToNodeId = v,
                            EdgeWeightKm = edge.DistanceKm,
                            PreviousDistanceKm = dist[v],
                            UpdatedDistanceKm = alt
                        });
                    }

                    dist[v] = alt;
                    prev[v] = u;
                    prevEdge[v] = edge;
                    pq.Enqueue(v, alt);
                }
            }
        }

        double elapsedMs = Stopwatch.GetElapsedTime(startTick).TotalMilliseconds;

        var targets = targetDestinationIds?.ToList() ?? graph.Nodes.Select(n => n.NodeId).ToList();
        var paths = new Dictionary<string, DijkstraPathResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var dest in targets)
        {
            if (!graph.ContainsNode(dest))
                continue;

            paths[dest] = ReconstructPath(sourceNodeId, dest, dist, prev, prevEdge);
        }

        return new DijkstraResult
        {
            SourceNodeId = sourceNodeId,
            VertexCount = graph.VertexCount,
            DirectedEdgeCount = graph.DirectedEdgeCount,
            ExecutionTimeMs = Math.Round(elapsedMs, 4),
            Distances = dist,
            Predecessors = prev,
            VisitedOrder = visitedOrder,
            RelaxationSteps = relaxations,
            PathsByDestination = paths
        };
    }

    private static DijkstraPathResult ReconstructPath(
        string sourceId,
        string destId,
        Dictionary<string, double> dist,
        Dictionary<string, string?> prev,
        Dictionary<string, GraphEdge?> prevEdge)
    {
        double total = dist[destId];
        if (double.IsPositiveInfinity(total))
        {
            return new DijkstraPathResult
            {
                SourceNodeId = sourceId,
                DestinationNodeId = destId,
                IsReachable = false,
                TotalDistanceKm = double.PositiveInfinity
            };
        }

        var seq = new List<string>();
        var edges = new List<GraphEdge>();
        string? curr = destId;

        while (curr is not null)
        {
            seq.Add(curr);
            if (prevEdge.TryGetValue(curr, out var e) && e is not null)
                edges.Add(e);
            curr = prev[curr];
        }

        seq.Reverse();
        edges.Reverse();

        return new DijkstraPathResult
        {
            SourceNodeId = sourceId,
            DestinationNodeId = destId,
            IsReachable = true,
            TotalDistanceKm = Math.Round(total, 3),
            PathSequence = seq,
            PathEdges = edges
        };
    }
}
