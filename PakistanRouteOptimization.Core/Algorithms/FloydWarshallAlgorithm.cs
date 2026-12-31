using System.Diagnostics;
using PakistanRouteOptimization.Core.GraphEngine;

namespace PakistanRouteOptimization.Core.Algorithms;

public sealed class FloydWarshallUpdate
{
    public string IntermediateNodeId { get; init; } = string.Empty;
    public string SourceNodeId { get; init; } = string.Empty;
    public string DestinationNodeId { get; init; } = string.Empty;
    public double OldDistanceKm { get; init; }
    public double NewDistanceKm { get; init; }
}

public sealed class FloydWarshallPathResult
{
    public string SourceNodeId { get; init; } = string.Empty;
    public string DestinationNodeId { get; init; } = string.Empty;
    public bool IsReachable { get; init; }
    public double TotalDistanceKm { get; init; }
    public List<string> PathSequence { get; init; } = [];
    public string PathDisplay => IsReachable ? string.Join(" → ", PathSequence) : "Unreachable";
}

public sealed class FloydWarshallResult
{
    public string[] NodeIds { get; init; } = [];
    public Dictionary<string, int> IndexById { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public double[,] InitialMatrix { get; init; } = new double[0, 0];
    public double[,] FinalMatrix { get; init; } = new double[0, 0];
    public int[,] NextHopMatrix { get; init; } = new int[0, 0];
    public int VertexCount => NodeIds.Length;
    public int DirectedEdgeCount { get; init; }
    public int IntermediateUpdateCount { get; init; }
    public double ExecutionTimeMs { get; init; }
    public List<FloydWarshallUpdate> SampleUpdates { get; init; } = [];

    public FloydWarshallPathResult ReconstructPath(string sourceId, string destinationId)
    {
        if (!IndexById.TryGetValue(sourceId, out int u) || !IndexById.TryGetValue(destinationId, out int v))
        {
            return new FloydWarshallPathResult
            {
                SourceNodeId = sourceId,
                DestinationNodeId = destinationId,
                IsReachable = false,
                TotalDistanceKm = double.PositiveInfinity
            };
        }

        if (NextHopMatrix[u, v] == -1 || double.IsPositiveInfinity(FinalMatrix[u, v]))
        {
            return new FloydWarshallPathResult
            {
                SourceNodeId = sourceId,
                DestinationNodeId = destinationId,
                IsReachable = false,
                TotalDistanceKm = double.PositiveInfinity
            };
        }

        var path = new List<string> { NodeIds[u] };
        int curr = u;
        int guard = 0;
        while (curr != v && guard <= VertexCount)
        {
            curr = NextHopMatrix[curr, v];
            if (curr == -1) break;
            path.Add(NodeIds[curr]);
            guard++;
        }

        return new FloydWarshallPathResult
        {
            SourceNodeId = sourceId,
            DestinationNodeId = destinationId,
            IsReachable = true,
            TotalDistanceKm = Math.Round(FinalMatrix[u, v], 3),
            PathSequence = path
        };
    }
}

/// <summary>
/// From-scratch implementation of Floyd-Warshall All-Pairs Shortest Path Algorithm:
/// Time: O(V^3), Space: O(V^2) with next-hop path reconstruction.
/// Enforces a configurable subgraph vertex limit to prevent accidental O(V^3) execution on 1,500 customers.
/// </summary>
public sealed class FloydWarshallAlgorithm
{
    public const int DefaultMaxVerticesLimit = 150;

    public FloydWarshallResult Run(
        AdjacencyList graph,
        int maxVerticesLimit = DefaultMaxVerticesLimit,
        bool captureUpdateSamples = true)
    {
        if (graph.VertexCount > maxVerticesLimit)
        {
            throw new InvalidOperationException(
                $"Selected subgraph has {graph.VertexCount} vertices, exceeding the Floyd-Warshall safety limit of {maxVerticesLimit} vertices (O(V^3)). Narrow your city/branch/customer selection.");
        }

        var initial = DistanceMatrixBuilder.BuildMatrix(graph);
        int n = initial.VertexCount;

        var initialCopy = (double[,])initial.Matrix.Clone();
        var dist = (double[,])initial.Matrix.Clone();
        var next = (int[,])initial.NextHop.Clone();
        var updates = new List<FloydWarshallUpdate>();
        int updateCount = 0;

        long startTick = Stopwatch.GetTimestamp();

        for (int k = 0; k < n; k++)
        {
            for (int i = 0; i < n; i++)
            {
                double dik = dist[i, k];
                if (double.IsPositiveInfinity(dik))
                    continue;

                for (int j = 0; j < n; j++)
                {
                    double dkj = dist[k, j];
                    if (double.IsPositiveInfinity(dkj))
                        continue;

                    double candidate = dik + dkj;
                    if (candidate + 1e-9 < dist[i, j])
                    {
                        if (captureUpdateSamples && updates.Count < 150)
                        {
                            updates.Add(new FloydWarshallUpdate
                            {
                                IntermediateNodeId = initial.NodeIds[k],
                                SourceNodeId = initial.NodeIds[i],
                                DestinationNodeId = initial.NodeIds[j],
                                OldDistanceKm = dist[i, j],
                                NewDistanceKm = Math.Round(candidate, 3)
                            });
                        }

                        dist[i, j] = candidate;
                        next[i, j] = next[i, k];
                        updateCount++;
                    }
                }
            }
        }

        double elapsedMs = Stopwatch.GetElapsedTime(startTick).TotalMilliseconds;

        return new FloydWarshallResult
        {
            NodeIds = initial.NodeIds,
            IndexById = initial.IndexById,
            InitialMatrix = initialCopy,
            FinalMatrix = dist,
            NextHopMatrix = next,
            DirectedEdgeCount = graph.DirectedEdgeCount,
            IntermediateUpdateCount = updateCount,
            ExecutionTimeMs = Math.Round(elapsedMs, 4),
            SampleUpdates = updates
        };
    }
}

