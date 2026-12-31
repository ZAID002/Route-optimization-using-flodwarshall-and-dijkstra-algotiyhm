using Microsoft.Data.SqlClient;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.DataAccess;

public sealed class CustomerRepository
{
    private readonly DatabaseContext _context;

    public CustomerRepository(DatabaseContext context) => _context = context;

    public IReadOnlyList<Customer> Query(
        string? cityHub = null,
        string? assignedBranch = null,
        string? searchText = null,
        bool? isSynthetic = null,
        int limit = 2000)
    {
        var list = new List<Customer>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();

        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(cityHub) && !cityHub.Equals("All Cities", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("City_hub = @city");
            cmd.Parameters.AddWithValue("@city", cityHub);
        }
        if (!string.IsNullOrWhiteSpace(assignedBranch) && !assignedBranch.Equals("All Branches", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("Assigned_branch = @branch");
            cmd.Parameters.AddWithValue("@branch", assignedBranch);
        }
        if (isSynthetic.HasValue)
        {
            clauses.Add("Is_Synthetic = @synth");
            cmd.Parameters.AddWithValue("@synth", isSynthetic.Value ? 1 : 0);
        }
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            clauses.Add("(Customer_ID LIKE @q OR Customer_Name LIKE @q OR Market LIKE @q OR Customer_Type LIKE @q)");
            cmd.Parameters.AddWithValue("@q", $"%{searchText.Trim()}%");
        }

        string where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : string.Empty;
        cmd.CommandText = $"""
            SELECT TOP (@limit)
                   Customer_ID, Customer_Name, Assigned_branch, City_hub, Market, Customer_Type,
                   Latitude, Longitude, Assigned_distance_km, Record_Status, Is_Synthetic, Customer_Status
            FROM Customers
            {where}
            ORDER BY Customer_ID;
            """;
        cmd.Parameters.AddWithValue("@limit", limit);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(Map(reader));
        }
        return list;
    }

    public Customer? GetById(string customerId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Customer_ID, Customer_Name, Assigned_branch, City_hub, Market, Customer_Type,
                   Latitude, Longitude, Assigned_distance_km, Record_Status, Is_Synthetic, Customer_Status
            FROM Customers
            WHERE Customer_ID = @id;
            """;
        cmd.Parameters.AddWithValue("@id", customerId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public IReadOnlyList<string> GetCustomerTypes()
    {
        var list = new List<string>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT Customer_Type FROM Customers WHERE Customer_Type IS NOT NULL AND Customer_Type != '' ORDER BY Customer_Type;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(reader.GetString(0));
        return list;
    }

    public int GetCount()
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Customers;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static Customer Map(SqlDataReader reader) => new()
    {
        CustomerId = reader.GetString(0),
        CustomerName = reader.GetString(1),
        AssignedBranch = reader.GetString(2),
        CityHub = reader.GetString(3),
        Market = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
        CustomerType = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
        Latitude = reader.IsDBNull(6) ? null : reader.GetDouble(6),
        Longitude = reader.IsDBNull(7) ? null : reader.GetDouble(7),
        AssignedDistanceKm = reader.IsDBNull(8) ? null : reader.GetDouble(8),
        RecordStatus = reader.GetString(9),
        IsSynthetic = reader.GetInt32(10) == 1,
        CustomerStatus = reader.GetString(11)
    };
}
