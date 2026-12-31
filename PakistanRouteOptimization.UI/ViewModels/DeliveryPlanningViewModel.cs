using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class SelectableBookingRow : ObservableObject
{
    private bool _isSelected;
    public Booking Booking { get; init; } = null!;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class DeliveryPlanningViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private Branch? _selectedSourceBranch;
    private Vehicle? _selectedVehicle;
    private DeliveryPlan? _latestPlan;
    private string _fuelNote = "Configure vehicle mileage in Vehicle Management to compute estimated fuel consumption.";

    public override AppScreen ScreenId => AppScreen.DeliveryPlanning;
    public override string PageTitle => "Delivery Planning";
    public override string Breadcrumb => "Home / Distribution / Delivery Planning";
    public override string Subtitle => "Assign bookings to branches and configured vans (distinct from shortest-path calculation)";

    public ObservableCollection<Branch> SourceBranches { get; } = new();
    public ObservableCollection<Vehicle> AvailableVehicles { get; } = new();
    public ObservableCollection<SelectableBookingRow> PendingBookings { get; } = new();
    public ObservableCollection<DeliveryPlan> SavedPlans { get; } = new();

    public Branch? SelectedSourceBranch { get => _selectedSourceBranch; set => SetProperty(ref _selectedSourceBranch, value); }
    public Vehicle? SelectedVehicle { get => _selectedVehicle; set => SetProperty(ref _selectedVehicle, value); }
    public DeliveryPlan? LatestPlan { get => _latestPlan; set => SetProperty(ref _latestPlan, value); }
    public string FuelNote { get => _fuelNote; set => SetProperty(ref _fuelNote, value); }

    public ICommand CreatePlanCommand { get; }

    public DeliveryPlanningViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;
        CreatePlanCommand = new RelayCommand(CreatePlan);

        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        SourceBranches.Clear();
        foreach (var b in _workspace.Branches.GetAll()) SourceBranches.Add(b);
        SelectedSourceBranch ??= SourceBranches.FirstOrDefault();

        AvailableVehicles.Clear();
        foreach (var v in _workspace.Distribution.GetVehicles().Where(v => v.AvailabilityStatus == "Available"))
            AvailableVehicles.Add(v);
        SelectedVehicle = AvailableVehicles.FirstOrDefault();

        PendingBookings.Clear();
        foreach (var b in _workspace.Distribution.GetBookings().Where(b => b.Status != "Cancelled"))
            PendingBookings.Add(new SelectableBookingRow { Booking = b, IsSelected = b.Status == "Pending" });

        SavedPlans.Clear();
        foreach (var p in _workspace.Distribution.GetDeliveryPlans())
            SavedPlans.Add(p);
    }

    private void CreatePlan()
    {
        if (SelectedSourceBranch is null)
        {
            _dialogService.ShowToast("Select Source Branch", "Import branches and choose a source branch.", NotificationKind.Warning);
            return;
        }
        var picked = PendingBookings.Where(x => x.IsSelected).Select(x => x.Booking).ToList();
        if (picked.Count == 0)
        {
            _dialogService.ShowToast("No Bookings Selected", "Select at least one booking in Booking Management or above.", NotificationKind.Warning);
            return;
        }

        string planId = $"PLAN-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var plan = _workspace.DeliveryPlanning.BuildAndSavePlan(planId, SelectedSourceBranch.BranchId, picked, SelectedVehicle);
        LatestPlan = plan;

        FuelNote = plan.EstimatedFuelLitres.HasValue
            ? $"Estimated Fuel: {plan.EstimatedFuelLitres.Value:N2} L (using configured mileage {plan.ConfiguredMileage:N1} km/L on Haversine × 1.25 distance)."
            : "Mileage not configured on selected vehicle — fuel consumption left uncomputed (not invented).";

        foreach (var b in picked)
        {
            b.Status = "Planned";
            _workspace.Distribution.UpsertBooking(b);
        }

        _workspace.NotifyDatabaseChanged();
        Reload();
        _dialogService.ShowToast("Delivery Plan Saved", $"Saved {plan.PlanId}: {plan.TotalEstimatedKm:N2} km across {plan.Stops.Count} stops.", NotificationKind.Success);
    }
}
