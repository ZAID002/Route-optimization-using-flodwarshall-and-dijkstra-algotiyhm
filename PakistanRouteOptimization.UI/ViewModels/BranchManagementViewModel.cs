using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class BranchManagementViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;

    private string _searchText = string.Empty;
    private string _selectedCityHub = "All Cities";
    private string _selectedOriginFilter = "All";

    public override AppScreen ScreenId => AppScreen.BranchManagement;
    public override string PageTitle => "Branch Management";
    public override string Breadcrumb => "Home / Master Data / Branch Management";
    public override string Subtitle => "75 branches (B001–B066 Original, B067–B075 Synthetic) stored in MS SQL";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<string> OriginFilterOptions { get; } = new() { "All", "Original Only", "Synthetic Only" };
    public ObservableCollection<Branch> FilteredBranches { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) Refresh(); }
    }

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set { if (SetProperty(ref _selectedCityHub, value)) Refresh(); }
    }

    public string SelectedOriginFilter
    {
        get => _selectedOriginFilter;
        set { if (SetProperty(ref _selectedOriginFilter, value)) Refresh(); }
    }

    public int TotalCount => FilteredBranches.Count;
    public int OriginalCount => FilteredBranches.Count(b => !b.IsSynthetic);
    public int SyntheticCount => FilteredBranches.Count(b => b.IsSynthetic);

    public ICommand ToggleStatusCommand { get; }
    public ICommand ViewBranchCustomersGraphCommand { get; }

    public BranchManagementViewModel(AppWorkspaceService workspace, INavigationService navigationService, IDialogService dialogService)
    {
        _workspace = workspace;
        _navigationService = navigationService;
        _dialogService = dialogService;

        ToggleStatusCommand = new RelayCommand(p =>
        {
            if (p is Branch b)
            {
                string next = b.BranchStatus == "Active" ? "Inactive" : "Active";
                _workspace.Branches.UpdateStatus(b.BranchId, next);
                Refresh();
                _dialogService.ShowToast("Branch Status Updated", $"{b.BranchId} ({b.BranchName}) is now {next} in MS SQL.", NotificationKind.Success);
            }
        });

        ViewBranchCustomersGraphCommand = new RelayCommand(p =>
        {
            if (p is Branch b)
            {
                _workspace.ActiveCriteria = new GraphSelectionCriteria
                {
                    Mode = GraphSelectionMode.ModeC_BranchToCustomers,
                    CityHubFilter = b.CityHub,
                    BranchIds = [b.BranchId],
                    IncludeBranchToCustomerEdges = true,
                    IncludeCustomerToCustomerEdges = false
                };
                _workspace.RebuildActiveGraph();
                _navigationService.NavigateTo(AppScreen.GraphExplorer);
            }
        });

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
        Refresh();
    }

    private void Refresh()
    {
        bool? synth = SelectedOriginFilter switch
        {
            "Original Only" => false,
            "Synthetic Only" => true,
            _ => null
        };
        var rows = _workspace.Branches.GetAll(SelectedCityHub, synth);
        var q = SearchText?.Trim() ?? string.Empty;

        FilteredBranches.Clear();
        foreach (var b in rows)
        {
            if (string.IsNullOrEmpty(q) ||
                b.BranchId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.BranchName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.CityHub.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.RecordStatus.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredBranches.Add(b);
            }
        }
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(OriginalCount));
        OnPropertyChanged(nameof(SyntheticCount));
    }
}
