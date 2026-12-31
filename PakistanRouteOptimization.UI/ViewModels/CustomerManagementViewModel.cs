using System.Collections.ObjectModel;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class CustomerManagementViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;

    private string _searchText = string.Empty;
    private string _selectedCityHub = "All Cities";
    private string _selectedBranchId = "All Branches";
    private string _selectedOriginFilter = "All";
    private Customer? _selectedCustomer;

    public override AppScreen ScreenId => AppScreen.CustomerManagement;
    public override string PageTitle => "Customer Management";
    public override string Breadcrumb => "Home / Master Data / Customer Management";
    public override string Subtitle => "1,500 customers (C0001–C1500) with Assigned Branch & Haversine × 1.25 distance";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<string> BranchOptions { get; } = new();
    public ObservableCollection<string> OriginFilterOptions { get; } = new() { "All", "Original (C0001–C1320)", "New Synthetic (C1321–C1500)" };
    public ObservableCollection<Customer> FilteredCustomers { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) Refresh(); }
    }

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set
        {
            if (SetProperty(ref _selectedCityHub, value))
            {
                RebuildBranchOptions();
                Refresh();
            }
        }
    }

    public string SelectedBranchId
    {
        get => _selectedBranchId;
        set { if (SetProperty(ref _selectedBranchId, value)) Refresh(); }
    }

    public string SelectedOriginFilter
    {
        get => _selectedOriginFilter;
        set { if (SetProperty(ref _selectedOriginFilter, value)) Refresh(); }
    }

    public Customer? SelectedCustomer
    {
        get => _selectedCustomer;
        set => SetProperty(ref _selectedCustomer, value);
    }

    public int FilteredCount => FilteredCustomers.Count;

    public CustomerManagementViewModel(AppWorkspaceService workspace)
    {
        _workspace = workspace;
        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        CityHubOptions.Clear();
        CityHubOptions.Add("All Cities");
        foreach (var c in _workspace.Cities.GetAll())
            CityHubOptions.Add(c.CityHub);
        if (!CityHubOptions.Contains(SelectedCityHub))
            _selectedCityHub = "All Cities";
        OnPropertyChanged(nameof(SelectedCityHub));
        RebuildBranchOptions();
        Refresh();
    }

    private void RebuildBranchOptions()
    {
        BranchOptions.Clear();
        BranchOptions.Add("All Branches");
        foreach (var b in _workspace.Branches.GetAll(SelectedCityHub))
            BranchOptions.Add(b.BranchId);
        if (!BranchOptions.Contains(SelectedBranchId))
            _selectedBranchId = "All Branches";
        OnPropertyChanged(nameof(SelectedBranchId));
    }

    private void Refresh()
    {
        bool? synth = SelectedOriginFilter.StartsWith("Original") ? false
            : SelectedOriginFilter.StartsWith("New") ? true
            : null;

        var rows = _workspace.Customers.Query(
            cityHub: SelectedCityHub,
            assignedBranch: SelectedBranchId,
            searchText: SearchText,
            isSynthetic: synth,
            limit: 1600);

        FilteredCustomers.Clear();
        foreach (var c in rows) FilteredCustomers.Add(c);
        SelectedCustomer = FilteredCustomers.FirstOrDefault();
        OnPropertyChanged(nameof(FilteredCount));
    }
}
