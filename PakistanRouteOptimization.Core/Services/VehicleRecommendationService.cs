using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.Services;

public sealed class VehicleCostEstimate
{
    public bool HasFleetVehicles { get; init; }
    public Vehicle? RecommendedVehicle { get; init; }
    public Vehicle? SelectedVehicle { get; init; }
    public double RouteDistanceKm { get; init; }
    public double? RequestedVolumeM3 { get; init; }
    public bool FitsInSingleVehicle { get; init; }
    public int TripsRequired { get; init; } = 1;
    public double? FuelNeededLitres { get; init; }
    public double? FuelPricePkrPerLitre { get; init; }
    public double? EstimatedFuelCostPkr { get; init; }
    public string TankNote { get; init; } = string.Empty;
    public string RecommendationReason { get; init; } = string.Empty;
    public string CostSummaryLine { get; init; } = string.Empty;
}

/// <summary>
/// Recommends the best-fit available vehicle by Cargo Volume (m³) and computes fuel consumption
/// and estimated fuel cost (PKR) from SQLite-configured vehicle mileage and user-entered fuel rates.
/// Never invents hardcoded mileage, capacity, or fuel prices.
/// </summary>
public sealed class VehicleRecommendationService
{
    public VehicleCostEstimate RecommendAndEstimate(
        double routeDistanceKm,
        double? requestedVolumeM3,
        IReadOnlyList<Vehicle> fleet,
        IReadOnlyDictionary<string, double> fuelPricesPkrPerLitre,
        string? manualVehicleId = null)
    {
        var available = fleet
            .Where(v => string.Equals(v.AvailabilityStatus, "Available", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (available.Count == 0)
        {
            return new VehicleCostEstimate
            {
                HasFleetVehicles = false,
                RouteDistanceKm = routeDistanceKm,
                RequestedVolumeM3 = requestedVolumeM3,
                FitsInSingleVehicle = false,
                RecommendationReason = "No 'Available' vehicles in fleet.",
                CostSummaryLine = "Add a vehicle with Mileage (km/L), Max Vol (m³) & Fuel Price in Vehicle Management to compute cost."
            };
        }

        // Determine best-fit recommended vehicle
        Vehicle recommended;
        bool fitsSingle = true;
        int trips = 1;
        string reason;

        if (requestedVolumeM3 is > 0)
        {
            double reqVol = requestedVolumeM3.Value;
            var fitting = available
                .Where(v => v.MaxVolumeM3.HasValue && v.MaxVolumeM3.Value >= reqVol)
                .OrderBy(v => v.MaxVolumeM3!.Value) // tightest capacity fit first to avoid wasting a truck on small cargo
                .ThenBy(v => ComputeEstimatedCostForSort(routeDistanceKm, v, fuelPricesPkrPerLitre))
                .ThenByDescending(v => v.MileageKmPerLitre ?? 0)
                .ToList();

            if (fitting.Count > 0)
            {
                recommended = fitting[0];
                reason = $"Suggested for {reqVol:0.##} m³: {recommended.VehicleId} ({recommended.MaxVolumeM3:0.##} m³ cap)";
            }
            else
            {
                // Pick largest capacity vehicle and inform user how many trips/vehicles are needed
                var withVol = available.Where(v => v.MaxVolumeM3 is > 0).OrderByDescending(v => v.MaxVolumeM3!.Value).ToList();
                if (withVol.Count > 0)
                {
                    recommended = withVol[0];
                    fitsSingle = false;
                    trips = (int)Math.Ceiling(reqVol / recommended.MaxVolumeM3!.Value);
                    reason = $"Cargo {reqVol:0.##} m³ > max single capacity ({recommended.MaxVolumeM3:0.##} m³) — needs {trips} trips with {recommended.VehicleId}";
                }
                else
                {
                    recommended = available.OrderByDescending(v => v.MileageKmPerLitre ?? 0).First();
                    fitsSingle = false;
                    reason = $"No vehicle has Max Vol (m³) configured; defaulted to {recommended.VehicleId}.";
                }
            }
        }
        else
        {
            recommended = available
                .OrderBy(v => ComputeEstimatedCostForSort(routeDistanceKm, v, fuelPricesPkrPerLitre))
                .ThenByDescending(v => v.MileageKmPerLitre ?? 0)
                .First();
            reason = $"Most efficient available: {recommended.VehicleId} (enter cargo m³ to match capacity)";
        }

        Vehicle selected = (!string.IsNullOrWhiteSpace(manualVehicleId)
            ? available.FirstOrDefault(v => string.Equals(v.VehicleId, manualVehicleId, StringComparison.OrdinalIgnoreCase))
            : null) ?? recommended;

        if (requestedVolumeM3 is > 0 && !string.Equals(selected.VehicleId, recommended.VehicleId, StringComparison.OrdinalIgnoreCase))
        {
            if (selected.MaxVolumeM3 is > 0)
            {
                fitsSingle = selected.MaxVolumeM3.Value >= requestedVolumeM3.Value;
                trips = fitsSingle ? 1 : (int)Math.Ceiling(requestedVolumeM3.Value / selected.MaxVolumeM3.Value);
            }
        }

        double? litres = (routeDistanceKm > 0 && selected.MileageKmPerLitre is > 0)
            ? Math.Round(routeDistanceKm / selected.MileageKmPerLitre.Value, 2)
            : null;

        double? pricePerLitre = (!string.IsNullOrWhiteSpace(selected.FuelType) &&
                                 fuelPricesPkrPerLitre.TryGetValue(selected.FuelType, out double p) && p > 0)
            ? p
            : null;

        double? costPkr = (litres.HasValue && pricePerLitre.HasValue)
            ? Math.Round(litres.Value * pricePerLitre.Value, 2)
            : null;

        string tankNote = string.Empty;
        if (litres.HasValue && selected.FuelCapacityLitres is > 0)
        {
            tankNote = litres.Value <= selected.FuelCapacityLitres.Value
                ? $"1 tank OK ({selected.FuelCapacityLitres:0.#} L)"
                : $"Refuel needed ({Math.Ceiling(litres.Value / selected.FuelCapacityLitres.Value)}× {selected.FuelCapacityLitres:0.#} L tank)";
        }

        string fuelPart = litres.HasValue
            ? $"Fuel: {litres.Value:N2} L ({selected.FuelType})"
            : $"Mileage not set on {selected.VehicleId}";

        string costPart = costPkr.HasValue
            ? $"Est. Cost: PKR {costPkr.Value:N0} (@ {pricePerLitre!.Value:N0}/L)"
            : (litres.HasValue ? $"Set {selected.FuelType} PKR/L in Vehicle Mgmt for cost" : "Set mileage & PKR/L for cost");

        string capacityTag = selected.MaxVolumeM3 is > 0
            ? (requestedVolumeM3 is > 0
                ? (fitsSingle ? $"Fits {requestedVolumeM3:0.##}/{selected.MaxVolumeM3:0.##} m³" : $"Over cap ({trips} trips)")
                : $"Cap {selected.MaxVolumeM3:0.##} m³")
            : "No m³ cap";

        string summary = routeDistanceKm <= 0
            ? $"{reason}"
            : $"{selected.VehicleId} ({capacityTag})  |  {fuelPart}  |  {costPart}" +
              (string.IsNullOrEmpty(tankNote) ? string.Empty : $"  |  {tankNote}");

        return new VehicleCostEstimate
        {
            HasFleetVehicles = true,
            RecommendedVehicle = recommended,
            SelectedVehicle = selected,
            RouteDistanceKm = routeDistanceKm,
            RequestedVolumeM3 = requestedVolumeM3,
            FitsInSingleVehicle = fitsSingle,
            TripsRequired = trips,
            FuelNeededLitres = litres,
            FuelPricePkrPerLitre = pricePerLitre,
            EstimatedFuelCostPkr = costPkr,
            TankNote = tankNote,
            RecommendationReason = reason,
            CostSummaryLine = summary
        };
    }

    private static double ComputeEstimatedCostForSort(
        double distanceKm,
        Vehicle vehicle,
        IReadOnlyDictionary<string, double> fuelPrices)
    {
        if (vehicle.MileageKmPerLitre is not > 0) return double.MaxValue;
        double litres = Math.Max(1.0, distanceKm) / vehicle.MileageKmPerLitre.Value;
        if (!string.IsNullOrWhiteSpace(vehicle.FuelType) &&
            fuelPrices.TryGetValue(vehicle.FuelType, out double p) && p > 0)
            return litres * p;
        return litres * 1000.0; // fallback ranking by litres when rates not entered yet
    }
}
