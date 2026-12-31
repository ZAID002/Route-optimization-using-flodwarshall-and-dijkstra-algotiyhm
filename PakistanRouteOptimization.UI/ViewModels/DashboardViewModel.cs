using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class DashboardViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private string _citiesCount = "0";
    private string _branchesCount = "0";
    private string _branchesSubtitle = string.Empty;
    private string _customersCount = "0";
    private string _customersSubtitle = string.Empty;
    private string _distanceEdgesCount = "0";
    private string _distanceEdgesSubtitle = string.Empty;
    private string _runsCount = "0";
    private string _headOfficeStatus = "Unconfigured";
    private bool _needsImport;

    public override AppScreen ScreenId => AppScreen.Dashboard;
    public override string PageTitle => "Dashboard";
    public override string Breadcrumb => "Home / Overview / Dashboard";
    public override string Subtitle => "Database-driven Pakistan distribution network overview";

    public string CitiesCount { get => _citiesCount; set => SetProperty(ref _citiesCount, value); }
    public string BranchesCount { get => _branchesCount; set => SetProperty(ref _branchesCount, value); }
    public string BranchesSubtitle { get => _branchesSubtitle; set => SetProperty(ref _branchesSubtitle, value); }
    public string CustomersCount { get => _customersCount; set => SetProperty(ref _customersCount, value); }
    public string CustomersSubtitle { get => _customersSubtitle; set => SetProperty(ref _customersSubtitle, value); }
    public string DistanceEdgesCount { get => _distanceEdgesCount; set => SetProperty(ref _distanceEdgesCount, value); }
    public string DistanceEdgesSubtitle { get => _distanceEdgesSubtitle; set => SetProperty(ref _distanceEdgesSubtitle, value); }
    public string RunsCount { get => _runsCount; set => SetProperty(ref _runsCount, value); }
    public string HeadOfficeStatus { get => _headOfficeStatus; set => SetProperty(ref _headOfficeStatus, value); }
    public bool NeedsImport { get => _needsImport; set => SetProperty(ref _needsImport, value); }

    public ObservableCollection<RouteExecutionRecord> RecentExecutions { get; } = new();
    public ObservableCollection<City> TopCityHubs { get; } = new();

    public ICommand GoToImportCommand { get; }
    public ICommand GoToGraphExplorerCommand { get; }
    public ICommand GoToDijkstraCommand { get; }
    public ICommand GoToFloydWarshallCommand { get; }
    public ICommand GoToComparisonCommand { get; }
    public ICommand GoToHeadOfficeCommand { get; }

    public DashboardViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        GoToImportCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.DatabaseImportValidation));
        GoToGraphExplorerCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.GraphExplorer));
        GoToDijkstraCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.DijkstraAlgorithm));
        GoToFloydWarshallCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.FloydWarshallAlgorithm));
        GoToComparisonCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.AlgorithmComparison));
        GoToHeadOfficeCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.HeadOfficeConfiguration));

        _workspace.DatabaseChanged += (_, _) => Refresh();
        Refresh();
    }

    public override void OnNavigatedTo() => Refresh();

    public void Refresh()
    {
        var cities = _workspace.Cities.GetAll();
        var branches = _workspace.Branches.GetAll();
        int origBr = branches.Count(b => !b.IsSynthetic);
        int synthBr = branches.Count(b => b.IsSynthetic);

        int totalCust = _workspace.Customers.GetCount();
        int origCust = cities.Sum(c => c.OriginalCustomers);
        int newCust = cities.Sum(c => c.NewCustomers);

        long bb = _workspace.Distances.GetBranchDistanceCount();
        long bc = _workspace.Distances.GetBranchCustomerDistanceCount();
        long cc = _workspace.Distances.GetCustomerDistanceCount();

        CitiesCount = cities.Count.ToString();
        NeedsImport = cities.Count == 0;

        BranchesCount = branches.Count.ToString();
        BranchesSubtitle = $"{origBr} Original • {synthBr} Synthetic";

        CustomersCount = totalCust.ToString("N0");
        CustomersSubtitle = $"{origCust:N0} Original • {newCust:N0} Synthetic";

        DistanceEdgesCount = (bb + bc + cc).ToString("N0");
        DistanceEdgesSubtitle = $"BB: {bb:N0} | BC: {bc:N0} | CC: {cc:N0}";

        var runs = _workspace.Distribution.GetRouteExecutions(8);
        RunsCount = runs.Count.ToString();

        var ho = _workspace.Distances.GetHeadOfficeProfile();
        var hoConns = _workspace.Distances.GetHeadOfficeConnections(ho.HeadOfficeId).Count;
        HeadOfficeStatus = ho.IsConfigured ? $"Configured ({hoConns} branch links)" : $"Unconfigured ({hoConns} links)";

        RecentExecutions.Clear();
        foreach (var r in runs) RecentExecutions.Add(r);

        TopCityHubs.Clear();
        foreach (var c in cities.OrderByDescending(x => x.TotalCustomers).Take(10))
            TopCityHubs.Add(c);
    }
}
