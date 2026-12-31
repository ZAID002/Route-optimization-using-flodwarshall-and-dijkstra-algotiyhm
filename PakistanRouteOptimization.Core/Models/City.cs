namespace PakistanRouteOptimization.Core.Models;

public sealed class City
{
    public string CityId { get; set; } = string.Empty;
    public string CityHub { get; set; } = string.Empty;
    public int OriginalBranches { get; set; }
    public int NewBranches { get; set; }
    public int TotalBranches { get; set; }
    public int OriginalCustomers { get; set; }
    public int NewCustomers { get; set; }
    public int TotalCustomers { get; set; }
}
