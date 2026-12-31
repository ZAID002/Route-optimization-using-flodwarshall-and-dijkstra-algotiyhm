using System.Diagnostics;
using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.Algorithms;

public sealed class HierarchicalTourLeg
{
    public int StepNumber { get; init; }
    public string Scope { get; init; } = string.Empty; // Branch Entry | Customer Visit | Direct Handoff | Return to H.O.
    public string Phase { get; init; } = string.Empty; // Outbound | Return | Return to H.O.
    public string BranchClusterId { get; init; } = string.Empty;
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

    public string EffectivePathDisplay => !IsReachable
        ? "Unreachable"
        : (PathNodes.Count > 0
            ? string.Join(" → ", PathNodes)
            : (!string.IsNullOrEmpty(DijkstraPathDisplay) && DijkstraPathDisplay != "—" ? DijkstraPathDisplay : FloydWarshallPathDisplay));

    public double? EffectiveDistanceKm => !IsReachable
        ? null
        : (DijkstraDisplayDistanceKm ?? FloydWarshallDistanceKm ?? (Status == "Floyd-Warshall" ? null : DijkstraDistanceKm));
}

public sealed class BranchClusterTourSummary
{
    public int VisitOrder { get; init; }
    public string BranchId { get; init; } = string.Empty;
    public string BranchName { get; init; } = string.Empty;
    public string CityHub { get; init; } = string.Empty;
    public string Phase { get; init; } = string.Empty;
    public int CustomerCount { get; init; }
    public string FirstCustomerId { get; init; } = "—";
    public string LastCustomerId { get; init; } = "—";
    public double EntryOrHandoffKm { get; init; }
    public double IntraCustomerTourKm { get; init; }
    public double ClusterTotalKm => Math.Round(EntryOrHandoffKm + IntraCustomerTourKm, 3);
    public string ParityStatus { get; init; } = string.Empty;
}

public sealed class HierarchicalTourResult
{
    public bool IsFeasible { get; init; }
    public string SummaryMessage { get; init; } = string.Empty;
    public string HeadOfficeId { get; init; } = string.Empty;
    public RouteAlgorithmMode AlgorithmMode { get; init; } = RouteAlgorithmMode.Both;
    public List<string> MacroBranchSequence { get; init; } = [];
    public List<BranchClusterTourSummary> BranchSummaries { get; init; } = [];
    public List<HierarchicalTourLeg> Legs { get; init; } = [];
    public Dictionary<string, List<Customer>> CustomersByBranch { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public int TotalBranchesVisited { get; init; }
    public int TotalCustomersVisited { get; init; }
    public double OutboundDistanceKm { get; init; }
    public double ReturnDistanceKm { get; init; }
    public double TotalDijkstraDistanceKm { get; init; }
    public double? TotalFloydWarshallDistanceKm { get; init; }
    public double TotalDijkstraTimeMs { get; init; }
    public double TotalFloydWarshallTimeMs { get; init; }
    public bool AllLegsMatchBetweenAlgorithms { get; init; }
    public string? FloydWarshallSkippedReason { get; init; }

    public double EffectiveTotalDistanceKm => AlgorithmMode == RouteAlgorithmMode.FloydWarshallOnly
        ? (TotalFloydWarshallDistanceKm ?? TotalDijkstraDistanceKm)
        : TotalDijkstraDistanceKm;

    public string MacroSequenceDisplay => MacroBranchSequence.Count > 0
        ? string.Join(" → ", MacroBranchSequence)
        : "No route computed";
}

/// <summary>
/// Option B (Direct Handoff) Two-Level Hierarchical Supply Tour Engine:
/// Level 1 (Macro): H.O. -> Outbound Branches -> Return-Only Branches -> H.O.
/// Level 2 (Micro): Inside each branch Bi, visits Bi's assigned customers using CustomerDistances + BranchCustomerDistances,
/// then hands off DIRECTLY from the last customer of Bi to the next branch Bi+1 (or H.O. on the final leg).
/// Every leg is computed & verified using BOTH Dijkstra and Floyd-Warshall.
/// </summary>
public sealed class HierarchicalTourService
{
    private readonly BranchRepository _branchRepo;
    private readonly CustomerRepository _customerRepo;
    private readonly DistanceRepository _distanceRepo;
    private readonly DijkstraAlgorithm _dijkstra = new();
    private readonly FloydWarshallAlgorithm _floydWarshall = new();
    private readonly RoundTripRouteService _macroPlanner = new();

    public HierarchicalTourService(DatabaseContext context)
    {
        _branchRepo = new BranchRepository(context);
        _customerRepo = new CustomerRepository(context);
        _distanceRepo = new DistanceRepository(context);
    }

    public HierarchicalTourResult PlanOptionBTour(
        AdjacencyList macroBranchGraph,
        string headOfficeId,
        IReadOnlyCollection<string> outboundBranchIds,
        IReadOnlyCollection<string> returnOnlyBranchIds,
        bool strictBypassReturnNodesOnOutbound = true,
        int? maxCustomersPerBranch = null,
        string? marketFilter = null,
        int floydWarshallMaxVertices = FloydWarshallAlgorithm.DefaultMaxVerticesLimit,
        bool returnToHeadOffice = true,
        RouteAlgorithmMode algorithmMode = RouteAlgorithmMode.Both)
    {
        bool runDijkstra = algorithmMode != RouteAlgorithmMode.FloydWarshallOnly;
        bool runFloyd = algorithmMode != RouteAlgorithmMode.DijkstraOnly;

        // Step 1: Determine Macro Branch Visit Order using Level-1 RoundTrip planner
        var macroPlan = _macroPlanner.PlanRoundTrip(
            macroBranchGraph,
            headOfficeId,
            outboundBranchIds,
            returnOnlyBranchIds,
            strictBypassReturnNodesOnOutbound,
            floydWarshallMaxVertices,
            returnToHeadOffice: returnToHeadOffice,
            algorithmMode: algorithmMode);

        if (!macroPlan.IsFeasible)
        {
            return new HierarchicalTourResult
            {
                IsFeasible = false,
                HeadOfficeId = headOfficeId,
                AlgorithmMode = algorithmMode,
                SummaryMessage = macroPlan.SummaryMessage,
                FloydWarshallSkippedReason = macroPlan.FloydWarshallSkippedReason
            };
        }

        var returnOnlySet = new HashSet<string>(macroPlan.ReturnOnlyBranchIds, StringComparer.OrdinalIgnoreCase);
        var orderedBranchStops = macroPlan.Legs
            .Where(l => !string.Equals(l.ToNodeId, headOfficeId, StringComparison.OrdinalIgnoreCase))
            .Select(l => (BranchId: l.ToNodeId, Phase: l.Phase))
            .ToList();

        var allBranchesById = _branchRepo.GetAll().ToDictionary(b => b.BranchId, StringComparer.OrdinalIgnoreCase);
        var legs = new List<HierarchicalTourLeg>();
        var branchSummaries = new List<BranchClusterTourSummary>();
        var customersByBranch = new Dictionary<string, List<Customer>>(StringComparer.OrdinalIgnoreCase);

        double dijkstraMs = 0;
        double fwMs = 0;
        double outboundKm = 0;
        double returnKm = 0;
        double fwTotalKm = 0;
        bool allMatch = algorithmMode == RouteAlgorithmMode.Both;
        bool feasible = true;
        string? skippedFwReason = macroPlan.FloydWarshallSkippedReason;
        string? failureMessage = null;

        int step = 1;
        int totalCustomersVisited = 0;
        string currentNodeId = headOfficeId;
        bool currentIsCustomer = false;

        // Pre-run macro Floyd-Warshall for initial HO -> firstBranch entry when enabled and within vertex guard
        FloydWarshallResult? fwMacroOutbound = null;
        FloydWarshallResult? fwMacroFull = null;
        if (runFloyd && macroBranchGraph.VertexCount <= floydWarshallMaxVertices)
        {
            fwMacroFull = _floydWarshall.Run(macroBranchGraph, floydWarshallMaxVertices, captureUpdateSamples: false);
            fwMs += fwMacroFull.ExecutionTimeMs;
            if (strictBypassReturnNodesOnOutbound && returnOnlySet.Count > 0 && macroPlan.OutboundBranchIds.Count > 0)
            {
                var outMacro = CloneExcludingNodes(macroBranchGraph, returnOnlySet);
                fwMacroOutbound = _floydWarshall.Run(outMacro, floydWarshallMaxVertices, captureUpdateSamples: false);
                fwMs += fwMacroOutbound.ExecutionTimeMs;
            }
            else
            {
                fwMacroOutbound = fwMacroFull;
            }
        }

        // Step 2: Visit each branch -> its assigned customers -> direct handoff to next branch
        for (int bIdx = 0; bIdx < orderedBranchStops.Count; bIdx++)
        {
            var (branchId, phase) = orderedBranchStops[bIdx];
            bool isOutboundPhase = string.Equals(phase, "Outbound", StringComparison.OrdinalIgnoreCase);
            bool branchAllMatched = algorithmMode == RouteAlgorithmMode.Both;

            // 2a. Move from currentNodeId (H.O. or previous branch's last customer!) -> branchId
            double entryKm;
            if (string.Equals(currentNodeId, headOfficeId, StringComparison.OrdinalIgnoreCase))
            {
                var entryGraph = (isOutboundPhase && strictBypassReturnNodesOnOutbound && returnOnlySet.Count > 0)
                    ? CloneExcludingNodes(macroBranchGraph, returnOnlySet)
                    : macroBranchGraph;
                var entryFw = isOutboundPhase ? fwMacroOutbound : fwMacroFull;

                var entryLeg = ExecuteMatchedPairLeg(
                    entryGraph, entryFw, algorithmMode, step++, "Branch Entry", phase, branchId,
                    currentNodeId, branchId, ref dijkstraMs, ref allMatch, ref branchAllMatched);
                legs.Add(entryLeg);

                if (!entryLeg.IsReachable)
                {
                    feasible = false;
                    failureMessage = $"Branch '{branchId}' is unreachable from '{currentNodeId}'.";
                    break;
                }

                entryKm = entryLeg.EffectiveDistanceKm ?? 0;
                if (isOutboundPhase) outboundKm += entryKm; else returnKm += entryKm;
                if (entryLeg.FloydWarshallDistanceKm.HasValue) fwTotalKm += entryLeg.FloydWarshallDistanceKm.Value;
            }
            else
            {
                // Option B Direct Handoff from currentNodeId (last customer of previous branch) -> branchId
                var excluded = (isOutboundPhase && strictBypassReturnNodesOnOutbound && returnOnlySet.Count > 0)
                    ? returnOnlySet
                    : null;
                var handoffGraph = BuildHandoffGraph(macroBranchGraph, currentNodeId, currentIsCustomer, excluded);
                var handoffFw = runFloyd
                    ? RunFloydWarshallIfWithinLimit(handoffGraph, floydWarshallMaxVertices, ref fwMs, ref skippedFwReason)
                    : null;

                if (algorithmMode == RouteAlgorithmMode.FloydWarshallOnly && handoffFw is null)
                {
                    feasible = false;
                    failureMessage = skippedFwReason ?? "Graph exceeded Floyd-Warshall vertex limit.";
                    break;
                }

                string scope = currentIsCustomer ? "Direct Handoff" : "Branch Transit";
                var handoffLeg = ExecuteMatchedPairLeg(
                    handoffGraph, handoffFw, algorithmMode, step++, scope, phase, branchId,
                    currentNodeId, branchId, ref dijkstraMs, ref allMatch, ref branchAllMatched);
                legs.Add(handoffLeg);

                if (!handoffLeg.IsReachable)
                {
                    feasible = false;
                    failureMessage = $"Cannot hand off from '{currentNodeId}' to branch '{branchId}'.";
                    break;
                }

                entryKm = handoffLeg.EffectiveDistanceKm ?? 0;
                if (isOutboundPhase) outboundKm += entryKm; else returnKm += entryKm;
                if (handoffLeg.FloydWarshallDistanceKm.HasValue) fwTotalKm += handoffLeg.FloydWarshallDistanceKm.Value;
            }

            currentNodeId = branchId;
            currentIsCustomer = false;

            // 2b. Load assigned customers of branchId & compute intra-cluster customer tour
            var assignedCustomers = LoadBranchCustomers(branchId, maxCustomersPerBranch, marketFilter);
            customersByBranch[branchId] = assignedCustomers;
            double intraCustomerKm = 0;

            if (assignedCustomers.Count > 0)
            {
                var branchNode = macroBranchGraph.GetNode(branchId) ?? CreateBranchGraphNode(allBranchesById.GetValueOrDefault(branchId), branchId);
                var localGraph = BuildLocalBranchCustomerGraph(branchNode, assignedCustomers);
                var localFw = runFloyd
                    ? RunFloydWarshallIfWithinLimit(localGraph, floydWarshallMaxVertices, ref fwMs, ref skippedFwReason)
                    : null;

                if (algorithmMode == RouteAlgorithmMode.FloydWarshallOnly && localFw is null)
                {
                    feasible = false;
                    failureMessage = skippedFwReason ?? $"Customer cluster for '{branchId}' exceeded Floyd-Warshall vertex limit.";
                    break;
                }

                var remainingCustIds = assignedCustomers.Select(c => c.CustomerId).ToList();
                string localCurr = branchId;

                while (remainingCustIds.Count > 0)
                {
                    string? nextCust;
                    if (runDijkstra)
                    {
                        var probe = _dijkstra.Run(localGraph, localCurr, captureTrace: false);
                        dijkstraMs += probe.ExecutionTimeMs;
                        nextCust = PickNearestReachable(probe, remainingCustIds);
                    }
                    else
                    {
                        nextCust = PickNearestReachableFromMatrix(localFw!, localCurr, remainingCustIds);
                    }

                    if (nextCust is null)
                    {
                        feasible = false;
                        failureMessage = $"Customer '{remainingCustIds[0]}' in branch '{branchId}' is unreachable.";
                        branchAllMatched = false;
                        allMatch = false;
                        legs.Add(new HierarchicalTourLeg
                        {
                            StepNumber = step++,
                            Scope = "Customer Visit",
                            Phase = phase,
                            BranchClusterId = branchId,
                            FromNodeId = localCurr,
                            ToNodeId = remainingCustIds[0],
                            IsReachable = false,
                            DijkstraPathDisplay = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? "—" : "Unreachable",
                            DijkstraDistanceKm = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? 0 : double.PositiveInfinity,
                            DijkstraDisplayDistanceKm = null,
                            FloydWarshallPathDisplay = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? "—" : "Unreachable",
                            Status = "Unreachable"
                        });
                        break;
                    }

                    var cLeg = ExecuteMatchedPairLeg(
                        localGraph, localFw, algorithmMode, step++, "Customer Visit", phase, branchId,
                        localCurr, nextCust, ref dijkstraMs, ref allMatch, ref branchAllMatched);
                    legs.Add(cLeg);

                    double legDist = cLeg.EffectiveDistanceKm ?? 0;
                    intraCustomerKm += legDist;
                    if (isOutboundPhase) outboundKm += legDist; else returnKm += legDist;
                    if (cLeg.FloydWarshallDistanceKm.HasValue) fwTotalKm += cLeg.FloydWarshallDistanceKm.Value;

                    localCurr = nextCust;
                    totalCustomersVisited++;
                    remainingCustIds.Remove(nextCust);
                }

                if (!feasible) break;

                currentNodeId = localCurr;
                currentIsCustomer = true;
            }

            var brInfo = allBranchesById.GetValueOrDefault(branchId);
            string parityStatus = algorithmMode switch
            {
                RouteAlgorithmMode.DijkstraOnly => "Dijkstra",
                RouteAlgorithmMode.FloydWarshallOnly => "Floyd-Warshall",
                _ => skippedFwReason is not null && !branchAllMatched ? "Dijkstra Only" : (branchAllMatched ? "Exact Match" : "Check")
            };

            branchSummaries.Add(new BranchClusterTourSummary
            {
                VisitOrder = bIdx + 1,
                BranchId = branchId,
                BranchName = brInfo?.BranchName ?? branchId,
                CityHub = brInfo?.CityHub ?? string.Empty,
                Phase = phase,
                CustomerCount = assignedCustomers.Count,
                FirstCustomerId = assignedCustomers.FirstOrDefault()?.CustomerId ?? "—",
                LastCustomerId = currentIsCustomer ? currentNodeId : "—",
                EntryOrHandoffKm = Math.Round(entryKm, 3),
                IntraCustomerTourKm = Math.Round(intraCustomerKm, 3),
                ParityStatus = parityStatus
            });
        }

        // Step 3: Final Option B Return from last customer (or last branch) back to H.O. (only when returnToHeadOffice is true)
        if (returnToHeadOffice && feasible && !string.Equals(currentNodeId, headOfficeId, StringComparison.OrdinalIgnoreCase))
        {
            var finalGraph = BuildHandoffGraph(macroBranchGraph, currentNodeId, currentIsCustomer, excludedNodes: null);
            var finalFw = runFloyd
                ? RunFloydWarshallIfWithinLimit(finalGraph, floydWarshallMaxVertices, ref fwMs, ref skippedFwReason)
                : null;

            if (algorithmMode == RouteAlgorithmMode.FloydWarshallOnly && finalFw is null)
            {
                feasible = false;
                failureMessage = skippedFwReason ?? "Return graph exceeded Floyd-Warshall vertex limit.";
            }
            else
            {
                bool dummy = true;
                var backLeg = ExecuteMatchedPairLeg(
                    finalGraph, finalFw, algorithmMode, step++, "Return to H.O.", "Return to H.O.", headOfficeId,
                    currentNodeId, headOfficeId, ref dijkstraMs, ref allMatch, ref dummy);
                legs.Add(backLeg);

                if (!backLeg.IsReachable)
                {
                    feasible = false;
                    failureMessage = $"Cannot return from '{currentNodeId}' back to '{headOfficeId}'.";
                }
                else
                {
                    returnKm += backLeg.EffectiveDistanceKm ?? 0;
                    if (backLeg.FloydWarshallDistanceKm.HasValue) fwTotalKm += backLeg.FloydWarshallDistanceKm.Value;
                }
            }
        }

        double totalPrimaryKm = Math.Round(outboundKm + returnKm, 3);
        double? fwTotalNullable = runFloyd && feasible && legs.All(l => l.FloydWarshallDistanceKm.HasValue)
            ? Math.Round(fwTotalKm, 3)
            : null;
        double displayKm = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? (fwTotalNullable ?? totalPrimaryKm) : totalPrimaryKm;

        string algoTag = algorithmMode switch
        {
            RouteAlgorithmMode.DijkstraOnly => "Dijkstra",
            RouteAlgorithmMode.FloydWarshallOnly => "Floyd-Warshall",
            _ => "Dijkstra & Floyd-Warshall"
        };

        return new HierarchicalTourResult
        {
            IsFeasible = feasible,
            HeadOfficeId = headOfficeId,
            AlgorithmMode = algorithmMode,
            MacroBranchSequence = macroPlan.FullVisitSequence,
            BranchSummaries = branchSummaries,
            Legs = legs,
            CustomersByBranch = customersByBranch,
            TotalBranchesVisited = branchSummaries.Count,
            TotalCustomersVisited = totalCustomersVisited,
            OutboundDistanceKm = Math.Round(outboundKm, 3),
            ReturnDistanceKm = Math.Round(returnKm, 3),
            TotalDijkstraDistanceKm = algorithmMode == RouteAlgorithmMode.FloydWarshallOnly ? 0 : totalPrimaryKm,
            TotalFloydWarshallDistanceKm = fwTotalNullable,
            TotalDijkstraTimeMs = runDijkstra ? Math.Round(dijkstraMs, 4) : 0,
            TotalFloydWarshallTimeMs = runFloyd ? Math.Round(fwMs, 4) : 0,
            AllLegsMatchBetweenAlgorithms = algorithmMode == RouteAlgorithmMode.Both && feasible && allMatch && fwTotalNullable.HasValue,
            FloydWarshallSkippedReason = skippedFwReason,
            SummaryMessage = !feasible
                ? (failureMessage ?? "Tour could not be completed.")
                : (returnToHeadOffice
                    ? $"Option B ({algoTag}) Tour Complete: {branchSummaries.Count} branch(es), {totalCustomersVisited} customer(s), {legs.Count} legs, Total {displayKm:N3} km."
                    : $"Option B ({algoTag}) One-Way Tour Complete: {branchSummaries.Count} branch(es), {totalCustomersVisited} customer(s), ends at {currentNodeId}, Total {displayKm:N3} km.")
        };
    }

    private HierarchicalTourLeg ExecuteMatchedPairLeg(
        AdjacencyList graph,
        FloydWarshallResult? fwResult,
        RouteAlgorithmMode algorithmMode,
        int stepNumber,
        string scope,
        string phase,
        string clusterBranchId,
        string fromId,
        string toId,
        ref double dijkstraMs,
        ref bool allMatch,
        ref bool branchMatch)
    {
        if (algorithmMode == RouteAlgorithmMode.FloydWarshallOnly)
        {
            var fwOnlyLeg = fwResult!.ReconstructPath(fromId, toId);
            if (!fwOnlyLeg.IsReachable)
            {
                return new HierarchicalTourLeg
                {
                    StepNumber = stepNumber,
                    Scope = scope,
                    Phase = phase,
                    BranchClusterId = clusterBranchId,
                    FromNodeId = fromId,
                    ToNodeId = toId,
                    IsReachable = false,
                    DijkstraPathDisplay = "—",
                    DijkstraDistanceKm = 0,
                    DijkstraDisplayDistanceKm = null,
                    FloydWarshallPathDisplay = "Unreachable",
                    FloydWarshallDistanceKm = null,
                    Status = "Unreachable"
                };
            }

            return new HierarchicalTourLeg
            {
                StepNumber = stepNumber,
                Scope = scope,
                Phase = phase,
                BranchClusterId = clusterBranchId,
                FromNodeId = fromId,
                ToNodeId = toId,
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

        var dRun = _dijkstra.Run(graph, fromId, captureTrace: false);
        dijkstraMs += dRun.ExecutionTimeMs;
        var dLeg = dRun.PathsByDestination[toId];
        var fwLeg = algorithmMode == RouteAlgorithmMode.Both ? fwResult?.ReconstructPath(fromId, toId) : null;

        if (!dLeg.IsReachable)
        {
            allMatch = false;
            branchMatch = false;
            return new HierarchicalTourLeg
            {
                StepNumber = stepNumber,
                Scope = scope,
                Phase = phase,
                BranchClusterId = clusterBranchId,
                FromNodeId = fromId,
                ToNodeId = toId,
                IsReachable = false,
                DijkstraPathDisplay = "Unreachable",
                DijkstraDistanceKm = double.PositiveInfinity,
                DijkstraDisplayDistanceKm = null,
                FloydWarshallPathDisplay = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? "—" : (fwLeg?.PathDisplay ?? "Unreachable"),
                FloydWarshallDistanceKm = null,
                Status = "Unreachable"
            };
        }

        bool match = algorithmMode == RouteAlgorithmMode.Both && fwLeg is not null && fwLeg.IsReachable &&
                     Math.Abs(dLeg.TotalDistanceKm - fwLeg.TotalDistanceKm) < 1e-3;
        if (algorithmMode == RouteAlgorithmMode.Both && !match)
        {
            allMatch = false;
            branchMatch = false;
        }

        string status = algorithmMode == RouteAlgorithmMode.DijkstraOnly
            ? "Dijkstra"
            : (fwLeg is null ? "Dijkstra Only" : (match ? "Exact Match" : "Mismatch"));

        return new HierarchicalTourLeg
        {
            StepNumber = stepNumber,
            Scope = scope,
            Phase = phase,
            BranchClusterId = clusterBranchId,
            FromNodeId = fromId,
            ToNodeId = toId,
            IsReachable = true,
            DijkstraPathDisplay = dLeg.PathDisplay,
            DijkstraDistanceKm = dLeg.TotalDistanceKm,
            DijkstraDisplayDistanceKm = dLeg.TotalDistanceKm,
            FloydWarshallPathDisplay = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? "—" : (fwLeg?.PathDisplay ?? "Skipped (V limit)"),
            FloydWarshallDistanceKm = algorithmMode == RouteAlgorithmMode.DijkstraOnly ? null : (fwLeg is { IsReachable: true } ? fwLeg.TotalDistanceKm : null),
            DistancesMatch = match,
            DijkstraMs = Math.Round(dRun.ExecutionTimeMs, 4),
            Status = status,
            PathNodes = dLeg.PathSequence
        };
    }

    private static string? PickNearestReachableFromMatrix(FloydWarshallResult fw, string sourceId, IReadOnlyList<string> candidates)
    {
        if (!fw.IndexById.TryGetValue(sourceId, out int u))
            return null;

        string? best = null;
        double bestDist = double.PositiveInfinity;
        foreach (var id in candidates)
        {
            if (fw.IndexById.TryGetValue(id, out int v))
            {
                double d = fw.FinalMatrix[u, v];
                if (!double.IsPositiveInfinity(d) && d < bestDist)
                {
                    bestDist = d;
                    best = id;
                }
            }
        }
        return best;
    }

    private FloydWarshallResult? RunFloydWarshallIfWithinLimit(
        AdjacencyList graph,
        int maxVerticesLimit,
        ref double fwMs,
        ref string? skippedReason)
    {
        if (graph.VertexCount > maxVerticesLimit)
        {
            skippedReason ??= $"Subgraph exceeded vertex limit ({graph.VertexCount} > {maxVerticesLimit}).";
            return null;
        }

        var fw = _floydWarshall.Run(graph, maxVerticesLimit, captureUpdateSamples: false);
        fwMs += fw.ExecutionTimeMs;
        return fw;
    }

    private List<Customer> LoadBranchCustomers(string branchId, int? maxCustomers, string? marketFilter)
    {
        var all = _customerRepo.Query(assignedBranch: branchId, limit: 2000);
        IEnumerable<Customer> filtered = all;
        if (!string.IsNullOrWhiteSpace(marketFilter) && !marketFilter.Equals("All Markets", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(c => c.Market.Contains(marketFilter.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        if (maxCustomers.HasValue && maxCustomers.Value > 0)
        {
            filtered = filtered.Take(maxCustomers.Value);
        }
        return filtered.ToList();
    }

    private AdjacencyList BuildLocalBranchCustomerGraph(GraphNode branchNode, List<Customer> customers)
    {
        var g = new AdjacencyList();
        g.AddNode(branchNode);
        foreach (var c in customers)
        {
            g.AddNode(new GraphNode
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

        var custIds = customers.Select(c => c.CustomerId).ToList();
        var bcEdges = _distanceRepo.GetBranchCustomerDistancesForSubset(new[] { branchNode.NodeId }, custIds);
        foreach (var e in bcEdges)
        {
            g.AddUndirectedEdge(e.SourceId, e.DestinationId, e.DistanceKm, GraphEdgeType.BranchToCustomer,
                e.SourceDataset, DistanceStatus.EstimatedHaversine125);
        }

        // Fallback if a custom DB only populated Assigned_distance_km on Customers
        foreach (var c in customers)
        {
            if (c.AssignedDistanceKm.HasValue &&
                !g.GetNeighbors(branchNode.NodeId).Any(e => string.Equals(e.DestinationNodeId, c.CustomerId, StringComparison.OrdinalIgnoreCase)))
            {
                g.AddUndirectedEdge(branchNode.NodeId, c.CustomerId, c.AssignedDistanceKm.Value,
                    GraphEdgeType.BranchToCustomer, "Customers.Assigned_distance_km", DistanceStatus.EstimatedHaversine125);
            }
        }

        if (custIds.Count > 1)
        {
            var ccEdges = _distanceRepo.GetCustomerDistancesForSubset(custIds);
            foreach (var e in ccEdges)
            {
                g.AddUndirectedEdge(e.SourceId, e.DestinationId, e.DistanceKm, GraphEdgeType.CustomerToCustomer,
                    e.SourceDataset, DistanceStatus.EstimatedHaversine125);
            }
        }

        return g;
    }

    private AdjacencyList BuildHandoffGraph(
        AdjacencyList macroGraph,
        string sourceNodeId,
        bool sourceIsCustomer,
        HashSet<string>? excludedNodes)
    {
        var g = CloneExcludingNodes(macroGraph, excludedNodes ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        if (!sourceIsCustomer)
            return g;

        var cust = _customerRepo.GetById(sourceNodeId);
        if (cust is null)
            return g;

        g.AddNode(new GraphNode
        {
            NodeId = cust.CustomerId,
            Name = cust.CustomerName,
            NodeType = GraphNodeType.Customer,
            CityHub = cust.CityHub,
            DatabaseSourceId = cust.CustomerId,
            Latitude = cust.Latitude,
            Longitude = cust.Longitude,
            IsSynthetic = cust.IsSynthetic,
            RecordStatus = cust.RecordStatus
        });

        var branchIds = g.Nodes
            .Where(n => n.NodeType == GraphNodeType.Branch)
            .Select(n => n.NodeId)
            .ToList();

        if (branchIds.Count > 0)
        {
            var bcEdges = _distanceRepo.GetBranchCustomerDistancesForSubset(branchIds, new[] { sourceNodeId });
            foreach (var e in bcEdges)
            {
                g.AddUndirectedEdge(e.DestinationId, e.SourceId, e.DistanceKm, GraphEdgeType.BranchToCustomer,
                    e.SourceDataset, DistanceStatus.EstimatedHaversine125);
            }

            if (cust.AssignedDistanceKm.HasValue &&
                branchIds.Contains(cust.AssignedBranch, StringComparer.OrdinalIgnoreCase) &&
                !g.GetNeighbors(sourceNodeId).Any(e => string.Equals(e.DestinationNodeId, cust.AssignedBranch, StringComparison.OrdinalIgnoreCase)))
            {
                g.AddUndirectedEdge(sourceNodeId, cust.AssignedBranch, cust.AssignedDistanceKm.Value,
                    GraphEdgeType.BranchToCustomer, "Customers.Assigned_distance_km", DistanceStatus.EstimatedHaversine125);
            }
        }

        return g;
    }

    private static GraphNode CreateBranchGraphNode(Branch? branch, string fallbackId) => new()
    {
        NodeId = fallbackId,
        Name = branch?.BranchName ?? fallbackId,
        NodeType = GraphNodeType.Branch,
        CityHub = branch?.CityHub ?? string.Empty,
        DatabaseSourceId = fallbackId,
        Latitude = branch?.Latitude,
        Longitude = branch?.Longitude,
        IsSynthetic = branch?.IsSynthetic ?? false,
        RecordStatus = branch?.RecordStatus ?? string.Empty
    };

    private static string? PickNearestReachable(DijkstraResult result, IReadOnlyList<string> candidates)
    {
        string? best = null;
        double bestDist = double.PositiveInfinity;
        foreach (var id in candidates)
        {
            if (result.PathsByDestination.TryGetValue(id, out var p) && p.IsReachable && p.TotalDistanceKm < bestDist)
            {
                bestDist = p.TotalDistanceKm;
                best = id;
            }
        }
        return best;
    }

    private static AdjacencyList CloneExcludingNodes(AdjacencyList source, HashSet<string> excluded)
    {
        var copy = new AdjacencyList();
        foreach (var node in source.Nodes)
        {
            if (!excluded.Contains(node.NodeId))
                copy.AddNode(node);
        }
        foreach (var edge in source.GetAllDirectedEdges())
        {
            if (!excluded.Contains(edge.SourceNodeId) && !excluded.Contains(edge.DestinationNodeId))
                copy.AddDirectedEdge(edge);
        }
        return copy;
    }
}
