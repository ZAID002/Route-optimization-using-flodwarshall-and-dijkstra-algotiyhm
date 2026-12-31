using System.IO;
using System.Windows.Input;
using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private string _serverName = string.Empty;
    private string _databaseName = string.Empty;
    private int _floydMaxVertices;
    private string _backupStatus = "Connected to MS SQL Server";

    public override AppScreen ScreenId => AppScreen.Settings;
    public override string PageTitle => "Settings";
    public override string Breadcrumb => "Home / System / Settings";
    public override string Subtitle => "MS SQL Server connection, algorithm safety limits, and .bak backup";

    public string DatabasePath => _workspace.DbContext.DatabasePath;

    public string ServerName { get => _serverName; set => SetProperty(ref _serverName, value); }
    public string DatabaseName { get => _databaseName; set => SetProperty(ref _databaseName, value); }

    public int FloydMaxVertices
    {
        get => _floydMaxVertices;
        set => SetProperty(ref _floydMaxVertices, Math.Clamp(value, 10, 300));
    }

    public string BackupStatus { get => _backupStatus; set => SetProperty(ref _backupStatus, value); }

    public ICommand SaveSettingsCommand { get; }
    public ICommand TestAndConnectCommand { get; }
    public ICommand BackupDatabaseCommand { get; }
    public ICommand ReinitializeSchemaCommand { get; }

    public SettingsViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;

        SaveSettingsCommand = new RelayCommand(Save);
        TestAndConnectCommand = new RelayCommand(TestAndConnect);
        BackupDatabaseCommand = new RelayCommand(BackupDatabase);
        ReinitializeSchemaCommand = new RelayCommand(ReinitializeSchema);

        Load();
    }

    public override void OnNavigatedTo() => Load();

    private void Load()
    {
        ServerName = _workspace.DbContext.ServerName;
        DatabaseName = _workspace.DbContext.DatabaseName;
        OnPropertyChanged(nameof(DatabasePath));
        FloydMaxVertices = _workspace.GetFloydWarshallMaxVertices();
        BackupStatus = $"Connected to {DatabasePath}";
    }

    private void Save()
    {
        _workspace.Distribution.SaveSetting("FloydWarshallMaxVertices", FloydMaxVertices.ToString());
        _dialogService.ShowToast("Settings Saved", $"Floyd-Warshall safety limit set to {FloydMaxVertices} vertices in MS SQL.", NotificationKind.Success);
    }

    private void TestAndConnect()
    {
        if (string.IsNullOrWhiteSpace(ServerName) || string.IsNullOrWhiteSpace(DatabaseName))
        {
            _dialogService.ShowToast("Required Fields", "Enter SQL Server instance and Database Name.", NotificationKind.Warning);
            return;
        }

        try
        {
            var probe = new DatabaseContext(ServerName.Trim(), DatabaseName.Trim());
            if (!probe.CanConnect(out string? err))
            {
                _dialogService.ShowToast("Connection Failed", err ?? "Could not reach SQL Server.", NotificationKind.Error);
                return;
            }

            _workspace.ConnectTo(ServerName.Trim(), DatabaseName.Trim(), persistConfig: true);
            Load();
            _dialogService.ShowToast("MS SQL Connected", $"Connected to {DatabasePath}.", NotificationKind.Success);
        }
        catch (Exception ex)
        {
            _dialogService.ShowToast("Connection Failed", ex.Message, NotificationKind.Error);
        }
    }

    private void BackupDatabase()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "SQL Server Backup (*.bak)|*.bak",
            FileName = $"{_workspace.DbContext.DatabaseName}_{DateTime.Now:yyyyMMdd_HHmm}.bak"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            _workspace.Distribution.BackupToFile(dlg.FileName);
            BackupStatus = $"Backup saved to {dlg.FileName}";
            _dialogService.ShowToast("MS SQL Backup Complete", $"Saved {Path.GetFileName(dlg.FileName)}.", NotificationKind.Success);
        }
        catch (Exception ex)
        {
            _dialogService.ShowToast("Backup Failed",
                $"Ensure SQL Server service account has write access to target folder (e.g. C:\\Temp or SQL Backup folder).\n{ex.Message}",
                NotificationKind.Error);
        }
    }

    private void ReinitializeSchema()
    {
        try
        {
            _workspace.DbInitializer.Initialize();
            _workspace.NotifyDatabaseChanged();
            BackupStatus = $"Schema verified on {DatabasePath}";
            _dialogService.ShowToast("Schema Verified", "All MS SQL tables, constraints, and indexes are ready.", NotificationKind.Success);
        }
        catch (Exception ex)
        {
            _dialogService.ShowToast("Schema Error", ex.Message, NotificationKind.Error);
        }
    }
}
