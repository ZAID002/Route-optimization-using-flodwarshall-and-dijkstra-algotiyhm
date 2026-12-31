using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class MatrixPreviewCellRow
{
    public string RowNodeId { get; init; } = string.Empty;
    public string SampleValuesDisplay { get; init; } = string.Empty;
}

public sealed class FloydWarshallViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private FloydWarshallResult? _latestResult;
    private PakistanRouteOptimization.Core.GraphEngine.NetworkGraph? _lastLoadedGraph;
    private bool _isLoadingGraph;
    private string _selectedSourceId = string.Empty;
    private string _selectedDestinationId = string.Empty;
    private string _graphGuardStatus = string.Empty;
    private string _executionTimeText = "—";
    private string _intermediateUpdatesText = "—";
    private string _reconstructedPathText = "Run Floyd-Warshall on a controlled subnetwork to reconstruct any pair's shortest path.";
    private string _reconstructedDistText = "—";

    public override AppScreen ScreenId => AppScreen.FloydWarshallAlgorithm;
    public override string PageTitle => "Floyd-Warshall All-Pairs";
    public override string Breadcrumb => "Home / Graph & Algorithms / Floyd-Warshall";
    public override string Subtitle => "From-scratch O(V³) time, O(V²) space all-pairs shortest paths with path reconstruction";

    public ObservableCollection<string> GraphNodeIds { get; } = new();
    public ObservableCollection<MatrixPreviewCellRow> InitialMatrixPreview { get; } = new();
    public ObservableCollection<MatrixPreviewCellRow> FinalMatrixPreview { get; } = new();
    public ObservableCollection<FloydWarshallUpdate> UpdateSamples { get; } = new();

    public string SelectedSourceId
    {
        get => _selectedSourceId;
        set { if (SetProperty(ref _selectedSourceId, value)) ReconstructSelectedPair(); }
    }

    public string SelectedDestinationId
    {
        get => _selectedDestinationId;
        set { if (SetProperty(ref _selectedDestinationId, value)) ReconstructSelectedPair(); }
    }

    public string GraphGuardStatus { get => _graphGuardStatus; set => SetProperty(ref _graphGuardStatus, value); }
    public string ExecutionTimeText { get => _executionTimeText; set => SetProperty(ref _executionTimeText, value); }
    public string IntermediateUpdatesText { get => _intermediateUpdatesText; set => SetProperty(ref _intermediateUpdatesText, value); }
    public string ReconstructedPathText { get => _reconstructedPathText; set => SetProperty(ref _reconstructedPathText, value); }
    public string ReconstructedDistText { get => _reconstructedDistText; set => SetProperty(ref _reconstructedDistText, value); }

    public ICommand RunFloydWarshallCommand { get; }
    public ICommand HighlightInGraphCommand { get; }
    public ICommand ConfigureNetworkCommand { get; }

    public FloydWarshallViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        RunFloydWarshallCommand = new RelayCommand(ExecuteFloydWarshall);
        HighlightInGraphCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.GraphExplorer));
        ConfigureNetworkCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.NetworkSelection));

        _workspace.ActiveGraphChanged += (_, _) => LoadActiveGraphInfo();
        LoadActiveGraphInfo();
    }

    public override void OnNavigatedTo() => LoadActiveGraphInfo();

    private void LoadActiveGraphInfo()
    {
        if (_isLoadingGraph) return;
        var g = _workspace.ActiveGraph;
        if (ReferenceEquals(g, _lastLoadedGraph) && GraphNodeIds.Count > 0)
            return;

        _isLoadingGraph = true;
        try
        {
            bool topologyChanged = _lastLoadedGraph is null || g is null ||
                !string.Equals(g.Summary, _lastLoadedGraph.Summary, StringComparison.Ordinal) ||
                g.Graph.VertexCount != _lastLoadedGraph.Graph.VertexCount ||
                g.Graph.DirectedEdgeCount != _lastLoadedGraph.Graph.DirectedEdgeCount;

            _lastLoadedGraph = g;
            if (topologyChanged)
                _latestResult = null;
            GraphNodeIds.Clear();
            int maxV = _workspace.GetFloydWarshallMaxVertices();

            if (g is not null)
            {
                foreach (var n in g.Graph.Nodes.OrderBy(n => n.NodeId))
                    GraphNodeIds.Add(n.NodeId);

                GraphGuardStatus = g.Graph.VertexCount > maxV
                    ? $"WARNING: Active graph has {g.Graph.VertexCount} vertices (> limit {maxV}). Narrow your selection before running O(V³)."
                    : $"Ready: V = {g.Graph.VertexCount} vertices (limit {maxV}), E = {g.Graph.DirectedEdgeCount} directed edges.";
            }
            else
            {
                GraphGuardStatus = "No active subgraph loaded.";
            }

            if (!GraphNodeIds.Contains(SelectedSourceId))
                SetProperty(ref _selectedSourceId, GraphNodeIds.FirstOrDefault() ?? string.Empty, nameof(SelectedSourceId));
            if (!GraphNodeIds.Contains(SelectedDestinationId))
                SetProperty(ref _selectedDestinationId, GraphNodeIds.LastOrDefault() ?? string.Empty, nameof(SelectedDestinationId));
        }
        finally
        {
            _isLoadingGraph = false;
        }
    }

    private void ExecuteFloydWarshall()
    {
        var network = _workspace.ActiveGraph;
        if (network is null || network.Graph.VertexCount == 0)
        {
            _dialogService.ShowToast("Empty Subgraph", "Load MS SQL data or select a subgraph first.", NotificationKind.Warning);
            return;
        }

        int maxV = _workspace.GetFloydWarshallMaxVertices();
        if (network.Graph.VertexCount > maxV)
        {
            _dialogService.ShowInfoModal("Floyd-Warshall Vertex Limit Exceeded",
                $"Selected subgraph has {network.Graph.VertexCount} vertices, exceeding the configured O(V³) safety limit of {maxV}.\n\n" +
                $"Please filter by City Hub or Branch in Network Selection (never run Floyd-Warshall over all 1,500 customers by default).");
            return;
        }

        var result = _workspace.FloydWarshall.Run(network.Graph, maxV, captureUpdateSamples: true);
        _latestResult = result;
        ExecutionTimeText = $"{result.ExecutionTimeMs:N4} ms";
        IntermediateUpdatesText = result.IntermediateUpdateCount.ToString("N0");

        UpdateSamples.Clear();
        foreach (var u in result.SampleUpdates) UpdateSamples.Add(u);

        PopulateMatrixPreview(InitialMatrixPreview, result.NodeIds, result.InitialMatrix);
        PopulateMatrixPreview(FinalMatrixPreview, result.NodeIds, result.FinalMatrix);

        ReconstructSelectedPair();

        if (!string.IsNullOrWhiteSpace(SelectedSourceId) && !string.IsNullOrWhiteSpace(SelectedDestinationId))
        {
            var pair = result.ReconstructPath(SelectedSourceId, SelectedDestinationId);
            _workspace.Distribution.SaveRouteExecution(new RouteExecutionRecord
            {
                RunId = $"FW-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                GraphMode = network.Mode.ToString(),
                AlgorithmName = "Floyd-Warshall O(V^3)",
                SourceNodeId = SelectedSourceId,
                DestinationNodeId = SelectedDestinationId,
                PathSequence = pair.PathDisplay,
                TotalDistanceKm = pair.IsReachable ? pair.TotalDistanceKm : null,
                VertexCount = result.VertexCount,
                EdgeCount = result.DirectedEdgeCount,
                ExecutionTimeMs = result.ExecutionTimeMs
            });
            _workspace.NotifyDatabaseChanged();
        }

        _dialogService.ShowToast("Floyd-Warshall Complete", $"All-pairs matrix ({result.VertexCount}×{result.VertexCount}) computed in {result.ExecutionTimeMs:N3} ms.", NotificationKind.Success);
    }

    private void ReconstructSelectedPair()
    {
        if (_isLoadingGraph || _latestResult is null || string.IsNullOrWhiteSpace(SelectedSourceId) || string.IsNullOrWhiteSpace(SelectedDestinationId))
            return;

        var path = _latestResult.ReconstructPath(SelectedSourceId, SelectedDestinationId);
        ReconstructedPathText = path.PathDisplay;
        ReconstructedDistText = path.IsReachable
            ? $"{path.TotalDistanceKm:N3} km (Est. Haversine × 1.25)"
            : "Unreachable (∞)";

        if (path.IsReachable)
            _workspace.SetHighlightedPath(SelectedSourceId, SelectedDestinationId, path.PathSequence);
    }

    private static void PopulateMatrixPreview(ObservableCollection<MatrixPreviewCellRow> target, string[] nodeIds, double[,] mat)
    {
        target.Clear();
        int maxShow = Math.Min(12, nodeIds.Length);
        for (int i = 0; i < maxShow; i++)
        {
            var cells = new List<string>(maxShow);
            for (int j = 0; j < maxShow; j++)
            {
                double v = mat[i, j];
                cells.Add(double.IsPositiveInfinity(v) ? $"{nodeIds[j]}:∞" : $"{nodeIds[j]}:{v:0.#}");
            }
            target.Add(new MatrixPreviewCellRow
            {
                RowNodeId = nodeIds[i],
                SampleValuesDisplay = string.Join("   |   ", cells)
            });
        }
    }
}
