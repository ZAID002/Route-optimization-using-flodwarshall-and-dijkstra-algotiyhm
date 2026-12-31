using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.DataAccess;

public sealed class CityRepository
{
    private readonly DatabaseContext _context;

    public CityRepository(DatabaseContext context) => _context = context;

    public IReadOnlyList<City> GetAll()
    {
        var list = new List<City>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT City_ID, City_hub, Original_Branches, New_Branches, Total_Branches,
                   Original_Customers, New_Customers, Total_Customers
            FROM Cities
            ORDER BY City_ID;
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new City
            {
                CityId = reader.GetString(0),
                CityHub = reader.GetString(1),
                OriginalBranches = reader.GetInt32(2),
                NewBranches = reader.GetInt32(3),
                TotalBranches = reader.GetInt32(4),
                OriginalCustomers = reader.GetInt32(5),
                NewCustomers = reader.GetInt32(6),
                TotalCustomers = reader.GetInt32(7)
            });
        }
        return list;
    }

    public int GetCount()
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Cities;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
