using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class GraphNodeVisual : ObservableObject
{
    private bool _isSelected;
    public string NodeId { get; init; } = string.Empty;
    public string ShortLabel { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public GraphNodeType NodeType { get; init; }
    public string CityHub { get; init; } = string.Empty;
    public bool IsSyntheticBranch { get; init; }
    public string RecordStatus { get; init; } = string.Empty;
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public bool IsSource { get; init; }
    public bool IsDestination { get; init; }
    public bool IsOnShortestPath { get; init; }
    public bool IsReturnOnlyStop { get; init; }
    public bool IsUnreachable { get; init; }
    public string ToolTipText => $"{NodeId} — {FullName}\nHub: {CityHub} | Type: {NodeType}\nStatus: {RecordStatus}";

    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class GraphEdgeVisual
{
    public string SourceNodeId { get; init; } = string.Empty;
    public string DestinationNodeId { get; init; } = string.Empty;
    public GraphEdgeType EdgeType { get; init; }
    public double DistanceKm { get; init; }
    public double X1 { get; init; }
    public double Y1 { get; init; }
    public double X2 { get; init; }
    public double Y2 { get; init; }
    public double MidX => (X1 + X2) / 2.0;
    public double MidY => (Y1 + Y2) / 2.0;
    public string DistanceLabel => $"{DistanceKm:N1} km";
    public bool IsOnShortestPath { get; init; }
    public bool IsOnReturnPath { get; init; }
}

public sealed class GraphExplorerViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private GraphSelectionMode _selectedMode;
    private string _selectedCityHub = "All Cities";
    private string _selectedBranchId = "All";
    private bool _showEdgeLabels = true;
    private bool _showBranchBranchEdges = true;
    private bool _showBranchCustomerEdges = true;
    private bool _showCustomerCustomerEdges = true;
    private bool _showCustomersLayer = true;
    private GraphNodeVisual? _selectedNode;
    private string _graphStatusText = string.Empty;
    private string _warningBanner = string.Empty;
    private bool _hasActivePath;

    public override AppScreen ScreenId => AppScreen.GraphExplorer;
    public override string PageTitle => "Graph Explorer";
    public override string Breadcrumb => "Home / Graph & Algorithms / Graph Explorer";
    public override string Subtitle => "Interactive MS SQL weighted graph (Haversine × 1.25 estimated km)";

    public Array ModeOptions => Enum.GetValues(typeof(GraphSelectionMode));
    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<string> BranchIdOptions { get; } = new();
    public ObservableCollection<GraphNodeVisual> VisualNodes { get; } = new();
    public ObservableCollection<GraphEdgeVisual> VisualEdges { get; } = new();

    public GraphSelectionMode SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (SetProperty(ref _selectedMode, value))
                ApplyQuickModeAndRebuild();
        }
    }

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set
        {
            if (SetProperty(ref _selectedCityHub, value))
            {
                RebuildBranchChoices();
                ApplyQuickFilterAndRebuild();
            }
        }
    }

    public string SelectedBranchId
    {
        get => _selectedBranchId;
        set
        {
            if (SetProperty(ref _selectedBranchId, value))
                ApplyQuickFilterAndRebuild();
        }
    }

    public bool ShowEdgeLabels { get => _showEdgeLabels; set => SetProperty(ref _showEdgeLabels, value); }
    public bool ShowBranchBranchEdges { get => _showBranchBranchEdges; set { if (SetProperty(ref _showBranchBranchEdges, value)) RenderActiveGraph(); } }
    public bool ShowBranchCustomerEdges { get => _showBranchCustomerEdges; set { if (SetProperty(ref _showBranchCustomerEdges, value)) RenderActiveGraph(); } }
    public bool ShowCustomerCustomerEdges { get => _showCustomerCustomerEdges; set { if (SetProperty(ref _showCustomerCustomerEdges, value)) RenderActiveGraph(); } }
    public bool ShowCustomersLayer { get => _showCustomersLayer; set { if (SetProperty(ref _showCustomersLayer, value)) RenderActiveGraph(); } }

    public GraphNodeVisual? SelectedNode { get => _selectedNode; set => SetProperty(ref _selectedNode, value); }
    public string GraphStatusText { get => _graphStatusText; set => SetProperty(ref _graphStatusText, value); }
    public string WarningBanner { get => _warningBanner; set => SetProperty(ref _warningBanner, value); }
    public bool HasActivePath { get => _hasActivePath; set => SetProperty(ref _hasActivePath, value); }

    public ICommand NodeClickCommand { get; }
    public ICommand ExpandBranchCustomersCommand { get; }
    public ICommand CollapseCustomersCommand { get; }
    public ICommand ClearPathHighlightCommand { get; }
    public ICommand OpenNetworkSelectionCommand { get; }
    public ICommand RunDijkstraFromSelectedCommand { get; }

    public GraphExplorerViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        _selectedMode = _workspace.ActiveCriteria.Mode;

        NodeClickCommand = new RelayCommand(p =>
        {
            if (p is GraphNodeVisual node)
            {
                foreach (var n in VisualNodes) n.IsSelected = n == node;
                SelectedNode = node;
            }
        });

        ExpandBranchCustomersCommand = new RelayCommand(ExpandSelectedBranch);
        CollapseCustomersCommand = new RelayCommand(CollapseCustomers);
        ClearPathHighlightCommand = new RelayCommand(() =>
        {
            _workspace.HighlightedPathNodes.Clear();
            _workspace.HighlightedPathEdges.Clear();
            _workspace.HighlightedSourceId = null;
            _workspace.HighlightedDestinationId = null;
            RenderActiveGraph();
        });
        OpenNetworkSelectionCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.NetworkSelection));
        RunDijkstraFromSelectedCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.DijkstraAlgorithm));

        _workspace.ActiveGraphChanged += (_, _) => RenderActiveGraph();
        _workspace.DatabaseChanged += (_, _) => ReloadChoicesAndRender();

        ReloadChoicesAndRender();
    }

    public override void OnNavigatedTo()
    {
        _selectedMode = _workspace.ActiveCriteria.Mode;
        OnPropertyChanged(nameof(SelectedMode));
        ReloadChoicesAndRender();
    }

    private void ReloadChoicesAndRender()
    {
        CityHubOptions.Clear();
        CityHubOptions.Add("All Cities");
        foreach (var c in _workspace.Cities.GetAll()) CityHubOptions.Add(c.CityHub);

        _selectedCityHub = string.IsNullOrWhiteSpace(_workspace.ActiveCriteria.CityHubFilter)
            ? "All Cities"
            : _workspace.ActiveCriteria.CityHubFilter!;
        if (!CityHubOptions.Contains(_selectedCityHub)) _selectedCityHub = "All Cities";
        OnPropertyChanged(nameof(SelectedCityHub));

        RebuildBranchChoices();
        RenderActiveGraph();
    }

    private void RebuildBranchChoices()
    {
        BranchIdOptions.Clear();
        BranchIdOptions.Add("All");
        foreach (var b in _workspace.Branches.GetAll(SelectedCityHub == "All Cities" ? null : SelectedCityHub))
            BranchIdOptions.Add(b.BranchId);

        _selectedBranchId = "All";
        OnPropertyChanged(nameof(SelectedBranchId));
    }

    private void ApplyQuickModeAndRebuild()
    {
        var c = _workspace.ActiveCriteria;
        c.Mode = SelectedMode;
        if (SelectedMode == GraphSelectionMode.ModeA_HeadOfficeToBranches)
        {
            c.IncludeHeadOffice = true;
            c.IncludeBranchToBranchEdges = true;
            c.IncludeBranchToCustomerEdges = false;
            c.IncludeCustomerToCustomerEdges = false;
            c.BranchIds = [];
            c.CustomerIds = [];
        }
        else if (SelectedMode == GraphSelectionMode.ModeB_BranchToBranch)
        {
            c.IncludeHeadOffice = false;
            c.IncludeBranchToBranchEdges = true;
            c.IncludeBranchToCustomerEdges = false;
            c.IncludeCustomerToCustomerEdges = false;
            c.BranchIds = [];
            c.CustomerIds = [];
        }
        else if (SelectedMode == GraphSelectionMode.ModeC_BranchToCustomers)
        {
            c.IncludeHeadOffice = false;
            c.IncludeBranchToBranchEdges = true;
            c.IncludeBranchToCustomerEdges = true;
            c.IncludeCustomerToCustomerEdges = false;
            if (SelectedBranchId != "All") c.BranchIds = [SelectedBranchId];
            else c.BranchIds = _workspace.Branches.GetAll(SelectedCityHub == "All Cities" ? null : SelectedCityHub).Take(1).Select(b => b.BranchId).ToList();
            c.CustomerIds = [];
        }
        else if (SelectedMode == GraphSelectionMode.ModeD_CustomerToCustomer)
        {
            c.IncludeHeadOffice = false;
            c.IncludeBranchToBranchEdges = false;
            c.IncludeBranchToCustomerEdges = false;
            c.IncludeCustomerToCustomerEdges = true;
            string hub = SelectedCityHub == "All Cities" ? (_workspace.Cities.GetAll().FirstOrDefault()?.CityHub ?? "Karachi") : SelectedCityHub;
            c.CityHubFilter = hub;
            c.CustomerIds = _workspace.Customers.Query(cityHub: hub, limit: 20).Select(x => x.CustomerId).ToList();
        }
        _workspace.RebuildActiveGraph();
    }

    private void ApplyQuickFilterAndRebuild()
    {
        var c = _workspace.ActiveCriteria;
        c.CityHubFilter = SelectedCityHub == "All Cities" ? null : SelectedCityHub;
        if (SelectedBranchId != "All")
        {
            c.BranchIds = [SelectedBranchId];
            if (c.Mode == GraphSelectionMode.ModeC_BranchToCustomers)
                c.CustomerIds = [];
        }
        else
        {
            c.BranchIds = [];
            if (c.Mode == GraphSelectionMode.ModeD_CustomerToCustomer)
            {
                string hub = c.CityHubFilter ?? "Karachi";
                c.CustomerIds = _workspace.Customers.Query(cityHub: hub, limit: 20).Select(x => x.CustomerId).ToList();
            }
        }
        _workspace.RebuildActiveGraph();
    }

    private void ExpandSelectedBranch()
    {
        string? branchId = SelectedNode?.NodeType == GraphNodeType.Branch
            ? SelectedNode.NodeId
            : (SelectedBranchId != "All" ? SelectedBranchId : null);

        if (string.IsNullOrWhiteSpace(branchId))
        {
            _dialogService.ShowToast("Select a Branch", "Click any Branch node on the canvas (or choose a Branch filter) to expand its assigned customers.", NotificationKind.Info);
            return;
        }

        var custIds = _workspace.Customers.Query(assignedBranch: branchId, limit: 35).Select(c => c.CustomerId).ToList();
        var mergedCust = _workspace.ActiveCriteria.CustomerIds.Union(custIds, StringComparer.OrdinalIgnoreCase).Take(60).ToList();
        _workspace.ActiveCriteria.Mode = GraphSelectionMode.ModeE_CustomNetwork;
        if (!_workspace.ActiveCriteria.BranchIds.Contains(branchId, StringComparer.OrdinalIgnoreCase))
            _workspace.ActiveCriteria.BranchIds.Add(branchId);
        _workspace.ActiveCriteria.CustomerIds = mergedCust;
        _workspace.ActiveCriteria.IncludeBranchToCustomerEdges = true;
        _workspace.ActiveCriteria.OnlyAssignedBranchCustomerEdges = true;
        _workspace.RebuildActiveGraph(clearHighlights: false);
    }

    private void CollapseCustomers()
    {
        _workspace.ActiveCriteria.CustomerIds = [];
        if (_workspace.ActiveCriteria.Mode == GraphSelectionMode.ModeC_BranchToCustomers ||
            _workspace.ActiveCriteria.Mode == GraphSelectionMode.ModeD_CustomerToCustomer)
        {
            _workspace.ActiveCriteria.Mode = GraphSelectionMode.ModeB_BranchToBranch;
            _selectedMode = GraphSelectionMode.ModeB_BranchToBranch;
            OnPropertyChanged(nameof(SelectedMode));
        }
        _workspace.RebuildActiveGraph(clearHighlights: false);
    }

    private void RenderActiveGraph()
    {
        VisualNodes.Clear();
        VisualEdges.Clear();

        var network = _workspace.ActiveGraph;
        if (network is null || network.Graph.VertexCount == 0)
        {
            GraphStatusText = "No nodes in active graph. Import MS SQL data or select nodes in Network Selection.";
            WarningBanner = network?.Warnings.Count > 0 ? string.Join(" | ", network.Warnings) : string.Empty;
            HasActivePath = false;
            return;
        }

        var allNodes = network.Graph.Nodes
            .Where(n => ShowCustomersLayer || n.NodeType != GraphNodeType.Customer)
            .OrderBy(n => n.NodeType)
            .ThenBy(n => n.NodeId)
            .ToList();

        // Cap visible nodes cleanly if user selects hundreds without filtering
        const int maxRenderNodes = 90;
        var nodesToRender = allNodes.Take(maxRenderNodes).ToList();
        if (allNodes.Count > maxRenderNodes)
            WarningBanner = $"Showing first {maxRenderNodes} of {allNodes.Count} nodes for readability. Filter by City Hub or Branch to inspect subsets.";
        else
            WarningBanner = network.Warnings.Count > 0 ? string.Join(" | ", network.Warnings) : string.Empty;

        // Compute 2D positions using geographic coordinates when available, or radial layout
        var posMap = ComputePositions(nodesToRender);
        HashSet<string>? reachableFromSource = !string.IsNullOrWhiteSpace(_workspace.HighlightedSourceId) && network.Graph.ContainsNode(_workspace.HighlightedSourceId!)
            ? network.GetReachableNodes(_workspace.HighlightedSourceId!)
            : null;

        HasActivePath = _workspace.HighlightedPathNodes.Count > 0;

        foreach (var n in nodesToRender)
        {
            var (x, y) = posMap[n.NodeId];
            VisualNodes.Add(new GraphNodeVisual
            {
                NodeId = n.NodeId,
                ShortLabel = n.Name.Replace("New synthetic branch; not verified Premier location", "Synth").Replace("Synthetic outlet ", ""),
                FullName = n.Name,
                NodeType = n.NodeType,
                CityHub = n.CityHub,
                IsSyntheticBranch = n.NodeType == GraphNodeType.Branch && n.IsSynthetic,
                RecordStatus = n.RecordStatus,
                Latitude = n.Latitude,
                Longitude = n.Longitude,
                X = x,
                Y = y,
                IsSource = string.Equals(n.NodeId, _workspace.HighlightedSourceId, StringComparison.OrdinalIgnoreCase),
                IsDestination = string.Equals(n.NodeId, _workspace.HighlightedDestinationId, StringComparison.OrdinalIgnoreCase),
                IsOnShortestPath = _workspace.HighlightedPathNodes.Contains(n.NodeId),
                IsUnreachable = reachableFromSource is not null && !reachableFromSource.Contains(n.NodeId)
            });
        }

        var renderedIds = new HashSet<string>(nodesToRender.Select(n => n.NodeId), StringComparer.OrdinalIgnoreCase);
        var seenUndirected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var edge in network.Graph.GetAllDirectedEdges())
        {
            if (!renderedIds.Contains(edge.SourceNodeId) || !renderedIds.Contains(edge.DestinationNodeId))
                continue;

            bool edgeLayerVisible = edge.EdgeType switch
            {
                GraphEdgeType.BranchToBranch => ShowBranchBranchEdges,
                GraphEdgeType.BranchToCustomer => ShowBranchCustomerEdges,
                GraphEdgeType.CustomerToCustomer => ShowCustomerCustomerEdges,
                _ => true
            };
            if (!edgeLayerVisible) continue;

            // Deduplicate reciprocal edges visually so labels don't overlap
            string pairKey = string.Compare(edge.SourceNodeId, edge.DestinationNodeId, StringComparison.OrdinalIgnoreCase) <= 0
                ? $"{edge.SourceNodeId}|{edge.DestinationNodeId}|{edge.EdgeType}"
                : $"{edge.DestinationNodeId}|{edge.SourceNodeId}|{edge.EdgeType}";
            if (!seenUndirected.Add(pairKey)) continue;

            var (x1, y1) = posMap[edge.SourceNodeId];
            var (x2, y2) = posMap[edge.DestinationNodeId];

            bool onPath = _workspace.HighlightedPathEdges.Contains($"{edge.SourceNodeId}->{edge.DestinationNodeId}");

            // Keep canvas clean when many nodes are present: show shortest-path + primary edges
            if (VisualEdges.Count >= 180 && !onPath)
                continue;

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
                IsOnShortestPath = onPath
            });
        }

        SelectedNode = VisualNodes.FirstOrDefault();
        if (SelectedNode is not null) SelectedNode.IsSelected = true;

        GraphStatusText = $"{network.Mode}: {VisualNodes.Count} nodes, {VisualEdges.Count} displayed edges (Total graph: {network.Graph.VertexCount} V, {network.Graph.DirectedEdgeCount} directed E)";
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
                double ny = 550 - ((n.Latitude!.Value - minLat) / latSpan) * 460.0;
                map[n.NodeId] = (nx, ny);
            }
        }

        // Place HeadOffice or any nodes missing coordinates cleanly on a central/radial ring
        var unplaced = nodes.Where(n => !map.ContainsKey(n.NodeId)).ToList();
        for (int i = 0; i < unplaced.Count; i++)
        {
            var n = unplaced[i];
            if (n.NodeType == GraphNodeType.HeadOffice)
            {
                map[n.NodeId] = (500, 310);
            }
            else
            {
                double angle = (2 * Math.PI * i) / Math.Max(1, unplaced.Count);
                map[n.NodeId] = (500 + 240 * Math.Cos(angle), 310 + 200 * Math.Sin(angle));
            }
        }

        return map;
    }
}
