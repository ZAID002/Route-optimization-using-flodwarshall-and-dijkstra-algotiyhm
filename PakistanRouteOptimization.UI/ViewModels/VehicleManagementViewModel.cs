using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class VehicleManagementViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private string _vehicleId = string.Empty;
    private string _vehicleName = string.Empty;
    private string _vehicleType = "Van";
    private string _mileageText = string.Empty;
    private string _fuelCapText = string.Empty;
    private string _maxWeightText = string.Empty;
    private string _maxVolumeText = string.Empty;
    private string _fuelType = "Diesel";
    private string _availability = "Available";
    private string _notes = string.Empty;
    private string _dieselPriceText = string.Empty;
    private string _petrolPriceText = string.Empty;
    private string _cngPriceText = string.Empty;

    public override AppScreen ScreenId => AppScreen.VehicleManagement;
    public override string PageTitle => "Vehicle / Van Management";
    public override string Breadcrumb => "Home / Distribution / Vehicle Management";
    public override string Subtitle => "Configure vans/vehicles in MS SQL (no invented mileage or capacities)";

    public ObservableCollection<string> VehicleTypeChoices { get; } = new() { "Van", "Pickup", "Loader Rickshaw", "Bike", "Truck" };
    public ObservableCollection<string> FuelTypeChoices { get; } = new() { "Diesel", "Petrol", "CNG / Hybrid" };
    public ObservableCollection<string> AvailabilityChoices { get; } = new() { "Available", "Unavailable", "Maintenance" };
    public ObservableCollection<Vehicle> Vehicles { get; } = new();

    public string VehicleId { get => _vehicleId; set => SetProperty(ref _vehicleId, value); }
    public string VehicleName { get => _vehicleName; set => SetProperty(ref _vehicleName, value); }
    public string VehicleType { get => _vehicleType; set => SetProperty(ref _vehicleType, value); }
    public string MileageText { get => _mileageText; set => SetProperty(ref _mileageText, value); }
    public string FuelCapText { get => _fuelCapText; set => SetProperty(ref _fuelCapText, value); }
    public string MaxWeightText { get => _maxWeightText; set => SetProperty(ref _maxWeightText, value); }
    public string MaxVolumeText { get => _maxVolumeText; set => SetProperty(ref _maxVolumeText, value); }
    public string FuelType { get => _fuelType; set => SetProperty(ref _fuelType, value); }
    public string Availability { get => _availability; set => SetProperty(ref _availability, value); }
    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }
    public string DieselPriceText { get => _dieselPriceText; set => SetProperty(ref _dieselPriceText, value); }
    public string PetrolPriceText { get => _petrolPriceText; set => SetProperty(ref _petrolPriceText, value); }
    public string CngPriceText { get => _cngPriceText; set => SetProperty(ref _cngPriceText, value); }

    public ICommand SaveVehicleCommand { get; }
    public ICommand SaveFuelRatesCommand { get; }
    public ICommand ToggleAvailabilityCommand { get; }
    public ICommand LoadForEditCommand { get; }
    public ICommand DeleteVehicleCommand { get; }

    public VehicleManagementViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;

        SaveVehicleCommand = new RelayCommand(SaveVehicle);
        SaveFuelRatesCommand = new RelayCommand(SaveFuelRates);
        DeleteVehicleCommand = new RelayCommand(p =>
        {
            if (p is Vehicle v)
            {
                _workspace.Distribution.DeleteVehicle(v.VehicleId);
                _workspace.NotifyDatabaseChanged();
                Reload();
                _dialogService.ShowToast("Vehicle Deleted", $"Removed {v.VehicleId} from MS SQL fleet.", NotificationKind.Warning);
            }
        });
        ToggleAvailabilityCommand = new RelayCommand(p =>
        {
            if (p is Vehicle v)
            {
                v.AvailabilityStatus = v.AvailabilityStatus == "Available" ? "Unavailable" : "Available";
                _workspace.Distribution.UpsertVehicle(v);
                _workspace.NotifyDatabaseChanged();
                Reload();
                _dialogService.ShowToast("Availability Updated", $"{v.VehicleId} is now {v.AvailabilityStatus}.", NotificationKind.Info);
            }
        });
        LoadForEditCommand = new RelayCommand(p =>
        {
            if (p is Vehicle v)
            {
                VehicleId = v.VehicleId;
                VehicleName = v.VehicleName;
                VehicleType = v.VehicleType;
                MileageText = v.MileageKmPerLitre?.ToString("0.##") ?? string.Empty;
                FuelCapText = v.FuelCapacityLitres?.ToString("0.##") ?? string.Empty;
                MaxWeightText = v.MaxWeightKg?.ToString("0.##") ?? string.Empty;
                MaxVolumeText = v.MaxVolumeM3?.ToString("0.##") ?? string.Empty;
                FuelType = string.IsNullOrWhiteSpace(v.FuelType) ? "Diesel" : v.FuelType;
                Availability = v.AvailabilityStatus;
                Notes = v.Notes;
            }
        });

        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        Vehicles.Clear();
        foreach (var v in _workspace.Distribution.GetVehicles())
            Vehicles.Add(v);

        var prices = _workspace.Distribution.GetFuelPricesPkr();
        DieselPriceText = prices.TryGetValue("Diesel", out double d) ? d.ToString("0.##") : string.Empty;
        PetrolPriceText = prices.TryGetValue("Petrol", out double p) ? p.ToString("0.##") : string.Empty;
        CngPriceText = prices.TryGetValue("CNG / Hybrid", out double c) ? c.ToString("0.##") : string.Empty;
    }

    private void SaveFuelRates()
    {
        double? diesel = ParseOptionalPositive(DieselPriceText, "Diesel PKR/L", out bool okD);
        double? petrol = ParseOptionalPositive(PetrolPriceText, "Petrol PKR/L", out bool okP);
        double? cng = ParseOptionalPositive(CngPriceText, "CNG / Hybrid PKR/L", out bool okC);
        if (!okD || !okP || !okC) return;

        _workspace.Distribution.SaveFuelPricesPkr(diesel, petrol, cng);
        _workspace.NotifyDatabaseChanged();
        _dialogService.ShowToast("Fuel Rates Saved", "PKR/L rates saved to MS SQL PakistanDistribution and active in Route Planners.", NotificationKind.Success);
    }

    private void SaveVehicle()
    {
        if (string.IsNullOrWhiteSpace(VehicleId) || string.IsNullOrWhiteSpace(VehicleName))
        {
            _dialogService.ShowToast("Required Fields", "Enter Vehicle ID and Vehicle Name.", NotificationKind.Warning);
            return;
        }

        double? mileage = ParseOptionalPositive(MileageText, "Mileage (km/L)", out bool ok1);
        double? fuelCap = ParseOptionalPositive(FuelCapText, "Fuel Capacity (L)", out bool ok2);
        double? maxW = ParseOptionalPositive(MaxWeightText, "Max Weight (kg)", out bool ok3);
        double? maxV = ParseOptionalPositive(MaxVolumeText, "Max Volume (m³)", out bool ok4);
        if (!ok1 || !ok2 || !ok3 || !ok4) return;

        _workspace.Distribution.UpsertVehicle(new Vehicle
        {
            VehicleId = VehicleId.Trim(),
            VehicleName = VehicleName.Trim(),
            VehicleType = VehicleType,
            MileageKmPerLitre = mileage,
            FuelCapacityLitres = fuelCap,
            MaxWeightKg = maxW,
            MaxVolumeM3 = maxV,
            FuelType = FuelType,
            AvailabilityStatus = Availability,
            Notes = Notes?.Trim() ?? string.Empty
        });

        VehicleId = string.Empty;
        VehicleName = string.Empty;
        MileageText = string.Empty;
        FuelCapText = string.Empty;
        MaxWeightText = string.Empty;
        MaxVolumeText = string.Empty;
        Notes = string.Empty;

        _workspace.NotifyDatabaseChanged();
        Reload();
        _dialogService.ShowToast("Vehicle Saved", "Vehicle configuration saved to MS SQL PakistanDistribution.", NotificationKind.Success);
    }

    private double? ParseOptionalPositive(string raw, string label, out bool ok)
    {
        if (string.IsNullOrWhiteSpace(raw)) { ok = true; return null; }
        if (double.TryParse(raw, out double val) && val > 0) { ok = true; return val; }
        _dialogService.ShowToast("Invalid Value", $"{label} must be blank or greater than 0.", NotificationKind.Error);
        ok = false;
        return null;
    }
}
