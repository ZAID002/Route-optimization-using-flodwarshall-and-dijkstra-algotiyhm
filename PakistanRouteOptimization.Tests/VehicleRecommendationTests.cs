using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.Core.Services;

namespace PakistanRouteOptimization.Tests;

public sealed class VehicleRecommendationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public VehicleRecommendationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PakVehTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = $"PakVehTest_{Guid.NewGuid():N}";
    }

    public void Dispose()
    {
        try { new DatabaseContext(_dbPath).DropDatabaseIfExists(); } catch { }
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void RecommendAndEstimate_PicksSmallestFittingVehicleByVolume_AndComputesFuelCost()
    {
        var fleet = new List<Vehicle>
        {
            new() { VehicleId = "BIKE-1", VehicleName = "Bike", VehicleType = "Bike", FuelType = "Petrol", MileageKmPerLitre = 45, FuelCapacityLitres = 12, MaxVolumeM3 = 0.5, AvailabilityStatus = "Available" },
            new() { VehicleId = "VAN-1", VehicleName = "Van", VehicleType = "Van", FuelType = "Diesel", MileageKmPerLitre = 10, FuelCapacityLitres = 55, MaxVolumeM3 = 6.0, AvailabilityStatus = "Available" },
            new() { VehicleId = "TRK-1", VehicleName = "Truck", VehicleType = "Truck", FuelType = "Diesel", MileageKmPerLitre = 5, FuelCapacityLitres = 120, MaxVolumeM3 = 18.0, AvailabilityStatus = "Available" },
            new() { VehicleId = "VAN-OFF", VehicleName = "In Maint", VehicleType = "Van", FuelType = "Diesel", MileageKmPerLitre = 20, FuelCapacityLitres = 50, MaxVolumeM3 = 5.0, AvailabilityStatus = "Maintenance" }
        };
        var fuelPrices = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["Petrol"] = 260.0,
            ["Diesel"] = 280.0
        };

        var advisor = new VehicleRecommendationService();

        // 4.5 m³ cargo over 120 km -> VAN-1 (6.0 m³ tightest fit), NOT VAN-OFF (Maintenance) and NOT TRK-1 (oversized)
        var est = advisor.RecommendAndEstimate(120.0, 4.5, fleet, fuelPrices);
        Assert.True(est.HasFleetVehicles);
        Assert.True(est.FitsInSingleVehicle);
        Assert.Equal("VAN-1", est.RecommendedVehicle!.VehicleId);
        Assert.Equal(12.0, est.FuelNeededLitres); // 120 / 10 = 12 L
        Assert.Equal(3360.0, est.EstimatedFuelCostPkr); // 12 * 280 = 3360 PKR

        // 25.0 m³ cargo -> exceeds largest 18 m³ TRK-1, so recommends TRK-1 with TripsRequired = 2
        var overEst = advisor.RecommendAndEstimate(100.0, 25.0, fleet, fuelPrices);
        Assert.False(overEst.FitsInSingleVehicle);
        Assert.Equal("TRK-1", overEst.RecommendedVehicle!.VehicleId);
        Assert.Equal(2, overEst.TripsRequired);
    }

    [Fact]
    public void FuelPrices_AndVehicleDelete_PersistInSqlite()
    {
        var ctx = new DatabaseContext(_dbPath);
        new DatabaseInitializer(ctx).Initialize();
        var repo = new DistributionRepository(ctx);

        repo.UpsertVehicle(new Vehicle
        {
            VehicleId = "V-01", VehicleName = "Loader", VehicleType = "Pickup",
            FuelType = "Petrol", MileageKmPerLitre = 12, FuelCapacityLitres = 40, MaxVolumeM3 = 3.2
        });
        repo.SaveFuelPricesPkr(275.5, 262.0, null);

        var loadedPrices = repo.GetFuelPricesPkr();
        Assert.Equal(275.5, loadedPrices["Diesel"]);
        Assert.Equal(262.0, loadedPrices["Petrol"]);
        Assert.False(loadedPrices.ContainsKey("CNG / Hybrid"));

        Assert.Single(repo.GetVehicles());
        repo.DeleteVehicle("V-01");
        Assert.Empty(repo.GetVehicles());
    }
}
