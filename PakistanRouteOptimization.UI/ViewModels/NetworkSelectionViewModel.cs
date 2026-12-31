using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class SelectableNodeItem : ObservableObject
{
    private bool _isSelected;
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string CityHub { get; init; } = string.Empty;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class NetworkSelectionViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private GraphSelectionMode _selectedMode = GraphSelectionMode.ModeB_BranchToBranch;
    private string _selectedCityHub = "All Cities";
    private bool _includeHeadOffice;
    private bool _includeBranchToBranch = true;
    private bool _includeBranchToCustomer = true;
    private bool _includeCustomerToCustomer;
    private bool _onlyAssignedBranchEdges;
    private string _maxNeighborsText = "";
    private string _previewSummary = string.Empty;
    private string _previewWarnings = string.Empty;

    public override AppScreen ScreenId => AppScreen.NetworkSelection;
    public override string PageTitle => "Network Selection";
    public override string Breadcrumb => "Home / Graph & Algorithms / Network Selection";
    public override string Subtitle => "Dynamically configure graph mode (A–E), nodes, and edges from MS SQL";

    public Array ModeOptions => Enum.GetValues(typeof(GraphSelectionMode));
    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<SelectableNodeItem> BranchItems { get; } = new();
    public ObservableCollection<SelectableNodeItem> CustomerItems { get; } = new();

    public GraphSelectionMode SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (SetProperty(ref _selectedMode, value))
                ApplyModeDefaults();
        }
    }

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set
        {
            if (SetProperty(ref _selectedCityHub, value))
                RebuildNodePickers();
        }
    }

    public bool IncludeHeadOffice { get => _includeHeadOffice; set => SetProperty(ref _includeHeadOffice, value); }
    public bool IncludeBranchToBranch { get => _includeBranchToBranch; set => SetProperty(ref _includeBranchToBranch, value); }
    public bool IncludeBranchToCustomer { get => _includeBranchToCustomer; set => SetProperty(ref _includeBranchToCustomer, value); }
    public bool IncludeCustomerToCustomer { get => _includeCustomerToCustomer; set => SetProperty(ref _includeCustomerToCustomer, value); }
    public bool OnlyAssignedBranchEdges { get => _onlyAssignedBranchEdges; set => SetProperty(ref _onlyAssignedBranchEdges, value); }
    public string MaxNeighborsText { get => _maxNeighborsText; set => SetProperty(ref _maxNeighborsText, value); }
    public string PreviewSummary { get => _previewSummary; set => SetProperty(ref _previewSummary, value); }
    public string PreviewWarnings { get => _previewWarnings; set => SetProperty(ref _previewWarnings, value); }

    public ICommand BuildAndPreviewCommand { get; }
    public ICommand OpenGraphExplorerCommand { get; }
    public ICommand OpenDijkstraCommand { get; }
    public ICommand OpenFloydWarshallCommand { get; }
    public ICommand OpenComparisonCommand { get; }
    public ICommand SelectAllBranchesCommand { get; }
    public ICommand ClearBranchesCommand { get; }
    public ICommand SelectFirst10CustomersCommand { get; }
    public ICommand ClearCustomersCommand { get; }

    public NetworkSelectionViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        BuildAndPreviewCommand = new RelayCommand(() => BuildActiveGraph(true));
        OpenGraphExplorerCommand = new RelayCommand(() => { BuildActiveGraph(false); _navigationService.NavigateTo(AppScreen.GraphExplorer); });
        OpenDijkstraCommand = new RelayCommand(() => { BuildActiveGraph(false); _navigationService.NavigateTo(AppScreen.DijkstraAlgorithm); });
        OpenFloydWarshallCommand = new RelayCommand(() => { BuildActiveGraph(false); _navigationService.NavigateTo(AppScreen.FloydWarshallAlgorithm); });
        OpenComparisonCommand = new RelayCommand(() => { BuildActiveGraph(false); _navigationService.NavigateTo(AppScreen.AlgorithmComparison); });
        SelectAllBranchesCommand = new RelayCommand(() => { foreach (var b in BranchItems) b.IsSelected = true; });
        ClearBranchesCommand = new RelayCommand(() => { foreach (var b in BranchItems) b.IsSelected = false; });
        SelectFirst10CustomersCommand = new RelayCommand(() =>
        {
            for (int i = 0; i < CustomerItems.Count; i++)
                CustomerItems[i].IsSelected = i < 10;
        });
        ClearCustomersCommand = new RelayCommand(() => { foreach (var c in CustomerItems) c.IsSelected = false; });

        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        CityHubOptions.Clear();
        CityHubOptions.Add("All Cities");
        foreach (var c in _workspace.Cities.GetAll()) CityHubOptions.Add(c.CityHub);
        if (!CityHubOptions.Contains(SelectedCityHub))
            _selectedCityHub = "Karachi";
        OnPropertyChanged(nameof(SelectedCityHub));
        RebuildNodePickers();
        BuildActiveGraph(false);
    }

    private void ApplyModeDefaults()
    {
        switch (SelectedMode)
        {
            case GraphSelectionMode.ModeA_HeadOfficeToBranches:
                IncludeHeadOffice = true;
                IncludeBranchToBranch = true;
                IncludeBranchToCustomer = false;
                IncludeCustomerToCustomer = false;
                break;
            case GraphSelectionMode.ModeB_BranchToBranch:
                IncludeHeadOffice = false;
                IncludeBranchToBranch = true;
                IncludeBranchToCustomer = false;
                IncludeCustomerToCustomer = false;
                break;
            case GraphSelectionMode.ModeC_BranchToCustomers:
                IncludeHeadOffice = false;
                IncludeBranchToBranch = true;
                IncludeBranchToCustomer = true;
                IncludeCustomerToCustomer = false;
                break;
            case GraphSelectionMode.ModeD_CustomerToCustomer:
                IncludeHeadOffice = false;
                IncludeBranchToBranch = false;
                IncludeBranchToCustomer = false;
                IncludeCustomerToCustomer = true;
                break;
        }
    }

    private void RebuildNodePickers()
    {
        BranchItems.Clear();
        foreach (var b in _workspace.Branches.GetAll(SelectedCityHub))
        {
            BranchItems.Add(new SelectableNodeItem
            {
                Id = b.BranchId,
                Label = $"{b.BranchId} — {b.BranchName} ({b.CityHub})",
                CityHub = b.CityHub,
                IsSelected = BranchItems.Count < 5
            });
        }

        CustomerItems.Clear();
        foreach (var c in _workspace.Customers.Query(cityHub: SelectedCityHub, limit: 150))
        {
            CustomerItems.Add(new SelectableNodeItem
            {
                Id = c.CustomerId,
                Label = $"{c.CustomerId} — {c.AssignedBranch} ({c.Market})",
                CityHub = c.CityHub,
                IsSelected = false
            });
        }
    }

    private void BuildActiveGraph(bool notify)
    {
        int? maxK = int.TryParse(MaxNeighborsText, out int k) && k > 0 ? k : null;
        _workspace.ActiveCriteria = new GraphSelectionCriteria
        {
            Mode = SelectedMode,
            CityHubFilter = SelectedCityHub == "All Cities" ? null : SelectedCityHub,
            IncludeHeadOffice = IncludeHeadOffice,
            BranchIds = BranchItems.Where(b => b.IsSelected).Select(b => b.Id).ToList(),
            CustomerIds = CustomerItems.Where(c => c.IsSelected).Select(c => c.Id).ToList(),
            IncludeBranchToBranchEdges = IncludeBranchToBranch,
            IncludeBranchToCustomerEdges = IncludeBranchToCustomer,
            IncludeCustomerToCustomerEdges = IncludeCustomerToCustomer,
            OnlyAssignedBranchCustomerEdges = OnlyAssignedBranchEdges,
            MaxNeighborsPerNode = maxK
        };

        var graph = _workspace.RebuildActiveGraph();
        PreviewSummary = graph.Summary;
        PreviewWarnings = graph.Warnings.Count > 0 ? string.Join(" | ", graph.Warnings) : "No warnings. Subgraph built cleanly from MS SQL.";

        if (notify)
            _dialogService.ShowToast("Subgraph Rebuilt", PreviewSummary, NotificationKind.Success);
    }
}
