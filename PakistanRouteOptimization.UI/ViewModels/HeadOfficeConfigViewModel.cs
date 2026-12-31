using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class HeadOfficeConfigViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private string _hoName = string.Empty;
    private string _hoCityHub = string.Empty;
    private string _hoLatText = string.Empty;
    private string _hoLonText = string.Empty;
    private string _hoNotes = string.Empty;
    private bool _isConfigured;

    private Branch? _selectedBranch;
    private string _connectionDistanceText = string.Empty;
    private string _connectionSourceText = "User Entry";

    public override AppScreen ScreenId => AppScreen.HeadOfficeConfiguration;
    public override string PageTitle => "Head Office Configuration";
    public override string Breadcrumb => "Home / System / Head Office Config";
    public override string Subtitle => "Configure H.O. profile and valid branch distances (never invented automatically)";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<Branch> BranchOptions { get; } = new();
    public ObservableCollection<HeadOfficeConnection> Connections { get; } = new();

    public string HoName { get => _hoName; set => SetProperty(ref _hoName, value); }
    public string HoCityHub { get => _hoCityHub; set => SetProperty(ref _hoCityHub, value); }
    public string HoLatText { get => _hoLatText; set => SetProperty(ref _hoLatText, value); }
    public string HoLonText { get => _hoLonText; set => SetProperty(ref _hoLonText, value); }
    public string HoNotes { get => _hoNotes; set => SetProperty(ref _hoNotes, value); }
    public bool IsConfigured { get => _isConfigured; set => SetProperty(ref _isConfigured, value); }

    public Branch? SelectedBranch { get => _selectedBranch; set => SetProperty(ref _selectedBranch, value); }
    public string ConnectionDistanceText { get => _connectionDistanceText; set => SetProperty(ref _connectionDistanceText, value); }
    public string ConnectionSourceText { get => _connectionSourceText; set => SetProperty(ref _connectionSourceText, value); }

    public ICommand SaveProfileCommand { get; }
    public ICommand AddOrUpdateConnectionCommand { get; }
    public ICommand DeleteConnectionCommand { get; }

    public HeadOfficeConfigViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;

        SaveProfileCommand = new RelayCommand(SaveProfile);
        AddOrUpdateConnectionCommand = new RelayCommand(AddOrUpdateConnection);
        DeleteConnectionCommand = new RelayCommand(p =>
        {
            if (p is HeadOfficeConnection conn)
            {
                _workspace.Distances.DeleteHeadOfficeConnection(conn.HeadOfficeId, conn.BranchId);
                _workspace.NotifyDatabaseChanged();
                Reload();
                _dialogService.ShowToast("H.O. Connection Deleted", $"Removed connection to {conn.BranchId}.", NotificationKind.Warning);
            }
        });

        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        var profile = _workspace.Distances.GetHeadOfficeProfile();
        HoName = profile.Name;
        HoCityHub = profile.CityHub;
        HoLatText = profile.Latitude?.ToString("0.####") ?? string.Empty;
        HoLonText = profile.Longitude?.ToString("0.####") ?? string.Empty;
        HoNotes = profile.Notes;
        IsConfigured = profile.IsConfigured;

        CityHubOptions.Clear();
        foreach (var c in _workspace.Cities.GetAll()) CityHubOptions.Add(c.CityHub);

        BranchOptions.Clear();
        foreach (var b in _workspace.Branches.GetAll()) BranchOptions.Add(b);
        SelectedBranch ??= BranchOptions.FirstOrDefault();

        Connections.Clear();
        foreach (var hc in _workspace.Distances.GetHeadOfficeConnections(profile.HeadOfficeId))
            Connections.Add(hc);
    }

    private void SaveProfile()
    {
        if (string.IsNullOrWhiteSpace(HoName))
        {
            _dialogService.ShowToast("Validation Error", "Head Office Name cannot be empty.", NotificationKind.Error);
            return;
        }

        double? lat = double.TryParse(HoLatText, out double la) ? la : null;
        double? lon = double.TryParse(HoLonText, out double lo) ? lo : null;

        _workspace.Distances.SaveHeadOfficeProfile(new HeadOfficeProfile
        {
            HeadOfficeId = "HO-001",
            Name = HoName.Trim(),
            CityHub = HoCityHub?.Trim() ?? string.Empty,
            Latitude = lat,
            Longitude = lon,
            IsConfigured = true,
            Notes = HoNotes?.Trim() ?? string.Empty
        });

        _workspace.NotifyDatabaseChanged();
        Reload();
        _dialogService.ShowToast("Head Office Saved", "H.O. profile saved to MS SQL PakistanDistribution.", NotificationKind.Success);
    }

    private void AddOrUpdateConnection()
    {
        if (SelectedBranch is null)
        {
            _dialogService.ShowToast("Select Branch", "Choose a target branch first.", NotificationKind.Warning);
            return;
        }
        if (!double.TryParse(ConnectionDistanceText, out double km) || km < 0)
        {
            _dialogService.ShowToast("Invalid Distance", "Enter a valid non-negative estimated distance in km.", NotificationKind.Error);
            return;
        }

        // Ensure H.O. profile is marked configured when an authorized connection is added
        var profile = _workspace.Distances.GetHeadOfficeProfile();
        if (!profile.IsConfigured)
        {
            profile.IsConfigured = true;
            profile.Name = string.IsNullOrWhiteSpace(HoName) ? "Head Office" : HoName.Trim();
            profile.CityHub = HoCityHub?.Trim() ?? string.Empty;
            _workspace.Distances.SaveHeadOfficeProfile(profile);
        }

        _workspace.Distances.UpsertHeadOfficeConnection(new HeadOfficeConnection
        {
            HeadOfficeId = "HO-001",
            BranchId = SelectedBranch.BranchId,
            DistanceKm = km,
            ConnectionStatus = "Configured",
            DistanceSource = string.IsNullOrWhiteSpace(ConnectionSourceText) ? "User Entry" : ConnectionSourceText.Trim()
        });

        ConnectionDistanceText = string.Empty;
        _workspace.NotifyDatabaseChanged();
        Reload();
        _dialogService.ShowToast("H.O. Connection Saved", $"HO-001 ↔ {SelectedBranch.BranchId} ({km:N3} km) saved in MS SQL.", NotificationKind.Success);
    }
}
