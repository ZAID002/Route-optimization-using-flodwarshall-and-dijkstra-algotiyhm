using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class CityManagementViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private string _searchText = string.Empty;
    private City? _selectedCity;

    public override AppScreen ScreenId => AppScreen.CityManagement;
    public override string PageTitle => "City Management";
    public override string Breadcrumb => "Home / Master Data / City Management";
    public override string Subtitle => "20 Pakistani distribution hubs from Cities.csv (MS SQL)";

    public ObservableCollection<City> FilteredCities { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) ApplyFilter(); }
    }

    public City? SelectedCity
    {
        get => _selectedCity;
        set => SetProperty(ref _selectedCity, value);
    }

    public int TotalHubsCount => FilteredCities.Count;
    public int TotalBranchesSum => FilteredCities.Sum(c => c.TotalBranches);
    public int TotalCustomersSum => FilteredCities.Sum(c => c.TotalCustomers);

    public ICommand ExploreCityGraphCommand { get; }

    public CityManagementViewModel(AppWorkspaceService workspace, INavigationService navigationService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        ExploreCityGraphCommand = new RelayCommand(p =>
        {
            if (p is City city)
            {
                _workspace.ActiveCriteria = new GraphSelectionCriteria
                {
                    Mode = GraphSelectionMode.ModeB_BranchToBranch,
                    CityHubFilter = city.CityHub,
                    IncludeBranchToBranchEdges = true
                };
                _workspace.RebuildActiveGraph();
                _navigationService.NavigateTo(AppScreen.GraphExplorer);
            }
        });
        _workspace.DatabaseChanged += (_, _) => ApplyFilter();
        ApplyFilter();
    }

    public override void OnNavigatedTo() => ApplyFilter();

    private void ApplyFilter()
    {
        var all = _workspace.Cities.GetAll();
        var q = SearchText?.Trim() ?? string.Empty;
        FilteredCities.Clear();
        foreach (var c in all)
        {
            if (string.IsNullOrEmpty(q) ||
                c.CityId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.CityHub.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredCities.Add(c);
            }
        }
        SelectedCity ??= FilteredCities.FirstOrDefault();
        OnPropertyChanged(nameof(TotalHubsCount));
        OnPropertyChanged(nameof(TotalBranchesSum));
        OnPropertyChanged(nameof(TotalCustomersSum));
    }
}
