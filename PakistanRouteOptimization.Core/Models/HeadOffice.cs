namespace PakistanRouteOptimization.Core.Models;

public sealed class HeadOfficeProfile
{
    public string HeadOfficeId { get; set; } = "HO-001";
    public string Name { get; set; } = "Head Office (Unconfigured)";
    public string CityHub { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool IsConfigured { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public sealed class HeadOfficeConnection
{
    public string HeadOfficeId { get; set; } = "HO-001";
    public string BranchId { get; set; } = string.Empty;
    public string BranchName { get; set; } = string.Empty;
    public string CityHub { get; set; } = string.Empty;
    public double DistanceKm { get; set; }
    public string ConnectionStatus { get; set; } = "Configured";
    public string DistanceSource { get; set; } = "User Entry";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
