using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class ComparisonViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private PakistanRouteOptimization.Core.GraphEngine.NetworkGraph? _lastLoadedGraph;
    private string _selectedSourceId = string.Empty;
    private string _selectedDestinationId = string.Empty;
    private string _graphSummary = string.Empty;
    private AlgorithmComparisonResult? _latestComparison;
    private string _parityBadgeText = "Not Run Yet";

    public override AppScreen ScreenId => AppScreen.AlgorithmComparison;
    public override string PageTitle => "Algorithm Comparison";
    public override string Breadcrumb => "Home / Graph & Algorithms / Comparison";
    public override string Subtitle => "Fair side-by-side comparison of Dijkstra vs Floyd-Warshall on the identical subgraph";

    public ObservableCollection<string> GraphNodeIds { get; } = new();
    public ObservableCollection<AlgorithmComparisonResult> ComparisonHistory { get; } = new();

    public string SelectedSourceId { get => _selectedSourceId; set => SetProperty(ref _selectedSourceId, value); }
    public string SelectedDestinationId { get => _selectedDestinationId; set => SetProperty(ref _selectedDestinationId, value); }
    public string GraphSummary { get => _graphSummary; set => SetProperty(ref _graphSummary, value); }
    public AlgorithmComparisonResult? LatestComparison { get => _latestComparison; set => SetProperty(ref _latestComparison, value); }
    public string ParityBadgeText { get => _parityBadgeText; set => SetProperty(ref _parityBadgeText, value); }

    public ICommand RunComparisonCommand { get; }
    public ICommand ViewOnGraphCommand { get; }
    public ICommand ConfigureNetworkCommand { get; }

    public ComparisonViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        RunComparisonCommand = new RelayCommand(ExecuteComparison);
        ViewOnGraphCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.GraphExplorer));
        ConfigureNetworkCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.NetworkSelection));

        _workspace.ActiveGraphChanged += (_, _) => LoadNodes();
        LoadNodes();
    }

    public override void OnNavigatedTo() => LoadNodes();

    private void LoadNodes()
    {
        var g = _workspace.ActiveGraph;
        if (ReferenceEquals(g, _lastLoadedGraph) && GraphNodeIds.Count > 0)
            return;

        _lastLoadedGraph = g;
        GraphNodeIds.Clear();
        if (g is not null)
        {
            foreach (var n in g.Graph.Nodes.OrderBy(n => n.NodeId))
                GraphNodeIds.Add(n.NodeId);
            GraphSummary = $"{g.Summary} — Both algorithms run on this identical graph";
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

    private void ExecuteComparison()
    {
        var network = _workspace.ActiveGraph;
        if (network is null || network.Graph.VertexCount == 0 ||
            string.IsNullOrWhiteSpace(SelectedSourceId) || string.IsNullOrWhiteSpace(SelectedDestinationId))
        {
            _dialogService.ShowToast("Select Nodes", "Ensure the active graph has nodes and select Source and Destination.", NotificationKind.Warning);
            return;
        }

        int maxV = _workspace.GetFloydWarshallMaxVertices();
        if (network.Graph.VertexCount > maxV)
        {
            _dialogService.ShowInfoModal("Subgraph Too Large for Fair Floyd-Warshall Comparison",
                $"Active graph has {network.Graph.VertexCount} vertices (limit {maxV}). Narrow your selection in Network Selection.");
            return;
        }

        var res = _workspace.Comparison.Compare(network.Graph, SelectedSourceId, SelectedDestinationId, maxV);
        LatestComparison = res;
        ComparisonHistory.Insert(0, res);
        ParityBadgeText = res.DistancesMatch ? "Exact Distance Match" : "Distance Mismatch";

        if (res.DijkstraReachable)
        {
            var seq = res.DijkstraPathDisplay.Split('→').Select(s => s.Trim()).ToList();
            _workspace.SetHighlightedPath(SelectedSourceId, SelectedDestinationId, seq);
        }

        _workspace.Distribution.SaveRouteExecution(new RouteExecutionRecord
        {
            RunId = $"CMP-{DateTime.UtcNow:yyyyMMddHHmmssfff}",
            GraphMode = network.Mode.ToString(),
            AlgorithmName = "Comparison (Dijkstra vs Floyd-Warshall)",
            SourceNodeId = SelectedSourceId,
            DestinationNodeId = SelectedDestinationId,
            PathSequence = res.DijkstraPathDisplay,
            TotalDistanceKm = res.DijkstraReachable ? res.DijkstraDistanceKm : null,
            VertexCount = res.VertexCount,
            EdgeCount = res.DirectedEdgeCount,
            ExecutionTimeMs = res.DijkstraTimeMs + res.FloydWarshallTimeMs
        });
        _workspace.NotifyDatabaseChanged();

        _dialogService.ShowToast("Comparison Complete",
            $"{SelectedSourceId} → {SelectedDestinationId}: {ParityBadgeText} ({res.DijkstraDistanceKm:N3} km).",
            NotificationKind.Success);
    }
}
