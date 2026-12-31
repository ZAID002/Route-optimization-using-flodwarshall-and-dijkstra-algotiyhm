using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.DataAccess;

public sealed class BranchRepository
{
    private readonly DatabaseContext _context;

    public BranchRepository(DatabaseContext context) => _context = context;

    public IReadOnlyList<Branch> GetAll(string? cityHub = null, bool? isSynthetic = null)
    {
        var list = new List<Branch>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();

        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(cityHub) && !cityHub.Equals("All Cities", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("City_hub = @city");
            cmd.Parameters.AddWithValue("@city", cityHub);
        }
        if (isSynthetic.HasValue)
        {
            clauses.Add("Is_Synthetic = @synth");
            cmd.Parameters.AddWithValue("@synth", isSynthetic.Value ? 1 : 0);
        }

        string where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : string.Empty;
        cmd.CommandText = $"""
            SELECT Branch_ID, Branch_Name, City_hub, Latitude, Longitude, Source_URL,
                   Record_Status, Is_Synthetic, Branch_Status
            FROM Branches
            {where}
            ORDER BY Branch_ID;
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Branch
            {
                BranchId = reader.GetString(0),
                BranchName = reader.GetString(1),
                CityHub = reader.GetString(2),
                Latitude = reader.IsDBNull(3) ? null : reader.GetDouble(3),
                Longitude = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                SourceUrl = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                RecordStatus = reader.GetString(6),
                IsSynthetic = reader.GetInt32(7) == 1,
                BranchStatus = reader.GetString(8)
            });
        }
        return list;
    }

    public Branch? GetById(string branchId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Branch_ID, Branch_Name, City_hub, Latitude, Longitude, Source_URL,
                   Record_Status, Is_Synthetic, Branch_Status
            FROM Branches
            WHERE Branch_ID = @id;
            """;
        cmd.Parameters.AddWithValue("@id", branchId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new Branch
        {
            BranchId = reader.GetString(0),
            BranchName = reader.GetString(1),
            CityHub = reader.GetString(2),
            Latitude = reader.IsDBNull(3) ? null : reader.GetDouble(3),
            Longitude = reader.IsDBNull(4) ? null : reader.GetDouble(4),
            SourceUrl = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
            RecordStatus = reader.GetString(6),
            IsSynthetic = reader.GetInt32(7) == 1,
            BranchStatus = reader.GetString(8)
        };
    }

    public void UpdateStatus(string branchId, string status)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Branches SET Branch_Status = @status WHERE Branch_ID = @id;";
        cmd.Parameters.AddWithValue("@status", status);
        cmd.Parameters.AddWithValue("@id", branchId);
        cmd.ExecuteNonQuery();
    }

    public int GetCount()
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Branches;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
