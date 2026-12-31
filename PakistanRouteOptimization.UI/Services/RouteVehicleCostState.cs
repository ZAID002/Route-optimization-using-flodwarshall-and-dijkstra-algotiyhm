using System.Collections.ObjectModel;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.Services;

/// <summary>
/// Shared reactive Cargo Volume -> Vehicle Suggestion -> Fuel & Cost calculator
/// used across both H.O. Route Planner and Full Supply Tour.
/// </summary>
public sealed class RouteVehicleCostState : ObservableObject
{
    private readonly AppWorkspaceService _workspace;
    private bool _isUpdatingSelection;
    private double _lastRouteDistanceKm;

    private string _cargoVolumeText = string.Empty;
    private Vehicle? _selectedVehicle;
    private string _recommendationText = "Enter Cargo Vol (m³) to auto-suggest a configured vehicle";
    private string _fuelCostSummaryText = "Run route & configure vehicle/fuel rates in Vehicle Mgmt to see PKR cost.";

    public ObservableCollection<Vehicle> AvailableVehicles { get; } = new();

    public string CargoVolumeText
    {
        get => _cargoVolumeText;
        set
        {
            if (SetProperty(ref _cargoVolumeText, value))
                UpdateForDistance(_lastRouteDistanceKm, autoPickBestFit: true);
        }
    }

    public Vehicle? SelectedVehicle
    {
        get => _selectedVehicle;
        set
        {
            if (SetProperty(ref _selectedVehicle, value) && !_isUpdatingSelection)
                UpdateForDistance(_lastRouteDistanceKm, autoPickBestFit: false);
        }
    }

    public string RecommendationText { get => _recommendationText; set => SetProperty(ref _recommendationText, value); }
    public string FuelCostSummaryText { get => _fuelCostSummaryText; set => SetProperty(ref _fuelCostSummaryText, value); }

    public RouteVehicleCostState(AppWorkspaceService workspace)
    {
        _workspace = workspace;
        RefreshFleet(autoPickBestFit: true);
    }

    public void RefreshFleet(bool autoPickBestFit = true)
    {
        string? prevId = SelectedVehicle?.VehicleId;
        var available = _workspace.Distribution.GetVehicles()
            .Where(v => string.Equals(v.AvailabilityStatus, "Available", StringComparison.OrdinalIgnoreCase))
            .ToList();

        _isUpdatingSelection = true;
        try
        {
            AvailableVehicles.Clear();
            foreach (var v in available)
                AvailableVehicles.Add(v);

            if (prevId is not null)
                SelectedVehicle = AvailableVehicles.FirstOrDefault(v => string.Equals(v.VehicleId, prevId, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _isUpdatingSelection = false;
        }

        UpdateForDistance(_lastRouteDistanceKm, autoPickBestFit: autoPickBestFit || SelectedVehicle is null);
    }

    public void UpdateForDistance(double distanceKm, bool autoPickBestFit = true)
    {
        _lastRouteDistanceKm = distanceKm;
        string? manualId = autoPickBestFit ? null : SelectedVehicle?.VehicleId;

        var est = _workspace.EvaluateRouteVehicleCost(distanceKm, CargoVolumeText, manualId);

        if (autoPickBestFit && est.RecommendedVehicle is not null)
        {
            _isUpdatingSelection = true;
            try
            {
                SelectedVehicle = AvailableVehicles.FirstOrDefault(v =>
                    string.Equals(v.VehicleId, est.RecommendedVehicle.VehicleId, StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                _isUpdatingSelection = false;
            }
        }

        RecommendationText = est.RecommendationReason;
        FuelCostSummaryText = est.CostSummaryLine;
    }
}
