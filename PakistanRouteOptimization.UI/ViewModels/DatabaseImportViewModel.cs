using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class MetadataEntryRow
{
    public string Key { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
}

public sealed class DatabaseImportViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private string _dataDirectoryPath;
    private bool _isImporting;
    private double _importProgress;
    private string _progressMessage = "Ready to import or validate dataset into MS SQL PakistanDistribution.";
    private string _dbSummaryText = string.Empty;

    public override AppScreen ScreenId => AppScreen.DatabaseImportValidation;
    public override string PageTitle => "Database Import & Validation";
    public override string Breadcrumb => "Home / Database & Matrices / Import & Validation";
    public override string Subtitle => "Import Cities, Branches, Customers, and 16-block distance matrices into MS SQL";

    public string DatabasePath => _workspace.DbContext.DatabasePath;

    public string DataDirectoryPath
    {
        get => _dataDirectoryPath;
        set => SetProperty(ref _dataDirectoryPath, value);
    }

    public bool IsImporting
    {
        get => _isImporting;
        set => SetProperty(ref _isImporting, value);
    }

    public double ImportProgress
    {
        get => _importProgress;
        set => SetProperty(ref _importProgress, value);
    }

    public string ProgressMessage
    {
        get => _progressMessage;
        set => SetProperty(ref _progressMessage, value);
    }

    public string DbSummaryText
    {
        get => _dbSummaryText;
        set => SetProperty(ref _dbSummaryText, value);
    }

    public ObservableCollection<MetadataEntryRow> ReadmeMetadata { get; } = new();
    public ObservableCollection<DataImportHistoryEntry> ImportHistory { get; } = new();
    public ObservableCollection<FileImportSummary> LatestImportSummaries { get; } = new();

    public ICommand RunFullImportCommand { get; }
    public ICommand BrowseFolderCommand { get; }

    public DatabaseImportViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;
        _dataDirectoryPath = _workspace.DefaultDataDirectory;

        RunFullImportCommand = new RelayCommand(() => _ = ExecuteImportAsync(), () => !IsImporting);
        BrowseFolderCommand = new RelayCommand(BrowseFolder);

        _workspace.DatabaseChanged += (_, _) => Refresh();
        Refresh();
    }

    public override void OnNavigatedTo() => Refresh();

    private void BrowseFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Dataset Folder containing Cities.csv, Branches.csv, Customers.csv"
        };
        if (dlg.ShowDialog() == true)
            DataDirectoryPath = dlg.FolderName;
    }

    private async Task ExecuteImportAsync()
    {
        if (IsImporting) return;
        IsImporting = true;
        RelayCommand.RaiseCanExecuteChanged();
        LatestImportSummaries.Clear();

        try
        {
            var progress = new Progress<(string Stage, double Percent)>(p =>
            {
                ProgressMessage = p.Stage;
                ImportProgress = p.Percent;
            });

            var report = await _workspace.ImportService.ImportAllAsync(DataDirectoryPath, progress);
            foreach (var f in report.FileSummaries)
                LatestImportSummaries.Add(f);

            _workspace.NotifyDatabaseChanged();
            _workspace.RebuildActiveGraph();
            Refresh();

            if (report.Success)
            {
                _dialogService.ShowToast(
                    "MS SQL Import Complete",
                    $"Validated {report.TotalValidRecords:N0} records ({report.TotalDuplicateRecords:N0} duplicates skipped, {report.TotalInvalidRecords} invalid).",
                    NotificationKind.Success);
            }
            else
            {
                _dialogService.ShowToast("Import Completed with Errors", string.Join("; ", report.Errors), NotificationKind.Error);
            }
        }
        finally
        {
            IsImporting = false;
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private void Refresh()
    {
        int cities = _workspace.Cities.GetCount();
        int branches = _workspace.Branches.GetCount();
        int customers = _workspace.Customers.GetCount();
        long bb = _workspace.Distances.GetBranchDistanceCount();
        long bc = _workspace.Distances.GetBranchCustomerDistanceCount();
        long cc = _workspace.Distances.GetCustomerDistanceCount();

        DbSummaryText = $"Cities: {cities}  |  Branches: {branches}  |  Customers: {customers:N0}  |  " +
                        $"BranchDistances: {bb:N0}  |  BranchCustomerDistances: {bc:N0}  |  CustomerDistances: {cc:N0}";

        ReadmeMetadata.Clear();
        foreach (var kv in _workspace.Distribution.GetDatasetMetadata())
            ReadmeMetadata.Add(new MetadataEntryRow { Key = kv.Key, Value = kv.Value });

        ImportHistory.Clear();
        foreach (var h in _workspace.Distribution.GetImportHistory().Take(50))
            ImportHistory.Add(h);
    }
}
