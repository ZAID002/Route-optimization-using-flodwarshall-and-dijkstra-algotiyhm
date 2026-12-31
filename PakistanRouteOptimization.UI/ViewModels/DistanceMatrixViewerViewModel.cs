using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class MatrixBlockSummaryRow
{
    public int BlockNumber { get; init; }
    public string BlockCode => $"B{BlockNumber:00}";
    public string FileName { get; init; } = string.Empty;
    public string RowRange { get; init; } = string.Empty;
    public string ColRange { get; init; } = string.Empty;
    public string Dimensions => "375 × 375";
}

public sealed class DistanceMatrixViewerViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;

    private string _lookupType = "Branch ↔ Branch";
    private string _selectedSourceId = string.Empty;
    private string _selectedTargetId = string.Empty;
    private string _lookupResult = "Select Source and Destination IDs and click Lookup to query MS SQL.";
    private string _subsetCityFilter = string.Empty;

    public override AppScreen ScreenId => AppScreen.DistanceMatrixViewer;
    public override string PageTitle => "Distance Matrix Viewer";
    public override string Breadcrumb => "Home / Database & Matrices / Distance Matrix Viewer";
    public override string Subtitle => "Query normalized MS SQL matrices & inspect 16-block customer matrix structure (Haversine × 1.25)";

    public ObservableCollection<string> LookupTypeOptions { get; } = new()
    {
        "Branch ↔ Branch",
        "Branch ↔ Customer",
        "Customer ↔ Customer"
    };

    public ObservableCollection<string> SourceIdOptions { get; } = new();
    public ObservableCollection<string> TargetIdOptions { get; } = new();
    public ObservableCollection<DistanceEntry> SubsetRows { get; } = new();
    public ObservableCollection<MatrixBlockSummaryRow> MatrixBlocks { get; } = new();
    public ObservableCollection<string> CityHubOptions { get; } = new();

    public string LookupType
    {
        get => _lookupType;
        set
        {
            if (SetProperty(ref _lookupType, value))
                RebuildNodeChoices();
        }
    }

    public string SelectedSourceId { get => _selectedSourceId; set => SetProperty(ref _selectedSourceId, value); }
    public string SelectedTargetId { get => _selectedTargetId; set => SetProperty(ref _selectedTargetId, value); }
    public string LookupResult { get => _lookupResult; set => SetProperty(ref _lookupResult, value); }

    public string SubsetCityFilter
    {
        get => _subsetCityFilter;
        set
        {
            if (SetProperty(ref _subsetCityFilter, value))
                LoadCitySubsetSlice();
        }
    }

    public long BranchEdgeCount => _workspace.Distances.GetBranchDistanceCount();
    public long BranchCustomerEdgeCount => _workspace.Distances.GetBranchCustomerDistanceCount();
    public long CustomerEdgeCount => _workspace.Distances.GetCustomerDistanceCount();

    public ICommand LookupCommand { get; }

    public DistanceMatrixViewerViewModel(AppWorkspaceService workspace)
    {
        _workspace = workspace;
        LookupCommand = new RelayCommand(PerformLookup);

        Build16BlockMetadata();
        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        CityHubOptions.Clear();
        foreach (var c in _workspace.Cities.GetAll()) CityHubOptions.Add(c.CityHub);
        if (string.IsNullOrWhiteSpace(SubsetCityFilter) && CityHubOptions.Count > 0)
            _subsetCityFilter = CityHubOptions[0];
        OnPropertyChanged(nameof(SubsetCityFilter));

        RebuildNodeChoices();
        LoadCitySubsetSlice();
        OnPropertyChanged(nameof(BranchEdgeCount));
        OnPropertyChanged(nameof(BranchCustomerEdgeCount));
        OnPropertyChanged(nameof(CustomerEdgeCount));
    }

    private void RebuildNodeChoices()
    {
        SourceIdOptions.Clear();
        TargetIdOptions.Clear();

        var branches = _workspace.Branches.GetAll().Select(b => $"{b.BranchId} — {b.BranchName} ({b.CityHub})").ToList();
        var customers = _workspace.Customers.Query(limit: 1500).Select(c => $"{c.CustomerId} — {c.CityHub} ({c.AssignedBranch})").ToList();

        if (LookupType == "Branch ↔ Branch")
        {
            foreach (var b in branches) { SourceIdOptions.Add(b); TargetIdOptions.Add(b); }
        }
        else if (LookupType == "Branch ↔ Customer")
        {
            foreach (var b in branches) SourceIdOptions.Add(b);
            foreach (var c in customers) TargetIdOptions.Add(c);
        }
        else
        {
            foreach (var c in customers) { SourceIdOptions.Add(c); TargetIdOptions.Add(c); }
        }

        SelectedSourceId = SourceIdOptions.FirstOrDefault() ?? string.Empty;
        SelectedTargetId = TargetIdOptions.Skip(1).FirstOrDefault() ?? TargetIdOptions.FirstOrDefault() ?? string.Empty;
    }

    private void PerformLookup()
    {
        if (string.IsNullOrWhiteSpace(SelectedSourceId) || string.IsNullOrWhiteSpace(SelectedTargetId))
            return;

        string src = SelectedSourceId.Split('—')[0].Trim();
        string dst = SelectedTargetId.Split('—')[0].Trim();

        double? km = LookupType switch
        {
            "Branch ↔ Branch" => _workspace.Distances.GetBranchDistance(src, dst),
            "Branch ↔ Customer" => _workspace.Distances.GetBranchCustomerDistance(src, dst),
            _ => _workspace.Distances.GetCustomerDistance(src, dst)
        };

        LookupResult = km.HasValue
            ? $"MS SQL Distance ({src} ↔ {dst}): {km.Value:N3} km  [Estimated Distance via Haversine × 1.25 — Not actual road distance]"
            : $"No distance record found in MS SQL for {src} ↔ {dst}.";
    }

    private void LoadCitySubsetSlice()
    {
        SubsetRows.Clear();
        if (string.IsNullOrWhiteSpace(SubsetCityFilter)) return;

        var branches = _workspace.Branches.GetAll(SubsetCityFilter).Select(b => b.BranchId).ToList();
        foreach (var e in _workspace.Distances.GetBranchDistancesForSubset(branches).Take(100))
            SubsetRows.Add(e);
    }

    private void Build16BlockMetadata()
    {
        MatrixBlocks.Clear();
        string[] ranges = ["0001-0375", "0376-0750", "0751-1125", "1126-1500"];
        int num = 1;
        foreach (var r in ranges)
        {
            foreach (var c in ranges)
            {
                MatrixBlocks.Add(new MatrixBlockSummaryRow
                {
                    BlockNumber = num++,
                    FileName = $"Customer_customer_rows_{r}_cols_{c}.csv",
                    RowRange = $"C{r.Replace("-", "–C")}",
                    ColRange = $"C{c.Replace("-", "–C")}"
                });
            }
        }
    }
}
