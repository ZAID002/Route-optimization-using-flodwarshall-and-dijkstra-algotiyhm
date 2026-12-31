namespace PakistanRouteOptimization.Core.Models;

public sealed class Customer
{
    public string CustomerId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string AssignedBranch { get; set; } = string.Empty;
    public string CityHub { get; set; } = string.Empty;
    public string Market { get; set; } = string.Empty;
    public string CustomerType { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AssignedDistanceKm { get; set; }
    public string RecordStatus { get; set; } = string.Empty;
    public bool IsSynthetic { get; set; }
    public string CustomerStatus { get; set; } = "Active";
}
