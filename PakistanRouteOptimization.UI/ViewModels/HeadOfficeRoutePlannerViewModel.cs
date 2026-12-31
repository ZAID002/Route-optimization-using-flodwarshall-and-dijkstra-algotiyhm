using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class RouteStopOption : ObservableObject
{
    private bool _isIncluded;
    private bool _visitOnReturnOnly;

    public string BranchId { get; init; } = string.Empty;
    public string BranchName { get; init; } = string.Empty;
    public string CityHub { get; init; } = string.Empty;
    public bool IsSynthetic { get; init; }
    public string HoLinkLabel { get; init; } = string.Empty;

    public bool IsIncluded
    {
        get => _isIncluded;
        set
        {
            if (SetProperty(ref _isIncluded, value) && !value && _visitOnReturnOnly)
            {
                _visitOnReturnOnly = false;
                OnPropertyChanged(nameof(VisitOnReturnOnly));
            }
        }
    }

    public bool VisitOnReturnOnly
    {
        get => _visitOnReturnOnly;
        set
        {
            if (SetProperty(ref _visitOnReturnOnly, value) && value && !_isIncluded)
            {
                _isIncluded = true;
                OnPropertyChanged(nameof(IsIncluded));
            }
        }
    }

    public string DisplayTitle => $"{BranchId} • {BranchName}";
}

public sealed class HeadOfficeRoutePlannerViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;
    private readonly List<RouteStopOption> _allBranchOptions = new();

    private string _selectedCityHub = "Karachi";
    private string _branchSearchText = string.Empty;
    private bool _strictBypassOnOutbound = true;
    private bool _stopAtLastBranch;
    private bool _includeCityTransitBranches = true;
    private bool _showEdgeLabels = true;
    private bool _hasActivePath;
    private bool _isGraphFullScreen;

    private Branch? _quickLinkBranch;
    private string _quickLinkDistanceText = string.Empty;

    private string _hoStatusBanner = string.Empty;
    private string _fullSequenceText = "Select branches and click 'Run Dijkstra & Floyd-Warshall' to view both the route table and graph.";
    private string _outboundSummaryText = "—";
    private string _returnSummaryText = "—";
    private string _totalDistanceText = "—";
    private string _algorithmParityText = "Not Run Yet";
    private string _algorithmTimingText = "Dijkstra: — | Floyd-Warshall: —";
    private string _graphCaptionText = "Network Graph Preview";
    private GraphNodeVisual? _selectedGraphNode;

    public override AppScreen ScreenId => AppScreen.HeadOfficeRoutePlanner;
    public override string PageTitle => "H.O. Round-Trip Planner";
    public override string Breadcrumb => "Home / Graph & Algorithms / H.O. Route Planner";
    public override string Subtitle => "Outbound-only: Run Dijkstra or Floyd-Warshall • Return mode: Run Floyd-Warshall on both Outbound & Return";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<RouteStopOption> VisibleBranchStops { get; } = new();
    public ObservableCollection<Branch> QuickLinkBranchOptions { get; } = new();
    public ObservableCollection<RoundTripLegResult> RouteLegs { get; } = new();
    public ObservableCollection<GraphNodeVisual> VisualNodes { get; } = new();
    public ObservableCollection<GraphEdgeVisual> VisualEdges { get; } = new();

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set
        {
            if (SetProperty(ref _selectedCityHub, value))
            {
                RefreshFilteredStops();
                RenderPreviewGraph();
            }
        }
    }

    public string BranchSearchText
    {
        get => _branchSearchText;
        set
        {
            if (SetProperty(ref _branchSearchText, value))
                RefreshFilteredStops();
        }
    }

    public bool StrictBypassOnOutbound { get => _strictBypassOnOutbound; set => SetProperty(ref _strictBypassOnOutbound, value); }
    public bool StopAtLastBranch
    {
        get => _stopAtLastBranch;
        set
        {
            if (SetProperty(ref _stopAtLastBranch, value))
                RaiseAlgorithmModeChanged();
        }
    }

    public bool IsReturnActive => !StopAtLastBranch || _allBranchOptions.Any(b => b.IsIncluded && b.VisitOnReturnOnly);
    public bool IsOutboundOnlyMode => !IsReturnActive;

    private void RaiseAlgorithmModeChanged()
    {
        OnPropertyChanged(nameof(IsReturnActive));
        OnPropertyChanged(nameof(IsOutboundOnlyMode));
    }
    public bool IncludeCityTransitBranches
    {
        get => _includeCityTransitBranches;
        set
        {
            if (SetProperty(ref _includeCityTransitBranches, value))
                RenderPreviewGraph();
        }
    }
    public bool ShowEdgeLabels { get => _showEdgeLabels; set => SetProperty(ref _showEdgeLabels, value); }
    public bool HasActivePath { get => _hasActivePath; set => SetProperty(ref _hasActivePath, value); }
    public bool IsGraphFullScreen
    {
        get => _isGraphFullScreen;
        set
        {
            if (SetProperty(ref _isGraphFullScreen, value))
                OnPropertyChanged(nameof(FullScreenButtonText));
        }
    }
    public string FullScreenButtonText => IsGraphFullScreen ? "← Show Table + Graph" : "⛶ Full Screen Graph";

    public Branch? QuickLinkBranch { get => _quickLinkBranch; set => SetProperty(ref _quickLinkBranch, value); }
    public string QuickLinkDistanceText { get => _quickLinkDistanceText; set => SetProperty(ref _quickLinkDistanceText, value); }

    public string HoStatusBanner { get => _hoStatusBanner; set => SetProperty(ref _hoStatusBanner, value); }
    public string FullSequenceText { get => _fullSequenceText; set => SetProperty(ref _fullSequenceText, value); }
    public string OutboundSummaryText { get => _outboundSummaryText; set => SetProperty(ref _outboundSummaryText, value); }
    public string ReturnSummaryText { get => _returnSummaryText; set => SetProperty(ref _returnSummaryText, value); }
    public string TotalDistanceText { get => _totalDistanceText; set => SetProperty(ref _totalDistanceText, value); }
    public string AlgorithmParityText { get => _algorithmParityText; set => SetProperty(ref _algorithmParityText, value); }
    public string AlgorithmTimingText { get => _algorithmTimingText; set => SetProperty(ref _algorithmTimingText, value); }
    public string GraphCaptionText { get => _graphCaptionText; set => SetProperty(ref _graphCaptionText, value); }
    public GraphNodeVisual? SelectedGraphNode { get => _selectedGraphNode; set => SetProperty(ref _selectedGraphNode, value); }
    public RouteVehicleCostState VehicleCost { get; }

    public ICommand RunRoundTripCommand { get; }
    public ICommand RunDijkstraOutboundCommand { get; }
    public ICommand RunFloydWarshallCommand { get; }
    public ICommand AddQuickHoLinkCommand { get; }
    public ICommand OpenHoConfigCommand { get; }
    public ICommand OpenVehicleMgmtCommand { get; }
    public ICommand SelectSampleStopsCommand { get; }
    public ICommand ClearAllStopsCommand { get; }
    public ICommand ToggleGraphFullScreenCommand { get; }
    public ICommand NodeClickCommand { get; }

    public HeadOfficeRoutePlannerViewModel(
        AppWorkspaceService workspace,
        INavigationService navigationService,
        IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;
        VehicleCost = new RouteVehicleCostState(workspace);

        RunDijkstraOutboundCommand = new RelayCommand(() => ExecuteRoundTrip(RouteAlgorithmMode.DijkstraOnly));
        RunFloydWarshallCommand = new RelayCommand(() => ExecuteRoundTrip(RouteAlgorithmMode.FloydWarshallOnly));
        RunRoundTripCommand = new RelayCommand(() => ExecuteRoundTrip(IsReturnActive ? RouteAlgorithmMode.FloydWarshallOnly : RouteAlgorithmMode.DijkstraOnly));
        AddQuickHoLinkCommand = new RelayCommand(AddQuickHoLink);
        OpenHoConfigCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.HeadOfficeConfiguration));
        OpenVehicleMgmtCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.VehicleManagement));
        SelectSampleStopsCommand = new RelayCommand(SelectSampleStops);
        ToggleGraphFullScreenCommand = new RelayCommand(() => IsGraphFullScreen = !IsGraphFullScreen);
        ClearAllStopsCommand = new RelayCommand(() =>
        {
            foreach (var b in _allBranchOptions)
            {
                b.IsIncluded = false;
                b.VisitOnReturnOnly = false;
            }
            RouteLegs.Clear();
            HasActivePath = false;
            RenderPreviewGraph();
        });
        NodeClickCommand = new RelayCommand(p =>
        {
            if (p is GraphNodeVisual node)
            {
                foreach (var n in VisualNodes) n.IsSelected = false;
                node.IsSelected = true;
                SelectedGraphNode = node;
            }
        });

        _workspace.DatabaseChanged += (_, _) => ReloadFromDatabase();
        ReloadFromDatabase();
    }

    public override void OnNavigatedTo() => ReloadFromDatabase();

    private void ReloadFromDatabase()
    {
        var previousSelected = _allBranchOptions
            .Where(x => x.IsIncluded)
            .ToDictionary(x => x.BranchId, x => x.VisitOnReturnOnly, StringComparer.OrdinalIgnoreCase);

        CityHubOptions.Clear();
        CityHubOptions.Add("All Cities");
        foreach (var c in _workspace.Cities.GetAll())
            CityHubOptions.Add(c.CityHub);

        if (!CityHubOptions.Contains(_selectedCityHub))
            _selectedCityHub = CityHubOptions.Contains("Karachi") ? "Karachi" : (CityHubOptions.FirstOrDefault() ?? "All Cities");
        OnPropertyChanged(nameof(SelectedCityHub));

        var hoProfile = _workspace.Distances.GetHeadOfficeProfile();
        var hoConns = _workspace.Distances.GetHeadOfficeConnections(hoProfile.HeadOfficeId)
            .ToDictionary(c => c.BranchId, StringComparer.OrdinalIgnoreCase);

        HoStatusBanner = hoConns.Count == 0
            ? $"Head Office ({hoProfile.HeadOfficeId}) has 0 configured branch links in HeadOfficeConnections. Add at least one H.O. → Branch distance below (or in Head Office Config) so H.O. routes can start."
            : $"Head Office: {hoProfile.HeadOfficeId} ({hoProfile.Name}) • {hoConns.Count} configured link(s) to branches.";

        var allBranches = _workspace.Branches.GetAll();
        string? prevQuickId = QuickLinkBranch?.BranchId;
        QuickLinkBranchOptions.Clear();
        foreach (var b in allBranches) QuickLinkBranchOptions.Add(b);
        QuickLinkBranch = (prevQuickId is not null
            ? QuickLinkBranchOptions.FirstOrDefault(b => string.Equals(b.BranchId, prevQuickId, StringComparison.OrdinalIgnoreCase))
            : null)
            ?? QuickLinkBranchOptions.FirstOrDefault(b => b.CityHub == _selectedCityHub)
            ?? QuickLinkBranchOptions.FirstOrDefault();

        _allBranchOptions.Clear();
        foreach (var b in allBranches)
        {
            bool wasSelected = previousSelected.TryGetValue(b.BranchId, out bool wasReturn);
            var stopOpt = new RouteStopOption
            {
                BranchId = b.BranchId,
                BranchName = b.BranchName,
                CityHub = b.CityHub,
                IsSynthetic = b.IsSynthetic,
                HoLinkLabel = hoConns.TryGetValue(b.BranchId, out var conn) ? $"H.O. Link: {conn.DistanceKm:N1} km" : string.Empty,
                IsIncluded = wasSelected,
                VisitOnReturnOnly = wasReturn
            };
            stopOpt.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(RouteStopOption.IsIncluded) or nameof(RouteStopOption.VisitOnReturnOnly))
                    RaiseAlgorithmModeChanged();
            };
            _allBranchOptions.Add(stopOpt);
        }
        RaiseAlgorithmModeChanged();

        RefreshFilteredStops();
        VehicleCost.RefreshFleet();
        if (previousSelected.Count == 0 && RouteLegs.Count == 0)
            SelectSampleStops();
        else
            RenderPreviewGraph();
    }

    private void RefreshFilteredStops()
    {
        VisibleBranchStops.Clear();
        string q = BranchSearchText.Trim();
        foreach (var item in _allBranchOptions)
        {
            if (!string.Equals(SelectedCityHub, "All Cities", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(item.CityHub, SelectedCityHub, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrEmpty(q) &&
                !item.BranchId.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.BranchName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.CityHub.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            VisibleBranchStops.Add(item);
        }
    }

    private void SelectSampleStops()
    {
        foreach (var b in _allBranchOptions)
        {
            b.IsIncluded = false;
            b.VisitOnReturnOnly = false;
        }

        int count = Math.Min(4, VisibleBranchStops.Count);
        for (int i = 0; i < count; i++)
        {
            VisibleBranchStops[i].IsIncluded = true;
            // Mark the last sample stop as Return-Only to demonstrate the two-phase behavior immediately
            if (count >= 3 && i == count - 1)
                VisibleBranchStops[i].VisitOnReturnOnly = true;
        }
        RaiseAlgorithmModeChanged();
        RenderPreviewGraph();
    }

    private void AddQuickHoLink()
    {
        if (QuickLinkBranch is null)
        {
            _dialogService.ShowToast("Select Branch", "Pick a branch to connect to Head Office.", NotificationKind.Warning);
            return;
        }
        if (!double.TryParse(QuickLinkDistanceText, out double km) || km < 0)
        {
            _dialogService.ShowToast("Invalid Distance", "Enter a valid non-negative distance in km.", NotificationKind.Error);
            return;
        }

        var profile = _workspace.Distances.GetHeadOfficeProfile();
        if (!profile.IsConfigured)
        {
            _workspace.Distances.SaveHeadOfficeProfile(new HeadOfficeProfile
            {
                HeadOfficeId = profile.HeadOfficeId,
                Name = string.IsNullOrWhiteSpace(profile.Name) ? "Head Office (H.O.)" : profile.Name,
                CityHub = string.IsNullOrWhiteSpace(profile.CityHub) ? QuickLinkBranch.CityHub : profile.CityHub,
                IsConfigured = true,
                Notes = "Configured from H.O. Route Planner"
            });
        }

        _workspace.Distances.UpsertHeadOfficeConnection(new HeadOfficeConnection
        {
            HeadOfficeId = profile.HeadOfficeId,
            BranchId = QuickLinkBranch.BranchId,
            DistanceKm = Math.Round(km, 3),
            DistanceSource = "User Entry (Planner)"
        });

        QuickLinkDistanceText = string.Empty;
        _workspace.NotifyDatabaseChanged();
        _dialogService.ShowToast("H.O. Link Saved", $"Connected {profile.HeadOfficeId} ↔ {QuickLinkBranch.BranchId} ({km:N3} km).", NotificationKind.Success);
    }

    private NetworkGraph BuildPlanningGraph(IReadOnlyCollection<string> selectedBranchIds)
    {
        var hoProfile = _workspace.Distances.GetHeadOfficeProfile();
        var hoConnBranches = _workspace.Distances.GetHeadOfficeConnections(hoProfile.HeadOfficeId)
            .Select(c => c.BranchId);

        var branchScope = new HashSet<string>(selectedBranchIds, StringComparer.OrdinalIgnoreCase);
        foreach (var hb in hoConnBranches)
        {
            // Keep H.O.-linked branches in the selected city (or all if All Cities) so H.O. entry/return can transit
            var b = _allBranchOptions.FirstOrDefault(x => string.Equals(x.BranchId, hb, StringComparison.OrdinalIgnoreCase));
            if (b is not null && (string.Equals(SelectedCityHub, "All Cities", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(b.CityHub, SelectedCityHub, StringComparison.OrdinalIgnoreCase) ||
                                  selectedBranchIds.Count == 0))
            {
                branchScope.Add(hb);
            }
        }

        if (IncludeCityTransitBranches)
        {
            foreach (var b in VisibleBranchStops)
                branchScope.Add(b.BranchId);
        }

        var criteria = new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeA_HeadOfficeToBranches,
            CityHubFilter = null,
            BranchIds = branchScope.ToList(),
            IncludeHeadOffice = true,
            IncludeBranchToBranchEdges = true,
            IncludeBranchToCustomerEdges = false,
            IncludeCustomerToCustomerEdges = false
        };

        return _workspace.GraphService.BuildSubgraph(criteria);
    }

    private void ExecuteRoundTrip(RouteAlgorithmMode requestedMode)
    {
        var selected = _allBranchOptions.Where(x => x.IsIncluded).ToList();
        if (selected.Count == 0)
        {
            _dialogService.ShowToast("No Branches Selected", "Check at least one branch from the list to compute a route.", NotificationKind.Warning);
            return;
        }

        var outboundIds = selected.Where(x => !x.VisitOnReturnOnly).Select(x => x.BranchId).ToList();
        var returnOnlyIds = selected.Where(x => x.VisitOnReturnOnly).Select(x => x.BranchId).ToList();

        // Whenever Return is active (Return-to-H.O. or any Return-Only stop), enforce Floyd-Warshall on both Outbound and Return
        var effectiveMode = (IsReturnActive || requestedMode == RouteAlgorithmMode.FloydWarshallOnly)
            ? RouteAlgorithmMode.FloydWarshallOnly
            : RouteAlgorithmMode.DijkstraOnly;

        var network = BuildPlanningGraph(selected.Select(x => x.BranchId).ToList());
        var hoId = _workspace.Distances.GetHeadOfficeProfile().HeadOfficeId;
        int fwLimit = _workspace.GetFloydWarshallMaxVertices();

        var plan = _workspace.RoundTrip.PlanRoundTrip(
            network.Graph,
            hoId,
            outboundIds,
            returnOnlyIds,
            StrictBypassOnOutbound,
            fwLimit,
            returnToHeadOffice: !StopAtLastBranch,
            algorithmMode: effectiveMode);

        RouteLegs.Clear();
        foreach (var leg in plan.Legs)
            RouteLegs.Add(leg);

        FullSequenceText = plan.FullVisitSequenceDisplay;
        OutboundSummaryText = $"{outboundIds.Count} stop(s) • {plan.OutboundDistanceKm:N3} km";
        ReturnSummaryText = StopAtLastBranch && returnOnlyIds.Count == 0
            ? "One-way (Stops at last branch)"
            : (StopAtLastBranch
                ? $"{returnOnlyIds.Count} return stop(s) • {plan.ReturnDistanceKm:N3} km (No H.O. return)"
                : $"{returnOnlyIds.Count} return-only stop(s) • {plan.ReturnDistanceKm:N3} km");
        TotalDistanceText = plan.IsFeasible
            ? $"{plan.EffectiveTotalDistanceKm:N3} km"
            : "Route Blocked";

        AlgorithmParityText = !plan.IsFeasible
            ? "Infeasible / Blocked"
            : (effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
                ? (IsReturnActive ? "Floyd-Warshall (Outbound + Return)" : "Floyd-Warshall (Outbound Only)")
                : "Dijkstra (Outbound Only)");

        AlgorithmTimingText = effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
            ? $"Floyd-Warshall: {plan.TotalFloydWarshallTimeMs ?? 0:N3} ms (O(V³) Outbound + Return)"
            : $"Dijkstra: {plan.TotalDijkstraTimeMs:N3} ms (O((V+E) log V) Outbound)";

        RenderPlanGraph(network, plan, outboundIds, returnOnlyIds);
        VehicleCost.UpdateForDistance(plan.IsFeasible ? plan.EffectiveTotalDistanceKm : 0, autoPickBestFit: true);

        if (plan.IsFeasible)
        {
            _workspace.Distribution.SaveRouteExecution(new RouteExecutionRecord
            {
                RunId = $"HORT-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                GraphMode = StopAtLastBranch ? "ModeA_OneWay" : "ModeA_RoundTrip",
                AlgorithmName = effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
                    ? (IsReturnActive ? "H.O. Round-Trip (Floyd-Warshall)" : "H.O. Outbound (Floyd-Warshall)")
                    : "H.O. Outbound (Dijkstra)",
                SourceNodeId = hoId,
                DestinationNodeId = StopAtLastBranch ? (plan.FullVisitSequence.LastOrDefault() ?? hoId) : hoId,
                PathSequence = plan.FullVisitSequenceDisplay,
                TotalDistanceKm = plan.EffectiveTotalDistanceKm,
                VertexCount = network.Graph.VertexCount,
                EdgeCount = network.Graph.DirectedEdgeCount,
                ExecutionTimeMs = effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
                    ? (plan.TotalFloydWarshallTimeMs ?? 0)
                    : plan.TotalDijkstraTimeMs
            });

            _dialogService.ShowToast("Route Computed", plan.SummaryMessage, NotificationKind.Success);
        }
        else
        {
            _dialogService.ShowToast("Route Incomplete", plan.SummaryMessage, NotificationKind.Warning);
        }
    }

    private void RenderPreviewGraph()
    {
        var selectedIds = _allBranchOptions.Where(x => x.IsIncluded).Select(x => x.BranchId).ToList();
        var network = BuildPlanningGraph(selectedIds);
        RenderPlanGraph(network, null,
            _allBranchOptions.Where(x => x.IsIncluded && !x.VisitOnReturnOnly).Select(x => x.BranchId).ToList(),
            _allBranchOptions.Where(x => x.IsIncluded && x.VisitOnReturnOnly).Select(x => x.BranchId).ToList());
    }

    private void RenderPlanGraph(
        NetworkGraph network,
        RoundTripPlanResult? plan,
        IReadOnlyCollection<string> outboundIds,
        IReadOnlyCollection<string> returnOnlyIds)
    {
        VisualNodes.Clear();
        VisualEdges.Clear();

        var nodes = network.Graph.Nodes.Take(100).ToList();
        var posMap = ComputePositions(nodes);

        var outboundStopSet = new HashSet<string>(outboundIds, StringComparer.OrdinalIgnoreCase);
        var returnStopSet = new HashSet<string>(returnOnlyIds, StringComparer.OrdinalIgnoreCase);

        var outboundEdgeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var returnEdgeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pathNodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stopBadgeByNode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (plan is not null && plan.Legs.Count > 0)
        {
            foreach (var leg in plan.Legs.Where(l => l.IsReachable))
            {
                bool isReturnLeg = leg.Phase.StartsWith("Return", StringComparison.OrdinalIgnoreCase);
                for (int i = 0; i < leg.PathNodes.Count; i++)
                {
                    pathNodes.Add(leg.PathNodes[i]);
                    if (i + 1 < leg.PathNodes.Count)
                    {
                        string k1 = $"{leg.PathNodes[i]}->{leg.PathNodes[i + 1]}";
                        string k2 = $"{leg.PathNodes[i + 1]}->{leg.PathNodes[i]}";
                        if (isReturnLeg)
                        {
                            returnEdgeKeys.Add(k1);
                            returnEdgeKeys.Add(k2);
                        }
                        else
                        {
                            outboundEdgeKeys.Add(k1);
                            outboundEdgeKeys.Add(k2);
                        }
                    }
                }

                if (!string.Equals(leg.ToNodeId, plan.HeadOfficeId, StringComparison.OrdinalIgnoreCase))
                {
                    string tag = isReturnLeg ? $"↩#{leg.StepNumber}" : $"→#{leg.StepNumber}";
                    stopBadgeByNode[leg.ToNodeId] = tag;
                }
            }
        }

        HasActivePath = outboundEdgeKeys.Count > 0 || returnEdgeKeys.Count > 0;
        var reachable = network.Graph.ContainsNode("HO-001") ? network.GetReachableNodes("HO-001") : null;

        foreach (var n in nodes)
        {
            var (x, y) = posMap[n.NodeId];
            string cleanName = n.Name.Replace("New synthetic branch; not verified Premier location", "Synth");
            if (stopBadgeByNode.TryGetValue(n.NodeId, out var badge))
                cleanName = $"{badge} {cleanName}";

            VisualNodes.Add(new GraphNodeVisual
            {
                NodeId = n.NodeId,
                ShortLabel = cleanName,
                FullName = n.Name,
                NodeType = n.NodeType,
                CityHub = n.CityHub,
                IsSyntheticBranch = n.NodeType == GraphNodeType.Branch && n.IsSynthetic,
                RecordStatus = n.RecordStatus,
                Latitude = n.Latitude,
                Longitude = n.Longitude,
                X = x,
                Y = y,
                IsSource = n.NodeType == GraphNodeType.HeadOffice,
                IsDestination = outboundStopSet.Contains(n.NodeId),
                IsReturnOnlyStop = returnStopSet.Contains(n.NodeId),
                IsOnShortestPath = pathNodes.Contains(n.NodeId),
                IsUnreachable = reachable is not null && !reachable.Contains(n.NodeId)
            });
        }

        var seenUndirected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var edge in network.Graph.GetAllDirectedEdges())
        {
            if (!posMap.ContainsKey(edge.SourceNodeId) || !posMap.ContainsKey(edge.DestinationNodeId))
                continue;

            string pairKey = string.Compare(edge.SourceNodeId, edge.DestinationNodeId, StringComparison.OrdinalIgnoreCase) <= 0
                ? $"{edge.SourceNodeId}|{edge.DestinationNodeId}|{edge.EdgeType}"
                : $"{edge.DestinationNodeId}|{edge.SourceNodeId}|{edge.EdgeType}";
            if (!seenUndirected.Add(pairKey)) continue;

            var (x1, y1) = posMap[edge.SourceNodeId];
            var (x2, y2) = posMap[edge.DestinationNodeId];
            string dirKey = $"{edge.SourceNodeId}->{edge.DestinationNodeId}";

            bool onOut = outboundEdgeKeys.Contains(dirKey);
            bool onRet = returnEdgeKeys.Contains(dirKey);

            if (VisualEdges.Count >= 140 && !onOut && !onRet)
                continue;

            if (onOut && onRet)
            {
                // Offset parallel lines slightly so both Outbound (Green) and Return (Orange) are visible together
                var (ox, oy) = ComputePerpendicularOffset(x1, y1, x2, y2, 4.5);
                VisualEdges.Add(new GraphEdgeVisual
                {
                    SourceNodeId = edge.SourceNodeId,
                    DestinationNodeId = edge.DestinationNodeId,
                    EdgeType = edge.EdgeType,
                    DistanceKm = edge.DistanceKm,
                    X1 = x1 + ox,
                    Y1 = y1 + oy,
                    X2 = x2 + ox,
                    Y2 = y2 + oy,
                    IsOnShortestPath = true,
                    IsOnReturnPath = false
                });
                VisualEdges.Add(new GraphEdgeVisual
                {
                    SourceNodeId = edge.SourceNodeId,
                    DestinationNodeId = edge.DestinationNodeId,
                    EdgeType = edge.EdgeType,
                    DistanceKm = edge.DistanceKm,
                    X1 = x1 - ox,
                    Y1 = y1 - oy,
                    X2 = x2 - ox,
                    Y2 = y2 - oy,
                    IsOnShortestPath = false,
                    IsOnReturnPath = true
                });
            }
            else
            {
                VisualEdges.Add(new GraphEdgeVisual
                {
                    SourceNodeId = edge.SourceNodeId,
                    DestinationNodeId = edge.DestinationNodeId,
                    EdgeType = edge.EdgeType,
                    DistanceKm = edge.DistanceKm,
                    X1 = x1,
                    Y1 = y1,
                    X2 = x2,
                    Y2 = y2,
                    IsOnShortestPath = onOut,
                    IsOnReturnPath = onRet
                });
            }
        }

        GraphCaptionText = plan is null
            ? $"Preview Subgraph: {VisualNodes.Count} nodes, {VisualEdges.Count} edges ({SelectedCityHub})"
            : $"Route Graph: {VisualNodes.Count} nodes • Green = Outbound ({plan.OutboundDistanceKm:N1} km) • Orange Dashed = Return ({plan.ReturnDistanceKm:N1} km)";
    }

    private static (double ox, double oy) ComputePerpendicularOffset(double x1, double y1, double x2, double y2, double pixels)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-6) return (0, pixels);
        return (-dy / len * pixels, dx / len * pixels);
    }

    private static Dictionary<string, (double X, double Y)> ComputePositions(List<GraphNode> nodes)
    {
        var map = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);
        if (nodes.Count == 0) return map;

        var geoNodes = nodes.Where(n => n.Latitude.HasValue && n.Longitude.HasValue).ToList();
        if (geoNodes.Count >= 2)
        {
            double minLat = geoNodes.Min(n => n.Latitude!.Value);
            double maxLat = geoNodes.Max(n => n.Latitude!.Value);
            double minLon = geoNodes.Min(n => n.Longitude!.Value);
            double maxLon = geoNodes.Max(n => n.Longitude!.Value);
            double latSpan = Math.Max(0.02, maxLat - minLat);
            double lonSpan = Math.Max(0.02, maxLon - minLon);

            foreach (var n in geoNodes)
            {
                double nx = 90 + ((n.Longitude!.Value - minLon) / lonSpan) * 820.0;
                double ny = 540 - ((n.Latitude!.Value - minLat) / latSpan) * 440.0;
                map[n.NodeId] = (nx, ny);
            }
        }

        var unplaced = nodes.Where(n => !map.ContainsKey(n.NodeId)).ToList();
        double avgX = map.Count > 0 ? map.Values.Average(p => p.Item1) : 500;
        double avgY = map.Count > 0 ? map.Values.Average(p => p.Item2) : 300;
        for (int i = 0; i < unplaced.Count; i++)
        {
            var n = unplaced[i];
            if (n.NodeType == GraphNodeType.HeadOffice)
            {
                map[n.NodeId] = (Math.Clamp(avgX + 140, 120, 880), Math.Clamp(avgY, 100, 520));
            }
            else
            {
                double angle = (2 * Math.PI * i) / Math.Max(1, unplaced.Count);
                map[n.NodeId] = (500 + 240 * Math.Cos(angle), 300 + 200 * Math.Sin(angle));
            }
        }

        // Light repulsion pass so closely clustered city branches (e.g. Karachi) never overlap visually
        var ids = map.Keys.ToList();
        const double minDist = 115.0;
        for (int iter = 0; iter < 28; iter++)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                for (int j = i + 1; j < ids.Count; j++)
                {
                    var p1 = map[ids[i]];
                    var p2 = map[ids[j]];
                    double dx = p2.Item1 - p1.Item1;
                    double dy = p2.Item2 - p1.Item2;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < minDist)
                    {
                        double nx = dist < 1e-3 ? 1.0 : dx / dist;
                        double ny = dist < 1e-3 ? 0.4 : dy / dist;
                        double push = (minDist - dist) * 0.45;
                        map[ids[i]] = (Math.Clamp(p1.Item1 - nx * push, 70, 930), Math.Clamp(p1.Item2 - ny * push, 65, 565));
                        map[ids[j]] = (Math.Clamp(p2.Item1 + nx * push, 70, 930), Math.Clamp(p2.Item2 + ny * push, 65, 565));
                    }
                }
            }
        }

        return map;
    }
}
