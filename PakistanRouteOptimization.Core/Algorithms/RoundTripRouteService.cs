using System.Diagnostics;
using PakistanRouteOptimization.Core.GraphEngine;

namespace PakistanRouteOptimization.Core.Algorithms;

public enum RouteAlgorithmMode
{
    Both,
    DijkstraOnly,
    FloydWarshallOnly
}

public sealed class RoundTripLegResult
{
    public int StepNumber { get; init; }
    public string Phase { get; init; } = string.Empty; // Outbound | Return | Return to H.O.
    public string FromNodeId { get; init; } = string.Empty;
    public string ToNodeId { get; init; } = string.Empty;
    public bool IsReachable { get; init; }
    public string DijkstraPathDisplay { get; init; } = string.Empty;
    public double DijkstraDistanceKm { get; init; }
    public double? DijkstraDisplayDistanceKm { get; init; }
    public string FloydWarshallPathDisplay { get; init; } = string.Empty;
    public double? FloydWarshallDistanceKm { get; init; }
    public bool DistancesMatch { get; init; }
    public double DijkstraMs { get; init; }
    public string Status { get; init; } = string.Empty;
    public IReadOnlyList<string> PathNodes { get; init; } = Array.Empty<string>();
    public IReadOnlyList<RelaxationStep> TraceSteps { get; init; } = Array.Empty<RelaxationStep>();

    public string EffectivePathDisplay => !IsReachable
        ? "Unreachable"
        : (PathNodes.Count > 0
            ? string.Join(" → ", PathNodes)
            : (!string.IsNullOrEmpty(DijkstraPathDisplay) && DijkstraPathDisplay != "—" ? DijkstraPathDisplay : FloydWarshallPathDisplay));
}

public sealed class RoundTripPlanResult
{
    public bool IsFeasible { get; init; }
    public string SummaryMessage { get; init; } = string.Empty;
    public string HeadOfficeId { get; init; } = string.Empty;
    public RouteAlgorithmMode AlgorithmMode { get; init; } = RouteAlgorithmMode.Both;
    public bool StrictBypassEnabled { get; init; }
    public bool ReturnToHeadOfficeEnabled { get; init; } = true;
    public List<string> OutboundBranchIds { get; init; } = [];
    public List<string> ReturnOnlyBranchIds { get; init; } = [];
    public List<string> FullVisitSequence { get; init; } = [];
    public List<string> OutboundExpandedNodes { get; init; } = [];
    public List<string> ReturnExpandedNodes { get; init; } = [];
    public List<RoundTripLegResult> Legs { get; init; } = [];
    public double OutboundDistanceKm { get; init; }
    public double ReturnDistanceKm { get; init; }
    public double TotalDijkstraDistanceKm { get; init; }
    public double? TotalFloydWarshallDistanceKm { get; init; }
    public double TotalDijkstraTimeMs { get; init; }
    public double? TotalFloydWarshallTimeMs { get; init; }
    public bool AllLegsMatchBetweenAlgorithms { get; init; }
    public string? FloydWarshallSkippedReason { get; init; }

    public double EffectiveTotalDistanceKm => AlgorithmMode == RouteAlgorithmMode.FloydWarshallOnly
        ? (TotalFloydWarshallDistanceKm ?? TotalDijkstraDistanceKm)
        : TotalDijkstraDistanceKm;

    public string FullVisitSequenceDisplay => FullVisitSequence.Count > 0
        ? string.Join(" → ", FullVisitSequence)
        : "No route computed";
}

/// <summary>
/// Two-phase Head Office round-trip planner running BOTH Dijkstra and Floyd-Warshall on the same graph:
/// Phase 1 (Outbound): H.O. -> Outbound branches (optionally excluding Return-Only nodes from transit).
/// Phase 2 (Return): Last Outbound node -> Return-Only branches -> back to H.O.
/// </summary>
public sealed class RoundTripRouteService
{
    private readonly DijkstraAlgorithm _dijkstra = new();
    private readonly FloydWarshallAlgorithm _floydWarshall = new();

    public RoundTripPlanResult PlanRoundTrip(
        AdjacencyList fullGraph,
        string headOfficeId,
        IReadOnlyCollection<string> outboundBranchIds,
        IReadOnlyCollection<string> returnOnlyBranchIds,
        bool strictBypassReturnNodesOnOutbound = true,
        int floydWarshallMaxVertices = FloydWarshallAlgorithm.DefaultMaxVerticesLimit,
        bool returnToHeadOffice = true,
        RouteAlgorithmMode algorithmMode = RouteAlgorithmMode.Both)
    {
        if (!fullGraph.ContainsNode(headOfficeId))
        {
            return new RoundTripPlanResult
            {
                IsFeasible = false,
                HeadOfficeId = headOfficeId,
                AlgorithmMode = algorithmMode,
                StrictBypassEnabled = strictBypassReturnNodesOnOutbound,
                ReturnToHeadOfficeEnabled = returnToHeadOffice,
                SummaryMessage = $"Head Office node '{headOfficeId}' is not present in the active graph."
            };
        }

        var returnSet = new HashSet<string>(returnOnlyBranchIds.Where(id => !string.Equals(id, headOfficeId, StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);
        var outboundList = outboundBranchIds
            .Where(id => !string.Equals(id, headOfficeId, StringComparison.OrdinalIgnoreCase) && !returnSet.Contains(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var returnList = returnSet.ToList();

        if (outboundList.Count == 0 && returnList.Count == 0)
        {
            return new RoundTripPlanResult
            {
                IsFeasible = false,
                HeadOfficeId = headOfficeId,
                AlgorithmMode = algorithmMode,
                StrictBypassEnabled = strictBypassReturnNodesOnOutbound,
                ReturnToHeadOfficeEnabled = returnToHeadOffice,
                SummaryMessage = "Select at least one branch to plan a route from Head Office."
            };
        }

        bool runDijkstra = algorithmMode != RouteAlgorithmMode.FloydWarshallOnly;
        bool runFloyd = algorithmMode != RouteAlgorithmMode.DijkstraOnly;

        // Build Phase 1 graph (optionally masking out Return-Only branches so outbound transit does not pass through them)
        AdjacencyList outboundGraph = (strictBypassReturnNodesOnOutbound && returnSet.Count > 0 && outboundList.Count > 0)
            ? CloneExcludingNodes(fullGraph, returnSet)
            : fullGraph;

        // Run Floyd-Warshall once per phase graph when enabled and within vertex limit
        FloydWarshallResult? fwOutbound = null;
        FloydWarshallResult? fwReturn = null;
        string? fwSkippedReason = null;
        double fwTotalMs = 0;

        if (runFloyd)
        {
            if (fullGraph.VertexCount <= floydWarshallMaxVertices)
            {
                fwReturn = _floydWarshall.Run(fullGraph, floydWarshallMaxVertices, captureUpdateSamples: false);
                fwTotalMs += fwReturn.ExecutionTimeMs;

                if (ReferenceEquals(outboundGraph, fullGraph))
                {
                    fwOutbound = fwReturn;
                }
                else
                {
                    fwOutbound = _floydWarshall.Run(outboundGraph, floydWarshallMaxVertices, captureUpdateSamples: false);
                    fwTotalMs += fwOutbound.ExecutionTimeMs;
                }
            }
            else
            {
                fwSkippedReason = $"Subgraph has {fullGraph.VertexCount} vertices (> Floyd-Warshall limit {floydWarshallMaxVertices}). Narrow city/transit selection to enable O(V³) execution.";
                if (algorithmMode == RouteAlgorithmMode.FloydWarshallOnly)
                {
                    return new RoundTripPlanResult
                    {
                        IsFeasible = false,
                        HeadOfficeId = headOfficeId,
                        AlgorithmMode = algorithmMode,
                        StrictBypassEnabled = strictBypassReturnNodesOnOutbound,
                        ReturnToHeadOfficeEnabled = returnToHeadOffice,
                        FloydWarshallSkippedReason = fwSkippedReason,
                        SummaryMessage = fwSkippedReason
                    };
                }
            }
        }

        var legs = new List<RoundTripLegResult>();
        var visitSeq = new List<string> { headOfficeId };
        var outboundExpanded = new List<string>();
        var returnExpanded = new List<string>();

        double dijkstraTotalMs = 0;
        double outboundKm = 0;
        double returnKm = 0;
        double fwTotalKm = 0;
        bool allMatched = algorithmMode == RouteAlgorithmMode.Both && fwReturn is not null;
        bool isFeasible = true;
        string? failureReason = null;

        string currentNode = headOfficeId;
        int step = 1;

        // Phase 1: Outbound stops
        var remainingOutbound = new List<string>(outboundList);
        while (remainingOutbound.Count > 0)
        {
            string? nextStop;
            double probeMs = 0;
            if (runDijkstra)
            {
                var dijkstraProbe = _dijkstra.Run(outboundGraph, currentNode, captureTrace: false);
                probeMs = dijkstraProbe.ExecutionTimeMs;
                dijkstraTotalMs += probeMs;
                nextStop = PickNearestReachable(dijkstraProbe, remainingOutbound);
            }
            else
            {
                nextStop = PickNearestReachableFromMatrix(fwOutbound!, currentNode, remainingOutbound);
            }

            if (nextStop is null)
            {
                isFeasible = false;
                string blockedStop = remainingOutbound[0];
                failureReason = strictBypassReturnNodesOnOutbound && returnSet.Count > 0
                    ? $"Branch '{blockedStop}' is unreachable from '{currentNode}' while strictly bypassing Return-Only branch(es) ({string.Join(", ", returnList)}). Connect another H.O. branch or uncheck Strict Bypass."
                    : $"Branch '{blockedStop}' is unreachable from '{currentNode}'. Ensure Head Office has valid connections in HeadOfficeConnections.";

                legs.Add(CreateUnreachableLeg(step++, "Outbound", currentNode, blockedStop, fwOutbound, fwSkippedReason, probeMs, algorithmMode));
                allMatched = false;
                break;
            }

            var leg = ComputeMatchedLeg(outboundGraph, fwOutbound, algorithmMode, step++, "Outbound", currentNode, nextStop,
                ref dijkstraTotalMs, ref outboundKm, ref fwTotalKm, ref allMatched, outboundExpanded);
            legs.Add(leg);
            visitSeq.Add(nextStop);
            currentNode = nextStop;
            remainingOutbound.Remove(nextStop);
        }

        // Phase 2: Return-Only stops + final leg back to H.O.
        if (isFeasible)
        {
            var remainingReturn = new List<string>(returnList);
            while (remainingReturn.Count > 0)
            {
                string? nextStop;
                double probeMs = 0;
                if (runDijkstra)
                {
                    var dijkstraProbe = _dijkstra.Run(fullGraph, currentNode, captureTrace: false);
                    probeMs = dijkstraProbe.ExecutionTimeMs;
                    dijkstraTotalMs += probeMs;
                    nextStop = PickNearestReachable(dijkstraProbe, remainingReturn);
                }
                else
                {
                    nextStop = PickNearestReachableFromMatrix(fwReturn!, currentNode, remainingReturn);
                }

                if (nextStop is null)
                {
                    isFeasible = false;
                    string blockedStop = remainingReturn[0];
                    failureReason = $"Return-Only branch '{blockedStop}' is unreachable from '{currentNode}'.";
                    legs.Add(CreateUnreachableLeg(step++, "Return", currentNode, blockedStop, fwReturn, fwSkippedReason, probeMs, algorithmMode));
                    allMatched = false;
                    break;
                }

                var leg = ComputeMatchedLeg(fullGraph, fwReturn, algorithmMode, step++, "Return", currentNode, nextStop,
                    ref dijkstraTotalMs, ref returnKm, ref fwTotalKm, ref allMatched, returnExpanded);
                legs.Add(leg);
                visitSeq.Add(nextStop);
                currentNode = nextStop;
                remainingReturn.Remove(nextStop);
            }
        }

        // Final leg back to Head Office (only when returnToHeadOffice is true)
        if (returnToHeadOffice && isFeasible && !string.Equals(currentNode, headOfficeId, StringComparison.OrdinalIgnoreCase))
        {
            var leg = ComputeMatchedLeg(fullGraph, fwReturn, algorithmMode, step++, "Return to H.O.", currentNode, headOfficeId,
                ref dijkstraTotalMs, ref returnKm, ref fwTotalKm, ref allMatched, returnExpanded);
            legs.Add(leg);

            if (!leg.IsReachable)
            {
                isFeasible = false;
                failureReason = $"Cannot return from '{currentNode}' back to '{headOfficeId}'.";
            }
            else
            {
                visitSeq.Add(headOfficeId);
            }
        }

        double totalPrimaryKm = Math.Round(outboundKm + returnKm, 3);
        double? totalFwKmNullable = (runFloyd && fwReturn is not null && isFeasible) ? Math.Round(fwTotalKm, 3) : null;
        double displayKm = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? (totalFwKmNullable ?? totalPrimaryKm) : totalPrimaryKm;

        string algoTag = algorithmMode switch
        {
            RouteAlgorithmMode.DijkstraOnly => "Dijkstra",
            RouteAlgorithmMode.FloydWarshallOnly => "Floyd-Warshall",
            _ => "Dijkstra & Floyd-Warshall"
        };

        string summaryMsg = !isFeasible
            ? (failureReason ?? "Route could not be completed.")
            : (returnToHeadOffice
                ? $"{algoTag} Round-Trip computed: {legs.Count} legs, Total {displayKm:N3} km (Outbound {outboundKm:N3} km + Return {returnKm:N3} km)."
                : $"{algoTag} One-Way route computed: {legs.Count} legs, ends at {currentNode}, Total {displayKm:N3} km.");

        return new RoundTripPlanResult
        {
            IsFeasible = isFeasible,
            HeadOfficeId = headOfficeId,
            AlgorithmMode = algorithmMode,
            StrictBypassEnabled = strictBypassReturnNodesOnOutbound,
            ReturnToHeadOfficeEnabled = returnToHeadOffice,
            OutboundBranchIds = outboundList,
            ReturnOnlyBranchIds = returnList,
            FullVisitSequence = visitSeq,
            OutboundExpandedNodes = outboundExpanded,
            ReturnExpandedNodes = returnExpanded,
            Legs = legs,
            OutboundDistanceKm = Math.Round(outboundKm, 3),
            ReturnDistanceKm = Math.Round(returnKm, 3),
            TotalDijkstraDistanceKm = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? 0 : totalPrimaryKm,
            TotalFloydWarshallDistanceKm = totalFwKmNullable,
            TotalDijkstraTimeMs = runDijkstra ? Math.Round(dijkstraTotalMs, 4) : 0,
            TotalFloydWarshallTimeMs = runFloyd && fwReturn is not null ? Math.Round(fwTotalMs, 4) : null,
            AllLegsMatchBetweenAlgorithms = algorithmMode == RouteAlgorithmMode.Both && allMatched && isFeasible,
            FloydWarshallSkippedReason = fwSkippedReason,
            SummaryMessage = summaryMsg
        };
    }

    private RoundTripLegResult ComputeMatchedLeg(
        AdjacencyList graph,
        FloydWarshallResult? fwResult,
        RouteAlgorithmMode algorithmMode,
        int stepNumber,
        string phase,
        string fromNodeId,
        string toNodeId,
        ref double dijkstraTotalMs,
        ref double phaseKm,
        ref double fwTotalKm,
        ref bool allMatched,
        List<string> expandedSequence)
    {
        if (algorithmMode == RouteAlgorithmMode.FloydWarshallOnly)
        {
            var fwOnlyLeg = fwResult!.ReconstructPath(fromNodeId, toNodeId);
            if (!fwOnlyLeg.IsReachable)
            {
                return new RoundTripLegResult
                {
                    StepNumber = stepNumber,
                    Phase = phase,
                    FromNodeId = fromNodeId,
                    ToNodeId = toNodeId,
                    IsReachable = false,
                    DijkstraPathDisplay = "—",
                    DijkstraDistanceKm = 0,
                    DijkstraDisplayDistanceKm = null,
                    FloydWarshallPathDisplay = "Unreachable",
                    FloydWarshallDistanceKm = null,
                    DistancesMatch = false,
                    DijkstraMs = 0,
                    Status = "Unreachable"
                };
            }

            phaseKm += fwOnlyLeg.TotalDistanceKm;
            fwTotalKm += fwOnlyLeg.TotalDistanceKm;
            AppendExpandedPath(expandedSequence, fwOnlyLeg.PathSequence);

            return new RoundTripLegResult
            {
                StepNumber = stepNumber,
                Phase = phase,
                FromNodeId = fromNodeId,
                ToNodeId = toNodeId,
                IsReachable = true,
                DijkstraPathDisplay = "—",
                DijkstraDistanceKm = 0,
                DijkstraDisplayDistanceKm = null,
                FloydWarshallPathDisplay = fwOnlyLeg.PathDisplay,
                FloydWarshallDistanceKm = fwOnlyLeg.TotalDistanceKm,
                DistancesMatch = false,
                DijkstraMs = 0,
                Status = "Floyd-Warshall",
                PathNodes = fwOnlyLeg.PathSequence
            };
        }

        var tracedRun = _dijkstra.Run(graph, fromNodeId, captureTrace: true);
        dijkstraTotalMs += tracedRun.ExecutionTimeMs;
        var dLeg = tracedRun.PathsByDestination[toNodeId];
        var fwLeg = algorithmMode == RouteAlgorithmMode.Both ? fwResult?.ReconstructPath(fromNodeId, toNodeId) : null;

        if (!dLeg.IsReachable)
        {
            allMatched = false;
            return new RoundTripLegResult
            {
                StepNumber = stepNumber,
                Phase = phase,
                FromNodeId = fromNodeId,
                ToNodeId = toNodeId,
                IsReachable = false,
                DijkstraPathDisplay = "Unreachable",
                DijkstraDistanceKm = double.PositiveInfinity,
                DijkstraDisplayDistanceKm = null,
                FloydWarshallPathDisplay = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? "—" : (fwLeg?.PathDisplay ?? "Unreachable"),
                FloydWarshallDistanceKm = null,
                DistancesMatch = fwLeg is { IsReachable: false },
                DijkstraMs = Math.Round(tracedRun.ExecutionTimeMs, 4),
                Status = "Unreachable"
            };
        }

        bool legMatch = algorithmMode == RouteAlgorithmMode.Both && fwLeg is not null && fwLeg.IsReachable &&
                        Math.Abs(dLeg.TotalDistanceKm - fwLeg.TotalDistanceKm) < 1e-3;
        if (algorithmMode == RouteAlgorithmMode.Both && !legMatch) allMatched = false;

        phaseKm += dLeg.TotalDistanceKm;
        if (fwLeg is { IsReachable: true }) fwTotalKm += fwLeg.TotalDistanceKm;
        AppendExpandedPath(expandedSequence, dLeg.PathSequence);

        string status = algorithmMode == RouteAlgorithmMode.DijkstraOnly
            ? "Dijkstra"
            : (fwLeg is null ? "Dijkstra Only" : (legMatch ? "Exact Match" : "Mismatch"));

        return new RoundTripLegResult
        {
            StepNumber = stepNumber,
            Phase = phase,
            FromNodeId = fromNodeId,
            ToNodeId = toNodeId,
            IsReachable = true,
            DijkstraPathDisplay = dLeg.PathDisplay,
            DijkstraDistanceKm = dLeg.TotalDistanceKm,
            DijkstraDisplayDistanceKm = dLeg.TotalDistanceKm,
            FloydWarshallPathDisplay = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? "—" : (fwLeg?.PathDisplay ?? "Skipped (V limit)"),
            FloydWarshallDistanceKm = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? null : (fwLeg is { IsReachable: true } ? fwLeg.TotalDistanceKm : null),
            DistancesMatch = legMatch,
            DijkstraMs = Math.Round(tracedRun.ExecutionTimeMs, 4),
            Status = status,
            PathNodes = dLeg.PathSequence,
            TraceSteps = tracedRun.RelaxationSteps
        };
    }

    private static RoundTripLegResult CreateUnreachableLeg(
        int stepNumber,
        string phase,
        string fromNodeId,
        string toNodeId,
        FloydWarshallResult? fwResult,
        string? fwSkippedReason,
        double dijkstraMs,
        RouteAlgorithmMode algorithmMode)
    {
        var fwUnreach = algorithmMode != RouteAlgorithmMode.DijkstraOnly ? fwResult?.ReconstructPath(fromNodeId, toNodeId) : null;
        return new RoundTripLegResult
        {
            StepNumber = stepNumber,
            Phase = phase,
            FromNodeId = fromNodeId,
            ToNodeId = toNodeId,
            IsReachable = false,
            DijkstraPathDisplay = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? "—" : "Unreachable",
            DijkstraDistanceKm = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? 0 : double.PositiveInfinity,
            DijkstraDisplayDistanceKm = null,
            FloydWarshallPathDisplay = algorithmMode == RouteAlgorithmMode.DijkstraOnly
                ? "—"
                : (fwUnreach?.PathDisplay ?? (fwSkippedReason is not null ? "Skipped (V limit)" : "Unreachable")),
            FloydWarshallDistanceKm = null,
            DistancesMatch = algorithmMode == RouteAlgorithmMode.Both && fwUnreach is { IsReachable: false },
            DijkstraMs = Math.Round(dijkstraMs, 4),
            Status = "Unreachable"
        };
    }

    private static string? PickNearestReachableFromMatrix(FloydWarshallResult fw, string sourceId, IReadOnlyList<string> candidates)
    {
        if (!fw.IndexById.TryGetValue(sourceId, out int u))
            return null;

        string? bestId = null;
        double bestDist = double.PositiveInfinity;
        foreach (var c in candidates)
        {
            if (fw.IndexById.TryGetValue(c, out int v))
            {
                double d = fw.FinalMatrix[u, v];
                if (!double.IsPositiveInfinity(d) && d < bestDist)
                {
                    bestDist = d;
                    bestId = c;
                }
            }
        }
        return bestId;
    }

    private static string? PickNearestReachable(DijkstraResult result, IReadOnlyList<string> candidates)
    {
        string? bestId = null;
        double bestDist = double.PositiveInfinity;
        foreach (var c in candidates)
        {
            if (result.PathsByDestination.TryGetValue(c, out var path) && path.IsReachable && path.TotalDistanceKm < bestDist)
            {
                bestDist = path.TotalDistanceKm;
                bestId = c;
            }
        }
        return bestId;
    }

    private static void AppendExpandedPath(List<string> target, IReadOnlyList<string> legNodes)
    {
        for (int i = 0; i < legNodes.Count; i++)
        {
            if (target.Count > 0 && i == 0 && string.Equals(target[^1], legNodes[0], StringComparison.OrdinalIgnoreCase))
                continue;
            target.Add(legNodes[i]);
        }
    }

    private static AdjacencyList CloneExcludingNodes(AdjacencyList source, HashSet<string> excludedNodes)
    {
        var copy = new AdjacencyList();
        foreach (var node in source.Nodes)
        {
            if (!excludedNodes.Contains(node.NodeId))
                copy.AddNode(node);
        }

        foreach (var edge in source.GetAllDirectedEdges())
        {
            if (!excludedNodes.Contains(edge.SourceNodeId) && !excludedNodes.Contains(edge.DestinationNodeId))
                copy.AddDirectedEdge(edge);
        }
        return copy;
    }
}
