using System.Collections.ObjectModel;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class SupplyAreaViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private string _selectedCityHub = "All Cities";
    private string _searchText = string.Empty;

    public override AppScreen ScreenId => AppScreen.SupplyAreaManagement;
    public override string PageTitle => "Supply Area Management";
    public override string Breadcrumb => "Home / Distribution / Supply Areas";
    public override string Subtitle => "City/town supply areas, intra-city markets, and branch customer coverage (MS SQL)";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<SupplyArea> SupplyAreas { get; } = new();

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set { if (SetProperty(ref _selectedCityHub, value)) ReloadAreas(); }
    }

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) ReloadAreas(); }
    }

    public int AreasCount => SupplyAreas.Count;
    public int CustomersCoveredSum => SupplyAreas.Sum(a => a.CustomerCount);

    public SupplyAreaViewModel(AppWorkspaceService workspace)
    {
        _workspace = workspace;
        _workspace.DatabaseChanged += (_, _) => ReloadAll();
        ReloadAll();
    }

    public override void OnNavigatedTo() => ReloadAll();

    private void ReloadAll()
    {
        CityHubOptions.Clear();
        CityHubOptions.Add("All Cities");
        foreach (var c in _workspace.Cities.GetAll()) CityHubOptions.Add(c.CityHub);
        if (!CityHubOptions.Contains(SelectedCityHub)) _selectedCityHub = "All Cities";
        OnPropertyChanged(nameof(SelectedCityHub));
        ReloadAreas();
    }

    private void ReloadAreas()
    {
        var q = SearchText?.Trim() ?? string.Empty;
        SupplyAreas.Clear();
        foreach (var area in _workspace.Distribution.GetSupplyAreas(SelectedCityHub))
        {
            if (string.IsNullOrEmpty(q) ||
                area.CityHub.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                area.BranchId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                area.MarketName.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                SupplyAreas.Add(area);
            }
        }
        OnPropertyChanged(nameof(AreasCount));
        OnPropertyChanged(nameof(CustomersCoveredSum));
    }
}
