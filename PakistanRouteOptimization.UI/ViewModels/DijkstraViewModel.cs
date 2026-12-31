using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class DijkstraViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private PakistanRouteOptimization.Core.GraphEngine.NetworkGraph? _lastLoadedGraph;
    private string _selectedSourceId = string.Empty;
    private string _selectedDestinationId = string.Empty;
    private string _graphSummary = string.Empty;
    private string _resultPathText = "Run Dijkstra on the active MS SQL subgraph to compute shortest paths.";
    private string _resultDistanceText = "—";
    private string _executionTimeText = "—";
    private string _visitedCountText = "0";
    private string _visitedOrderText = string.Empty;
    private bool _isReachable;

    public override AppScreen ScreenId => AppScreen.DijkstraAlgorithm;
    public override string PageTitle => "Dijkstra's Shortest Path";
    public override string Breadcrumb => "Home / Graph & Algorithms / Dijkstra";
    public override string Subtitle => "From-scratch O((V + E) log V) binary-heap shortest path over MS SQL subgraph";

    public ObservableCollection<string> GraphNodeIds { get; } = new();
    public ObservableCollection<DijkstraPathResult> AllReachablePaths { get; } = new();
    public ObservableCollection<RelaxationStep> RelaxationSteps { get; } = new();

    public string SelectedSourceId { get => _selectedSourceId; set => SetProperty(ref _selectedSourceId, value); }
    public string SelectedDestinationId { get => _selectedDestinationId; set => SetProperty(ref _selectedDestinationId, value); }
    public string GraphSummary { get => _graphSummary; set => SetProperty(ref _graphSummary, value); }
    public string ResultPathText { get => _resultPathText; set => SetProperty(ref _resultPathText, value); }
    public string ResultDistanceText { get => _resultDistanceText; set => SetProperty(ref _resultDistanceText, value); }
    public string ExecutionTimeText { get => _executionTimeText; set => SetProperty(ref _executionTimeText, value); }
    public string VisitedCountText { get => _visitedCountText; set => SetProperty(ref _visitedCountText, value); }
    public string VisitedOrderText { get => _visitedOrderText; set => SetProperty(ref _visitedOrderText, value); }
    public bool IsReachable { get => _isReachable; set => SetProperty(ref _isReachable, value); }

    public ICommand RunDijkstraCommand { get; }
    public ICommand HighlightInGraphCommand { get; }
    public ICommand ConfigureNetworkCommand { get; }

    public DijkstraViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        RunDijkstraCommand = new RelayCommand(ExecuteDijkstra);
        HighlightInGraphCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.GraphExplorer));
        ConfigureNetworkCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.NetworkSelection));

        _workspace.ActiveGraphChanged += (_, _) => LoadNodesFromActiveGraph();
        LoadNodesFromActiveGraph();
    }

    public override void OnNavigatedTo() => LoadNodesFromActiveGraph();

    private void LoadNodesFromActiveGraph()
    {
        var g = _workspace.ActiveGraph;
        if (ReferenceEquals(g, _lastLoadedGraph) && GraphNodeIds.Count > 0)
            return;

        _lastLoadedGraph = g;
        GraphNodeIds.Clear();
        if (g is not null)
        {
            foreach (var n in g.Graph.Nodes.OrderBy(n => n.NodeType).ThenBy(n => n.NodeId))
                GraphNodeIds.Add(n.NodeId);
            GraphSummary = $"{g.Summary} (Haversine × 1.25 est.)";
        }
        else
        {
            GraphSummary = "No active subgraph loaded.";
        }

        if (!GraphNodeIds.Contains(SelectedSourceId))
            SelectedSourceId = GraphNodeIds.FirstOrDefault() ?? string.Empty;
        if (!GraphNodeIds.Contains(SelectedDestinationId))
            SelectedDestinationId = GraphNodeIds.LastOrDefault() ?? string.Empty;
    }

    private void ExecuteDijkstra()
    {
        var network = _workspace.ActiveGraph;
        if (network is null || network.Graph.VertexCount == 0 || string.IsNullOrWhiteSpace(SelectedSourceId))
        {
            _dialogService.ShowToast("Empty Subgraph", "Import data or select nodes in Network Selection first.", NotificationKind.Warning);
            return;
        }

        var result = _workspace.Dijkstra.Run(network.Graph, SelectedSourceId, captureTrace: true);

        ExecutionTimeText = $"{result.ExecutionTimeMs:N4} ms";
        VisitedCountText = $"{result.VisitedOrder.Count} / {result.VertexCount}";
        VisitedOrderText = string.Join(" → ", result.VisitedOrder.Take(35)) + (result.VisitedOrder.Count > 35 ? " ..." : "");

        AllReachablePaths.Clear();
        foreach (var p in result.PathsByDestination.Values.OrderBy(x => x.TotalDistanceKm))
            AllReachablePaths.Add(p);

        RelaxationSteps.Clear();
        foreach (var step in result.RelaxationSteps)
            RelaxationSteps.Add(step);

        if (!string.IsNullOrWhiteSpace(SelectedDestinationId) &&
            result.PathsByDestination.TryGetValue(SelectedDestinationId, out var targetPath))
        {
            IsReachable = targetPath.IsReachable;
            ResultPathText = targetPath.PathDisplay;
            ResultDistanceText = targetPath.IsReachable
                ? $"{targetPath.TotalDistanceKm:N3} km (Est. Haversine × 1.25)"
                : "Unreachable (No valid path)";

            if (targetPath.IsReachable)
                _workspace.SetHighlightedPath(SelectedSourceId, SelectedDestinationId, targetPath.PathSequence);

            _workspace.Distribution.SaveRouteExecution(new RouteExecutionRecord
            {
                RunId = $"DIJ-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                GraphMode = network.Mode.ToString(),
                AlgorithmName = "Dijkstra O((V+E) log V)",
                SourceNodeId = SelectedSourceId,
                DestinationNodeId = SelectedDestinationId,
                PathSequence = targetPath.PathDisplay,
                TotalDistanceKm = targetPath.IsReachable ? targetPath.TotalDistanceKm : null,
                VertexCount = result.VertexCount,
                EdgeCount = result.DirectedEdgeCount,
                ExecutionTimeMs = result.ExecutionTimeMs
            });
            _workspace.NotifyDatabaseChanged();
        }

        _dialogService.ShowToast("Dijkstra Complete", $"Computed {AllReachablePaths.Count} paths from {SelectedSourceId} in {result.ExecutionTimeMs:N3} ms.", NotificationKind.Success);
    }
}
