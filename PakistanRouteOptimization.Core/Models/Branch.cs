namespace PakistanRouteOptimization.Core.Models;

public sealed class Branch
{
    public string BranchId { get; set; } = string.Empty;
    public string BranchName { get; set; } = string.Empty;
    public string CityHub { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string SourceUrl { get; set; } = string.Empty;
    public string RecordStatus { get; set; } = string.Empty;
    public bool IsSynthetic { get; set; }
    public string BranchStatus { get; set; } = "Active";
    public string DisplayLabel => $"{BranchId} — {BranchName} ({CityHub})";
}
