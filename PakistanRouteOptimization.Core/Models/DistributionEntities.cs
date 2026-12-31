namespace PakistanRouteOptimization.Core.Models;

public sealed class Vehicle
{
    public string VehicleId { get; set; } = string.Empty;
    public string VehicleName { get; set; } = string.Empty;
    public string VehicleType { get; set; } = "Van";
    public double? MileageKmPerLitre { get; set; }
    public double? FuelCapacityLitres { get; set; }
    public double? MaxWeightKg { get; set; }
    public double? MaxVolumeM3 { get; set; }
    public string FuelType { get; set; } = string.Empty;
    public string AvailabilityStatus { get; set; } = "Available";
    public string Notes { get; set; } = string.Empty;
    public string DisplayLabel =>
        $"{VehicleId} — {VehicleName} ({VehicleType} • {(MaxVolumeM3.HasValue ? $"{MaxVolumeM3:0.##} m³" : "no m³")} • {(MileageKmPerLitre.HasValue ? $"{MileageKmPerLitre:0.#} km/L" : "no km/L")})";
}

public sealed class SupplyArea
{
    public int AreaId { get; set; }
    public string CityHub { get; set; } = string.Empty;
    public string BranchId { get; set; } = string.Empty;
    public string MarketName { get; set; } = string.Empty;
    public string DivisionType { get; set; } = "Intra-City";
    public int CustomerCount { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public sealed class Booking
{
    public string BookingId { get; set; } = string.Empty;
    public string CustomerId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string AssignedBranchId { get; set; } = string.Empty;
    public string CityHub { get; set; } = string.Empty;
    public string OrderDetails { get; set; } = string.Empty;
    public double? WeightKg { get; set; }
    public double? VolumeM3 { get; set; }
    public decimal? OrderValuePkr { get; set; }
    public string Priority { get; set; } = "Normal";
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class DeliveryPlan
{
    public string PlanId { get; set; } = string.Empty;
    public string SourceBranchId { get; set; } = string.Empty;
    public string VehicleId { get; set; } = string.Empty;
    public double TotalEstimatedKm { get; set; }
    public double? ConfiguredMileage { get; set; }
    public double? EstimatedFuelLitres { get; set; }
    public string Status { get; set; } = "Planned";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<DeliveryPlanStop> Stops { get; } = [];
}

public sealed class DeliveryPlanStop
{
    public string PlanId { get; set; } = string.Empty;
    public int StopOrder { get; set; }
    public string NodeId { get; set; } = string.Empty;
    public string NodeType { get; set; } = string.Empty;
    public double LegDistanceKm { get; set; }
    public string BookingId { get; set; } = string.Empty;
}

public sealed class RouteExecutionRecord
{
    public string RunId { get; set; } = string.Empty;
    public string GraphMode { get; set; } = string.Empty;
    public string AlgorithmName { get; set; } = string.Empty;
    public string SourceNodeId { get; set; } = string.Empty;
    public string DestinationNodeId { get; set; } = string.Empty;
    public string PathSequence { get; set; } = string.Empty;
    public double? TotalDistanceKm { get; set; }
    public int VertexCount { get; set; }
    public int EdgeCount { get; set; }
    public double ExecutionTimeMs { get; set; }
    public DateTime ExecutedAt { get; set; } = DateTime.UtcNow;
}

public sealed class DataImportHistoryEntry
{
    public int ImportId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public int TotalRecords { get; set; }
    public int ValidRecords { get; set; }
    public int InvalidRecords { get; set; }
    public int DuplicateRecords { get; set; }
    public int MissingCount { get; set; }
    public string SummaryNote { get; set; } = string.Empty;
    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
}
