using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class TourBranchOption : ObservableObject
{
    private bool _isIncluded;
    private bool _visitOnReturnOnly;

    public string BranchId { get; init; } = string.Empty;
    public string BranchName { get; init; } = string.Empty;
    public string CityHub { get; init; } = string.Empty;
    public int AssignedCustomerCount { get; init; }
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
    public string SubtitleLabel => string.IsNullOrEmpty(HoLinkLabel)
        ? $"{AssignedCustomerCount} customers"
        : $"{AssignedCustomerCount} customers • {HoLinkLabel}";
}

public sealed class FullSupplyTourViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;
    private readonly List<TourBranchOption> _allBranches = new();

    private HierarchicalTourResult? _latestTour;
    private NetworkGraph? _latestMacroNetwork;
    private List<string> _latestReturnOnlyIds = [];

    private string _selectedCityHub = "Karachi";
    private string _branchSearchText = string.Empty;
    private string _selectedCustomerCapOption = "All Customers";
    private bool _strictBypassOnOutbound = true;
    private bool _stopAtLastBranch;
    private bool _includeCityTransitBranches = true;
    private bool _showEdgeLabels = true;
    private bool _hasActivePath;
    private bool _isGraphFullScreen;
    private bool _showBranchSummaryTable;

    private string _selectedTableFilter = "All Legs";
    private string _selectedGraphFocus = "Entire Tour (All Clusters)";

    private Branch? _quickLinkBranch;
    private string _quickLinkDistanceText = string.Empty;

    private string _hoStatusBanner = string.Empty;
    private string _macroSequenceText = "Select branches & click 'Run Full Tour' to execute Option B (H.O. → B1 → B1 Customers → Direct Handoff → B2 → ... → H.O.).";
    private string _tourStatsText = "Branches: —  |  Customers: —  |  Outbound: —  |  Return: —  |  Total: —";
    private string _algorithmParityText = "Not Run Yet";
    private string _algorithmTimingText = "Dijkstra: — | Floyd-Warshall: —";
    private string _graphCaptionText = "Full Supply Tour Graph Preview";
    private GraphNodeVisual? _selectedGraphNode;

    public override AppScreen ScreenId => AppScreen.FullSupplyTour;
    public override string PageTitle => "Full Supply Tour (Option B)";
    public override string Breadcrumb => "Home / Graph & Algorithms / Full Supply Tour";
    public override string Subtitle => "H.O. → Branch → Assigned Customers → Direct Handoff • Outbound: Dijkstra/FW • Return: Floyd-Warshall";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<string> CustomerCapOptions { get; } = new() { "All Customers", "5 / branch", "10 / branch", "15 / branch" };
    public ObservableCollection<string> TableFilterOptions { get; } = new() { "All Legs", "Macro & Handoffs Only" };
    public ObservableCollection<string> GraphFocusOptions { get; } = new() { "Entire Tour (All Clusters)" };

    public ObservableCollection<TourBranchOption> VisibleBranchStops { get; } = new();
    public ObservableCollection<Branch> QuickLinkBranchOptions { get; } = new();
    public ObservableCollection<HierarchicalTourLeg> FilteredLegs { get; } = new();
    public ObservableCollection<BranchClusterTourSummary> BranchSummaries { get; } = new();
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
                RenderPreviewMacroGraph();
            }
        }
    }

    public string BranchSearchText
    {
        get => _branchSearchText;
        set { if (SetProperty(ref _branchSearchText, value)) RefreshFilteredStops(); }
    }

    public string SelectedCustomerCapOption { get => _selectedCustomerCapOption; set => SetProperty(ref _selectedCustomerCapOption, value); }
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

    public bool IsReturnActive => !StopAtLastBranch || _allBranches.Any(b => b.IsIncluded && b.VisitOnReturnOnly);
    public bool IsOutboundOnlyMode => !IsReturnActive;

    private void RaiseAlgorithmModeChanged()
    {
        OnPropertyChanged(nameof(IsReturnActive));
        OnPropertyChanged(nameof(IsOutboundOnlyMode));
    }
    public bool IncludeCityTransitBranches
    {
        get => _includeCityTransitBranches;
        set { if (SetProperty(ref _includeCityTransitBranches, value)) RenderPreviewMacroGraph(); }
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

    public bool ShowBranchSummaryTable
    {
        get => _showBranchSummaryTable;
        set
        {
            if (SetProperty(ref _showBranchSummaryTable, value))
                OnPropertyChanged(nameof(TableToggleButtonText));
        }
    }
    public string TableToggleButtonText => ShowBranchSummaryTable ? "Show Detailed Legs" : "Show Branch Summaries";

    public string SelectedTableFilter
    {
        get => _selectedTableFilter;
        set { if (SetProperty(ref _selectedTableFilter, value)) ApplyLegFilter(); }
    }

    public string SelectedGraphFocus
    {
        get => _selectedGraphFocus;
        set { if (SetProperty(ref _selectedGraphFocus, value)) RenderTourGraph(); }
    }

    public Branch? QuickLinkBranch { get => _quickLinkBranch; set => SetProperty(ref _quickLinkBranch, value); }
    public string QuickLinkDistanceText { get => _quickLinkDistanceText; set => SetProperty(ref _quickLinkDistanceText, value); }

    public string HoStatusBanner { get => _hoStatusBanner; set => SetProperty(ref _hoStatusBanner, value); }
    public string MacroSequenceText { get => _macroSequenceText; set => SetProperty(ref _macroSequenceText, value); }
    public string TourStatsText { get => _tourStatsText; set => SetProperty(ref _tourStatsText, value); }
    public string AlgorithmParityText { get => _algorithmParityText; set => SetProperty(ref _algorithmParityText, value); }
    public string AlgorithmTimingText { get => _algorithmTimingText; set => SetProperty(ref _algorithmTimingText, value); }
    public string GraphCaptionText { get => _graphCaptionText; set => SetProperty(ref _graphCaptionText, value); }
    public GraphNodeVisual? SelectedGraphNode { get => _selectedGraphNode; set => SetProperty(ref _selectedGraphNode, value); }
    public RouteVehicleCostState VehicleCost { get; }

    public ICommand RunTourCommand { get; }
    public ICommand RunDijkstraTourCommand { get; }
    public ICommand RunFloydWarshallTourCommand { get; }
    public ICommand AddQuickHoLinkCommand { get; }
    public ICommand OpenHoConfigCommand { get; }
    public ICommand OpenVehicleMgmtCommand { get; }
    public ICommand SelectSampleStopsCommand { get; }
    public ICommand ClearAllStopsCommand { get; }
    public ICommand ToggleGraphFullScreenCommand { get; }
    public ICommand ToggleSummaryTableCommand { get; }
    public ICommand NodeClickCommand { get; }

    public FullSupplyTourViewModel(
        AppWorkspaceService workspace,
        INavigationService navigationService,
        IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;
        VehicleCost = new RouteVehicleCostState(workspace);

        RunDijkstraTourCommand = new RelayCommand(() => ExecuteTour(RouteAlgorithmMode.DijkstraOnly));
        RunFloydWarshallTourCommand = new RelayCommand(() => ExecuteTour(RouteAlgorithmMode.FloydWarshallOnly));
        RunTourCommand = new RelayCommand(() => ExecuteTour(IsReturnActive ? RouteAlgorithmMode.FloydWarshallOnly : RouteAlgorithmMode.DijkstraOnly));
        AddQuickHoLinkCommand = new RelayCommand(AddQuickHoLink);
        OpenHoConfigCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.HeadOfficeConfiguration));
        OpenVehicleMgmtCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.VehicleManagement));
        SelectSampleStopsCommand = new RelayCommand(SelectSampleStops);
        ToggleGraphFullScreenCommand = new RelayCommand(() => IsGraphFullScreen = !IsGraphFullScreen);
        ToggleSummaryTableCommand = new RelayCommand(() => ShowBranchSummaryTable = !ShowBranchSummaryTable);
        ClearAllStopsCommand = new RelayCommand(() =>
        {
            foreach (var b in _allBranches)
            {
                b.IsIncluded = false;
                b.VisitOnReturnOnly = false;
            }
            _latestTour = null;
            FilteredLegs.Clear();
            BranchSummaries.Clear();
            HasActivePath = false;
            RenderPreviewMacroGraph();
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
        var prevSelected = _allBranches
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
            ? $"Head Office ({hoProfile.HeadOfficeId}) has 0 configured branch links. Add at least one H.O. → Branch distance below to start."
            : $"Head Office: {hoProfile.HeadOfficeId} ({hoProfile.Name}) • {hoConns.Count} configured link(s) • Option B Direct Customer→Branch Handoff";

        var allBranches = _workspace.Branches.GetAll();
        string? prevQuickId = QuickLinkBranch?.BranchId;
        QuickLinkBranchOptions.Clear();
        foreach (var b in allBranches) QuickLinkBranchOptions.Add(b);
        QuickLinkBranch = (prevQuickId is not null
            ? QuickLinkBranchOptions.FirstOrDefault(b => string.Equals(b.BranchId, prevQuickId, StringComparison.OrdinalIgnoreCase))
            : null)
            ?? QuickLinkBranchOptions.FirstOrDefault(b => b.CityHub == _selectedCityHub)
            ?? QuickLinkBranchOptions.FirstOrDefault();

        var customerCountsByBranch = _workspace.Customers.Query(limit: 2000)
            .GroupBy(c => c.AssignedBranch, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        _allBranches.Clear();
        foreach (var b in allBranches)
        {
            bool wasSelected = prevSelected.TryGetValue(b.BranchId, out bool wasReturn);
            var opt = new TourBranchOption
            {
                BranchId = b.BranchId,
                BranchName = b.BranchName,
                CityHub = b.CityHub,
                AssignedCustomerCount = customerCountsByBranch.GetValueOrDefault(b.BranchId, 0),
                HoLinkLabel = hoConns.TryGetValue(b.BranchId, out var conn) ? $"H.O.: {conn.DistanceKm:N1} km" : string.Empty,
                IsIncluded = wasSelected,
                VisitOnReturnOnly = wasReturn
            };
            opt.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(TourBranchOption.IsIncluded) or nameof(TourBranchOption.VisitOnReturnOnly))
                    RaiseAlgorithmModeChanged();
            };
            _allBranches.Add(opt);
        }
        RaiseAlgorithmModeChanged();

        RefreshFilteredStops();
        VehicleCost.RefreshFleet();
        if (prevSelected.Count == 0 && _latestTour is null)
            SelectSampleStops();
        else if (_latestTour is null)
            RenderPreviewMacroGraph();
    }

    private void RefreshFilteredStops()
    {
        VisibleBranchStops.Clear();
        string q = BranchSearchText.Trim();
        foreach (var item in _allBranches)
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
        foreach (var b in _allBranches)
        {
            b.IsIncluded = false;
            b.VisitOnReturnOnly = false;
        }

        int count = Math.Min(3, VisibleBranchStops.Count);
        for (int i = 0; i < count; i++)
        {
            VisibleBranchStops[i].IsIncluded = true;
            if (count == 3 && i == 2)
                VisibleBranchStops[i].VisitOnReturnOnly = true;
        }
        RaiseAlgorithmModeChanged();
        RenderPreviewMacroGraph();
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
                Notes = "Configured from Full Supply Tour"
            });
        }

        _workspace.Distances.UpsertHeadOfficeConnection(new HeadOfficeConnection
        {
            HeadOfficeId = profile.HeadOfficeId,
            BranchId = QuickLinkBranch.BranchId,
            DistanceKm = Math.Round(km, 3),
            DistanceSource = "User Entry (Tour)"
        });

        QuickLinkDistanceText = string.Empty;
        _workspace.NotifyDatabaseChanged();
        _dialogService.ShowToast("H.O. Link Saved", $"Connected {profile.HeadOfficeId} ↔ {QuickLinkBranch.BranchId} ({km:N3} km).", NotificationKind.Success);
    }

    private NetworkGraph BuildMacroBranchGraph(IReadOnlyCollection<string> selectedBranchIds)
    {
        var hoId = _workspace.Distances.GetHeadOfficeProfile().HeadOfficeId;
        var hoBranches = _workspace.Distances.GetHeadOfficeConnections(hoId).Select(c => c.BranchId);

        var scope = new HashSet<string>(selectedBranchIds, StringComparer.OrdinalIgnoreCase);
        foreach (var hb in hoBranches)
        {
            var b = _allBranches.FirstOrDefault(x => string.Equals(x.BranchId, hb, StringComparison.OrdinalIgnoreCase));
            if (b is not null && (string.Equals(SelectedCityHub, "All Cities", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(b.CityHub, SelectedCityHub, StringComparison.OrdinalIgnoreCase) ||
                                  selectedBranchIds.Count == 0))
            {
                scope.Add(hb);
            }
        }

        if (IncludeCityTransitBranches)
        {
            foreach (var b in VisibleBranchStops)
                scope.Add(b.BranchId);
        }

        return _workspace.GraphService.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeA_HeadOfficeToBranches,
            CityHubFilter = null,
            BranchIds = scope.ToList(),
            IncludeHeadOffice = true,
            IncludeBranchToBranchEdges = true,
            IncludeBranchToCustomerEdges = false,
            IncludeCustomerToCustomerEdges = false
        });
    }

    private int? ParseCustomerCap() => SelectedCustomerCapOption switch
    {
        "5 / branch" => 5,
        "10 / branch" => 10,
        "15 / branch" => 15,
        _ => null
    };

    private void ExecuteTour(RouteAlgorithmMode requestedMode)
    {
        var selected = _allBranches.Where(x => x.IsIncluded).ToList();
        if (selected.Count == 0)
        {
            _dialogService.ShowToast("No Branches Selected", "Tick at least one branch from the left list.", NotificationKind.Warning);
            return;
        }

        var outboundIds = selected.Where(x => !x.VisitOnReturnOnly).Select(x => x.BranchId).ToList();
        var returnOnlyIds = selected.Where(x => x.VisitOnReturnOnly).Select(x => x.BranchId).ToList();

        // Whenever Return is active (Return-to-H.O. or any Return-Only stop), enforce Floyd-Warshall on both Outbound and Return
        var effectiveMode = (IsReturnActive || requestedMode == RouteAlgorithmMode.FloydWarshallOnly)
            ? RouteAlgorithmMode.FloydWarshallOnly
            : RouteAlgorithmMode.DijkstraOnly;

        var macroNetwork = BuildMacroBranchGraph(selected.Select(x => x.BranchId).ToList());
        string hoId = _workspace.Distances.GetHeadOfficeProfile().HeadOfficeId;
        int fwLimit = _workspace.GetFloydWarshallMaxVertices();

        var tour = _workspace.HierarchicalTour.PlanOptionBTour(
            macroNetwork.Graph,
            hoId,
            outboundIds,
            returnOnlyIds,
            StrictBypassOnOutbound,
            ParseCustomerCap(),
            marketFilter: null,
            floydWarshallMaxVertices: fwLimit,
            returnToHeadOffice: !StopAtLastBranch,
            algorithmMode: effectiveMode);

        _latestTour = tour;
        _latestMacroNetwork = macroNetwork;
        _latestReturnOnlyIds = returnOnlyIds;

        BranchSummaries.Clear();
        foreach (var s in tour.BranchSummaries) BranchSummaries.Add(s);

        TableFilterOptions.Clear();
        TableFilterOptions.Add("All Legs");
        TableFilterOptions.Add("Macro & Handoffs Only");
        foreach (var s in tour.BranchSummaries) TableFilterOptions.Add($"Cluster: {s.BranchId}");
        _selectedTableFilter = "All Legs";
        OnPropertyChanged(nameof(SelectedTableFilter));
        ApplyLegFilter();

        GraphFocusOptions.Clear();
        GraphFocusOptions.Add("Entire Tour (All Clusters)");
        foreach (var s in tour.BranchSummaries) GraphFocusOptions.Add($"Focus: {s.BranchId} ({s.CustomerCount} cust)");
        _selectedGraphFocus = "Entire Tour (All Clusters)";
        OnPropertyChanged(nameof(SelectedGraphFocus));

        MacroSequenceText = $"Branch Order: {tour.MacroSequenceDisplay}";
        TourStatsText = !tour.IsFeasible
            ? tour.SummaryMessage
            : (StopAtLastBranch && returnOnlyIds.Count == 0
                ? $"Branches: {tour.TotalBranchesVisited}  |  Customers: {tour.TotalCustomersVisited}  |  One-Way (Ends at Last Branch)  |  Total: {tour.EffectiveTotalDistanceKm:N3} km"
                : $"Branches: {tour.TotalBranchesVisited}  |  Customers: {tour.TotalCustomersVisited}  |  Outbound: {tour.OutboundDistanceKm:N2} km  |  Return: {tour.ReturnDistanceKm:N2} km  |  Total: {tour.EffectiveTotalDistanceKm:N3} km");

        AlgorithmParityText = !tour.IsFeasible
            ? "Blocked / Infeasible"
            : (effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
                ? (IsReturnActive ? "Floyd-Warshall (Outbound + Return)" : "Floyd-Warshall (Outbound Only)")
                : "Dijkstra (Outbound Only)");

        AlgorithmTimingText = effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
            ? $"Floyd-Warshall: {tour.TotalFloydWarshallTimeMs:N3} ms (O(V³) Outbound + Return)"
            : $"Dijkstra: {tour.TotalDijkstraTimeMs:N3} ms (O((V+E) log V) Outbound)";

        RenderTourGraph();
        VehicleCost.UpdateForDistance(tour.IsFeasible ? tour.EffectiveTotalDistanceKm : 0, autoPickBestFit: true);

        if (tour.IsFeasible)
        {
            _workspace.Distribution.SaveRouteExecution(new RouteExecutionRecord
            {
                RunId = $"TOURB-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                GraphMode = StopAtLastBranch ? "OptionB_OneWayTour" : "OptionB_HierarchicalTour",
                AlgorithmName = effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
                    ? (IsReturnActive ? "Option B Tour (Floyd-Warshall)" : "Option B Outbound (Floyd-Warshall)")
                    : "Option B Outbound (Dijkstra)",
                SourceNodeId = hoId,
                DestinationNodeId = StopAtLastBranch ? (tour.Legs.LastOrDefault()?.ToNodeId ?? hoId) : hoId,
                PathSequence = $"{tour.MacroSequenceDisplay} ({tour.TotalCustomersVisited} customers)",
                TotalDistanceKm = tour.EffectiveTotalDistanceKm,
                VertexCount = macroNetwork.Graph.VertexCount + tour.TotalCustomersVisited,
                EdgeCount = tour.Legs.Count,
                ExecutionTimeMs = effectiveMode == RouteAlgorithmMode.FloydWarshallOnly
                    ? tour.TotalFloydWarshallTimeMs
                    : tour.TotalDijkstraTimeMs
            });

            _dialogService.ShowToast("Option B Tour Complete", tour.SummaryMessage, NotificationKind.Success);
        }
        else
        {
            _dialogService.ShowToast("Tour Blocked", tour.SummaryMessage, NotificationKind.Warning);
        }
    }

    private void ApplyLegFilter()
    {
        FilteredLegs.Clear();
        if (_latestTour is null) return;

        foreach (var leg in _latestTour.Legs)
        {
            if (SelectedTableFilter == "Macro & Handoffs Only" &&
                string.Equals(leg.Scope, "Customer Visit", StringComparison.OrdinalIgnoreCase))
                continue;

            if (SelectedTableFilter.StartsWith("Cluster: ", StringComparison.OrdinalIgnoreCase))
            {
                string targetBranch = SelectedTableFilter["Cluster: ".Length..];
                if (!string.Equals(leg.BranchClusterId, targetBranch, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            FilteredLegs.Add(leg);
        }
    }

    private void RenderPreviewMacroGraph()
    {
        var selectedIds = _allBranches.Where(x => x.IsIncluded).Select(x => x.BranchId).ToList();
        var network = BuildMacroBranchGraph(selectedIds);

        VisualNodes.Clear();
        VisualEdges.Clear();
        HasActivePath = false;

        var nodes = network.Graph.Nodes.Take(100).ToList();
        var posMap = ComputeMacroPositions(nodes);

        var outSet = new HashSet<string>(_allBranches.Where(x => x.IsIncluded && !x.VisitOnReturnOnly).Select(x => x.BranchId), StringComparer.OrdinalIgnoreCase);
        var retSet = new HashSet<string>(_allBranches.Where(x => x.IsIncluded && x.VisitOnReturnOnly).Select(x => x.BranchId), StringComparer.OrdinalIgnoreCase);

        foreach (var n in nodes)
        {
            var (x, y) = posMap[n.NodeId];
            VisualNodes.Add(new GraphNodeVisual
            {
                NodeId = n.NodeId,
                ShortLabel = n.Name.Replace("New synthetic branch; not verified Premier location", "Synth"),
                FullName = n.Name,
                NodeType = n.NodeType,
                CityHub = n.CityHub,
                IsSyntheticBranch = n.NodeType == GraphNodeType.Branch && n.IsSynthetic,
                RecordStatus = n.RecordStatus,
                X = x,
                Y = y,
                IsSource = n.NodeType == GraphNodeType.HeadOffice,
                IsDestination = outSet.Contains(n.NodeId),
                IsReturnOnlyStop = retSet.Contains(n.NodeId)
            });
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in network.Graph.GetAllDirectedEdges())
        {
            if (!posMap.ContainsKey(e.SourceNodeId) || !posMap.ContainsKey(e.DestinationNodeId)) continue;
            string key = string.Compare(e.SourceNodeId, e.DestinationNodeId, StringComparison.OrdinalIgnoreCase) <= 0
                ? $"{e.SourceNodeId}|{e.DestinationNodeId}" : $"{e.DestinationNodeId}|{e.SourceNodeId}";
            if (!seen.Add(key)) continue;

            var (x1, y1) = posMap[e.SourceNodeId];
            var (x2, y2) = posMap[e.DestinationNodeId];
            VisualEdges.Add(new GraphEdgeVisual
            {
                SourceNodeId = e.SourceNodeId,
                DestinationNodeId = e.DestinationNodeId,
                EdgeType = e.EdgeType,
                DistanceKm = e.DistanceKm,
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2
            });
        }

        GraphCaptionText = $"Preview Macro Network: {VisualNodes.Count} nodes ({SelectedCityHub}) — Click Run to expand customer clusters";
    }

    private void RenderTourGraph()
    {
        if (_latestTour is null || _latestMacroNetwork is null)
        {
            RenderPreviewMacroGraph();
            return;
        }

        VisualNodes.Clear();
        VisualEdges.Clear();

        string? focusBranchId = null;
        if (SelectedGraphFocus.StartsWith("Focus: ", StringComparison.OrdinalIgnoreCase))
        {
            focusBranchId = SelectedGraphFocus["Focus: ".Length..].Split(' ')[0];
        }

        if (focusBranchId is not null)
            RenderSingleBranchClusterGraph(focusBranchId);
        else
            RenderFullOverviewGraph();
    }

    private void RenderFullOverviewGraph()
    {
        var macroNodes = _latestMacroNetwork!.Graph.Nodes.ToList();
        var branchPos = ComputeMacroPositions(macroNodes, minDist: 165.0);
        var allPositions = new Dictionary<string, (double X, double Y)>(branchPos, StringComparer.OrdinalIgnoreCase);

        var outBranches = new HashSet<string>(_latestTour!.BranchSummaries.Where(b => b.Phase == "Outbound").Select(b => b.BranchId), StringComparer.OrdinalIgnoreCase);
        var retBranches = new HashSet<string>(_latestReturnOnlyIds, StringComparer.OrdinalIgnoreCase);

        // Place each visited branch's customers in a tight neat orbital halo around their Assigned_branch
        var custOrderLookup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var branchCustomersList = new List<(string BranchId, Customer Cust)>();

        foreach (var (branchId, custs) in _latestTour.CustomersByBranch)
        {
            if (!branchPos.TryGetValue(branchId, out var center)) continue;
            int n = custs.Count;
            double radius = n <= 8 ? 48.0 : (n <= 20 ? 64.0 : 76.0);
            for (int i = 0; i < n; i++)
            {
                double angle = (2.0 * Math.PI * i) / Math.Max(1, n);
                double cx = Math.Clamp(center.X + radius * Math.Cos(angle), 35, 965);
                double cy = Math.Clamp(center.Y + radius * Math.Sin(angle), 35, 605);
                allPositions[custs[i].CustomerId] = (cx, cy);
                custOrderLookup[custs[i].CustomerId] = i + 1;
                branchCustomersList.Add((branchId, custs[i]));
            }
        }

        var pathNodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var leg in _latestTour.Legs.Where(l => l.IsReachable))
        {
            foreach (var p in leg.PathNodes) pathNodes.Add(p);
        }

        HasActivePath = pathNodes.Count > 0;

        foreach (var n in macroNodes)
        {
            var (x, y) = allPositions[n.NodeId];
            var summary = _latestTour.BranchSummaries.FirstOrDefault(s => string.Equals(s.BranchId, n.NodeId, StringComparison.OrdinalIgnoreCase));
            string label = summary is not null
                ? $"#{summary.VisitOrder} {summary.CustomerCount}c"
                : n.Name.Replace("New synthetic branch; not verified Premier location", "Synth");

            VisualNodes.Add(new GraphNodeVisual
            {
                NodeId = n.NodeId,
                ShortLabel = label,
                FullName = n.Name,
                NodeType = n.NodeType,
                CityHub = n.CityHub,
                IsSyntheticBranch = n.NodeType == GraphNodeType.Branch && n.IsSynthetic,
                RecordStatus = n.RecordStatus,
                X = x, Y = y,
                IsSource = n.NodeType == GraphNodeType.HeadOffice,
                IsDestination = outBranches.Contains(n.NodeId),
                IsReturnOnlyStop = retBranches.Contains(n.NodeId),
                IsOnShortestPath = pathNodes.Contains(n.NodeId)
            });
        }

        foreach (var (_, cust) in branchCustomersList)
        {
            var (x, y) = allPositions[cust.CustomerId];
            VisualNodes.Add(new GraphNodeVisual
            {
                NodeId = cust.CustomerId,
                ShortLabel = cust.Market,
                FullName = cust.CustomerName,
                NodeType = GraphNodeType.Customer,
                CityHub = cust.CityHub,
                RecordStatus = $"Assigned to {cust.AssignedBranch}",
                X = x, Y = y,
                IsOnShortestPath = pathNodes.Contains(cust.CustomerId)
            });
        }

        AddTourLegsToVisualEdges(allPositions, _latestTour.Legs, filterBranchId: null);

        GraphCaptionText = $"Full Tour Overview: {_latestTour.TotalBranchesVisited} branches + {_latestTour.TotalCustomersVisited} customers • Green = Outbound/Handoff • Orange Dashed = Return";
    }

    private void RenderSingleBranchClusterGraph(string branchId)
    {
        var relevantLegs = _latestTour!.Legs
            .Where(l => string.Equals(l.BranchClusterId, branchId, StringComparison.OrdinalIgnoreCase) ||
                        (l.Scope == "Direct Handoff" && string.Equals(l.FromNodeId, _latestTour.CustomersByBranch.GetValueOrDefault(branchId)?.LastOrDefault()?.CustomerId, StringComparison.OrdinalIgnoreCase)) ||
                        (l.Scope == "Return to H.O." && string.Equals(l.FromNodeId, _latestTour.CustomersByBranch.GetValueOrDefault(branchId)?.LastOrDefault()?.CustomerId, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var custs = _latestTour.CustomersByBranch.GetValueOrDefault(branchId) ?? [];
        var branchNode = _latestMacroNetwork!.Graph.GetNode(branchId);

        var focusNodes = new List<GraphNode>();
        if (branchNode is not null) focusNodes.Add(branchNode);
        foreach (var c in custs)
        {
            focusNodes.Add(new GraphNode
            {
                NodeId = c.CustomerId,
                Name = c.CustomerName,
                NodeType = GraphNodeType.Customer,
                CityHub = c.CityHub,
                Latitude = c.Latitude,
                Longitude = c.Longitude,
                RecordStatus = c.Market
            });
        }

        // Also include connected macro endpoints for entry & outgoing handoff
        foreach (var leg in relevantLegs)
        {
            foreach (var nid in leg.PathNodes)
            {
                if (focusNodes.Any(x => string.Equals(x.NodeId, nid, StringComparison.OrdinalIgnoreCase))) continue;
                var macro = _latestMacroNetwork.Graph.GetNode(nid);
                if (macro is not null) focusNodes.Add(macro);
            }
        }

        var posMap = ComputeMacroPositions(focusNodes, minDist: 92.0);
        HasActivePath = true;

        foreach (var n in focusNodes)
        {
            var (x, y) = posMap[n.NodeId];
            VisualNodes.Add(new GraphNodeVisual
            {
                NodeId = n.NodeId,
                ShortLabel = n.Name,
                FullName = n.Name,
                NodeType = n.NodeType,
                CityHub = n.CityHub,
                RecordStatus = n.RecordStatus,
                X = x, Y = y,
                IsSource = string.Equals(n.NodeId, branchId, StringComparison.OrdinalIgnoreCase) || n.NodeType == GraphNodeType.HeadOffice,
                IsReturnOnlyStop = _latestReturnOnlyIds.Contains(n.NodeId),
                IsOnShortestPath = true
            });
        }

        AddTourLegsToVisualEdges(posMap, relevantLegs, filterBranchId: null);
        GraphCaptionText = $"Focused Cluster {branchId}: {custs.Count} assigned customers + entry/handoff links";
    }

    private void AddTourLegsToVisualEdges(
        Dictionary<string, (double X, double Y)> posMap,
        IReadOnlyList<HierarchicalTourLeg> legs,
        string? filterBranchId)
    {
        var seenEdges = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var leg in legs.Where(l => l.IsReachable))
        {
            if (filterBranchId is not null && !string.Equals(leg.BranchClusterId, filterBranchId, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isReturn = leg.Phase.StartsWith("Return", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < leg.PathNodes.Count; i++)
            {
                string u = leg.PathNodes[i];
                string v = leg.PathNodes[i + 1];
                if (!posMap.TryGetValue(u, out var p1) || !posMap.TryGetValue(v, out var p2))
                    continue;

                string edgeKey = $"{u}->{v}|{(isReturn ? "R" : "O")}";
                if (!seenEdges.Add(edgeKey)) continue;

                double totalLegKm = leg.EffectiveDistanceKm ?? 0;
                double legDist = leg.PathNodes.Count == 2 ? totalLegKm : totalLegKm / Math.Max(1, leg.PathNodes.Count - 1);
                double ox = 0, oy = 0;
                if (isReturn && seenEdges.Contains($"{v}->{u}|O"))
                    (ox, oy) = ComputeOffset(p1.X, p1.Y, p2.X, p2.Y, 4.0);

                VisualEdges.Add(new GraphEdgeVisual
                {
                    SourceNodeId = u,
                    DestinationNodeId = v,
                    EdgeType = leg.Scope == "Customer Visit"
                        ? GraphEdgeType.CustomerToCustomer
                        : (leg.Scope == "Direct Handoff" ? GraphEdgeType.BranchToCustomer : GraphEdgeType.BranchToBranch),
                    DistanceKm = Math.Round(legDist, 2),
                    X1 = p1.X + ox, Y1 = p1.Y + oy,
                    X2 = p2.X + ox, Y2 = p2.Y + oy,
                    IsOnShortestPath = !isReturn,
                    IsOnReturnPath = isReturn
                });
            }
        }
    }

    private static (double ox, double oy) ComputeOffset(double x1, double y1, double x2, double y2, double px)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        double len = Math.Sqrt(dx * dx + dy * dy);
        return len < 1e-6 ? (0, px) : (-dy / len * px, dx / len * px);
    }

    private static Dictionary<string, (double X, double Y)> ComputeMacroPositions(List<GraphNode> nodes, double minDist = 115.0)
    {
        var map = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);
        if (nodes.Count == 0) return map;

        var geo = nodes.Where(n => n.Latitude.HasValue && n.Longitude.HasValue).ToList();
        if (geo.Count >= 2)
        {
            double minLat = geo.Min(n => n.Latitude!.Value);
            double maxLat = geo.Max(n => n.Latitude!.Value);
            double minLon = geo.Min(n => n.Longitude!.Value);
            double maxLon = geo.Max(n => n.Longitude!.Value);
            double latSpan = Math.Max(0.015, maxLat - minLat);
            double lonSpan = Math.Max(0.015, maxLon - minLon);

            foreach (var n in geo)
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
                map[n.NodeId] = (Math.Clamp(avgX + 140, 120, 880), Math.Clamp(avgY, 100, 520));
            else
            {
                double angle = (2 * Math.PI * i) / Math.Max(1, unplaced.Count);
                map[n.NodeId] = (500 + 230 * Math.Cos(angle), 300 + 190 * Math.Sin(angle));
            }
        }

        var ids = map.Keys.ToList();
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
