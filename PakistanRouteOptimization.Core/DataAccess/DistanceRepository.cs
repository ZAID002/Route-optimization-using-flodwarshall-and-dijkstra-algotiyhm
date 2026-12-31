using Microsoft.Data.SqlClient;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.DataAccess;

public sealed class DistanceRepository
{
    private readonly DatabaseContext _context;

    public DistanceRepository(DatabaseContext context) => _context = context;

    public double? GetBranchDistance(string sourceBranchId, string destinationBranchId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Distance_KM FROM BranchDistances
            WHERE Source_Branch_ID = @src AND Destination_Branch_ID = @dst;
            """;
        cmd.Parameters.AddWithValue("@src", sourceBranchId);
        cmd.Parameters.AddWithValue("@dst", destinationBranchId);
        var val = cmd.ExecuteScalar();
        return val is null or DBNull ? null : Convert.ToDouble(val);
    }

    public double? GetBranchCustomerDistance(string branchId, string customerId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Distance_KM FROM BranchCustomerDistances
            WHERE Branch_ID = @b AND Customer_ID = @c;
            """;
        cmd.Parameters.AddWithValue("@b", branchId);
        cmd.Parameters.AddWithValue("@c", customerId);
        var val = cmd.ExecuteScalar();
        return val is null or DBNull ? null : Convert.ToDouble(val);
    }

    public double? GetCustomerDistance(string sourceCustomerId, string destinationCustomerId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Distance_KM FROM CustomerDistances
            WHERE Source_Customer_ID = @src AND Destination_Customer_ID = @dst;
            """;
        cmd.Parameters.AddWithValue("@src", sourceCustomerId);
        cmd.Parameters.AddWithValue("@dst", destinationCustomerId);
        var val = cmd.ExecuteScalar();
        return val is null or DBNull ? null : Convert.ToDouble(val);
    }

    public IReadOnlyList<DistanceEntry> GetBranchDistancesForSubset(IReadOnlyList<string> branchIds)
    {
        if (branchIds.Count == 0) return [];
        var list = new List<DistanceEntry>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();

        var srcParams = BuildInClause(cmd, "sb", branchIds);
        var dstParams = BuildInClause(cmd, "db", branchIds);
        cmd.CommandText = $"""
            SELECT Source_Branch_ID, Destination_Branch_ID, Distance_KM, Source_Dataset
            FROM BranchDistances
            WHERE Source_Branch_ID IN ({srcParams})
              AND Destination_Branch_ID IN ({dstParams})
              AND Source_Branch_ID != Destination_Branch_ID;
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DistanceEntry
            {
                SourceId = reader.GetString(0),
                DestinationId = reader.GetString(1),
                DistanceKm = reader.GetDouble(2),
                SourceDataset = reader.GetString(3)
            });
        }
        return list;
    }

    public IReadOnlyList<DistanceEntry> GetBranchCustomerDistancesForSubset(
        IReadOnlyList<string> branchIds,
        IReadOnlyList<string> customerIds)
    {
        if (branchIds.Count == 0 || customerIds.Count == 0) return [];
        var list = new List<DistanceEntry>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();

        var brParams = BuildInClause(cmd, "b", branchIds);
        var cuParams = BuildInClause(cmd, "c", customerIds);
        cmd.CommandText = $"""
            SELECT Branch_ID, Customer_ID, Distance_KM, Source_Dataset
            FROM BranchCustomerDistances
            WHERE Branch_ID IN ({brParams})
              AND Customer_ID IN ({cuParams});
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DistanceEntry
            {
                SourceId = reader.GetString(0),
                DestinationId = reader.GetString(1),
                DistanceKm = reader.GetDouble(2),
                SourceDataset = reader.GetString(3)
            });
        }
        return list;
    }

    public IReadOnlyList<DistanceEntry> GetCustomerDistancesForSubset(IReadOnlyList<string> customerIds)
    {
        if (customerIds.Count == 0) return [];
        var list = new List<DistanceEntry>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();

        var srcParams = BuildInClause(cmd, "sc", customerIds);
        var dstParams = BuildInClause(cmd, "dc", customerIds);
        cmd.CommandText = $"""
            SELECT Source_Customer_ID, Destination_Customer_ID, Distance_KM, Block_Name
            FROM CustomerDistances
            WHERE Source_Customer_ID IN ({srcParams})
              AND Destination_Customer_ID IN ({dstParams})
              AND Source_Customer_ID != Destination_Customer_ID;
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DistanceEntry
            {
                SourceId = reader.GetString(0),
                DestinationId = reader.GetString(1),
                DistanceKm = reader.GetDouble(2),
                SourceDataset = reader.GetString(3)
            });
        }
        return list;
    }

    public long GetBranchDistanceCount() => ExecuteCount("SELECT COUNT_BIG(*) FROM BranchDistances;");
    public long GetBranchCustomerDistanceCount() => ExecuteCount("SELECT COUNT_BIG(*) FROM BranchCustomerDistances;");
    public long GetCustomerDistanceCount() => ExecuteCount("SELECT COUNT_BIG(*) FROM CustomerDistances;");

    public HeadOfficeProfile GetHeadOfficeProfile()
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT TOP (1) HeadOffice_ID, Name, City_hub, Latitude, Longitude, Is_Configured, Notes
            FROM HeadOfficeProfile;
            """;
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return new HeadOfficeProfile();

        return new HeadOfficeProfile
        {
            HeadOfficeId = reader.GetString(0),
            Name = reader.GetString(1),
            CityHub = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
            Latitude = reader.IsDBNull(3) ? null : reader.GetDouble(3),
            Longitude = reader.IsDBNull(4) ? null : reader.GetDouble(4),
            IsConfigured = reader.GetInt32(5) == 1,
            Notes = reader.IsDBNull(6) ? string.Empty : reader.GetString(6)
        };
    }

    public void SaveHeadOfficeProfile(HeadOfficeProfile profile)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM HeadOfficeProfile WHERE HeadOffice_ID = @id)
                UPDATE HeadOfficeProfile
                SET Name = @name, City_hub = @city, Latitude = @lat, Longitude = @lon,
                    Is_Configured = @cfg, Notes = @notes
                WHERE HeadOffice_ID = @id;
            ELSE
                INSERT INTO HeadOfficeProfile (HeadOffice_ID, Name, City_hub, Latitude, Longitude, Is_Configured, Notes)
                VALUES (@id, @name, @city, @lat, @lon, @cfg, @notes);
            """;
        cmd.Parameters.AddWithValue("@id", profile.HeadOfficeId);
        cmd.Parameters.AddWithValue("@name", profile.Name);
        cmd.Parameters.AddWithValue("@city", (object?)profile.CityHub ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@lat", profile.Latitude.HasValue ? profile.Latitude.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@lon", profile.Longitude.HasValue ? profile.Longitude.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@cfg", profile.IsConfigured ? 1 : 0);
        cmd.Parameters.AddWithValue("@notes", profile.Notes ?? string.Empty);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<HeadOfficeConnection> GetHeadOfficeConnections(string headOfficeId = "HO-001")
    {
        var list = new List<HeadOfficeConnection>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT hc.HeadOffice_ID, hc.Branch_ID, b.Branch_Name, b.City_hub,
                   hc.Distance_KM, hc.Connection_Status, hc.Distance_Source, hc.Updated_At
            FROM HeadOfficeConnections hc
            JOIN Branches b ON hc.Branch_ID = b.Branch_ID
            WHERE hc.HeadOffice_ID = @ho
            ORDER BY hc.Branch_ID;
            """;
        cmd.Parameters.AddWithValue("@ho", headOfficeId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new HeadOfficeConnection
            {
                HeadOfficeId = reader.GetString(0),
                BranchId = reader.GetString(1),
                BranchName = reader.GetString(2),
                CityHub = reader.GetString(3),
                DistanceKm = reader.GetDouble(4),
                ConnectionStatus = reader.GetString(5),
                DistanceSource = reader.GetString(6),
                UpdatedAt = DateTime.TryParse(reader.GetString(7), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public void UpsertHeadOfficeConnection(HeadOfficeConnection connection)
    {
        if (connection.DistanceKm < 0)
            throw new ArgumentOutOfRangeException(nameof(connection), "Distance cannot be negative.");

        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM HeadOfficeConnections WHERE HeadOffice_ID = @ho AND Branch_ID = @br)
                UPDATE HeadOfficeConnections
                SET Distance_KM = @km, Connection_Status = @status, Distance_Source = @src, Updated_At = @ts
                WHERE HeadOffice_ID = @ho AND Branch_ID = @br;
            ELSE
                INSERT INTO HeadOfficeConnections (HeadOffice_ID, Branch_ID, Distance_KM, Connection_Status, Distance_Source, Updated_At)
                VALUES (@ho, @br, @km, @status, @src, @ts);
            """;
        cmd.Parameters.AddWithValue("@ho", connection.HeadOfficeId);
        cmd.Parameters.AddWithValue("@br", connection.BranchId);
        cmd.Parameters.AddWithValue("@km", connection.DistanceKm);
        cmd.Parameters.AddWithValue("@status", connection.ConnectionStatus);
        cmd.Parameters.AddWithValue("@src", connection.DistanceSource);
        cmd.Parameters.AddWithValue("@ts", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void DeleteHeadOfficeConnection(string headOfficeId, string branchId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM HeadOfficeConnections WHERE HeadOffice_ID = @ho AND Branch_ID = @br;";
        cmd.Parameters.AddWithValue("@ho", headOfficeId);
        cmd.Parameters.AddWithValue("@br", branchId);
        cmd.ExecuteNonQuery();
    }

    private long ExecuteCount(string sql)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    private static string BuildInClause(SqlCommand cmd, string prefix, IReadOnlyList<string> values)
    {
        var names = new List<string>(values.Count);
        for (int i = 0; i < values.Count; i++)
        {
            var p = $"@{prefix}{i}";
            cmd.Parameters.AddWithValue(p, values[i]);
            names.Add(p);
        }
        return string.Join(",", names);
    }
}
