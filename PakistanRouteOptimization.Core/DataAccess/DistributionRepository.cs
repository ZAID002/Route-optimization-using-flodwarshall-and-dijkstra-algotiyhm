using System.Data;
using Microsoft.Data.SqlClient;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.DataAccess;

public sealed class DistributionRepository
{
    private readonly DatabaseContext _context;

    public DistributionRepository(DatabaseContext context) => _context = context;

    public IReadOnlyDictionary<string, string> GetDatasetMetadata()
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Meta_Key, Meta_Value FROM DatasetMetadata;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            dict[reader.GetString(0)] = reader.GetString(1);
        return dict;
    }

    public IReadOnlyList<DataImportHistoryEntry> GetImportHistory()
    {
        var list = new List<DataImportHistoryEntry>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Import_ID, File_Name, Total_Records, Valid_Records, Invalid_Records,
                   Duplicate_Records, Missing_Count, Summary_Note, Imported_At
            FROM DataImportHistory
            ORDER BY Import_ID DESC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DataImportHistoryEntry
            {
                ImportId = reader.GetInt32(0),
                FileName = reader.GetString(1),
                TotalRecords = reader.GetInt32(2),
                ValidRecords = reader.GetInt32(3),
                InvalidRecords = reader.GetInt32(4),
                DuplicateRecords = reader.GetInt32(5),
                MissingCount = reader.GetInt32(6),
                SummaryNote = reader.IsDBNull(7) ? string.Empty : reader.GetString(7),
                ImportedAt = DateTime.TryParse(reader.GetString(8), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public IReadOnlyList<SupplyArea> GetSupplyAreas(string? cityHub = null)
    {
        var list = new List<SupplyArea>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();

        string filter = string.IsNullOrWhiteSpace(cityHub) || cityHub == "All Cities"
            ? string.Empty
            : "WHERE c.City_hub = @city";
        if (!string.IsNullOrEmpty(filter))
            cmd.Parameters.AddWithValue("@city", cityHub);

        cmd.CommandText = $"""
            SELECT c.City_hub, c.Assigned_branch, COALESCE(c.Market, ''), COUNT(*) AS CustCount
            FROM Customers c
            {filter}
            GROUP BY c.City_hub, c.Assigned_branch, COALESCE(c.Market, '')
            ORDER BY c.City_hub, c.Assigned_branch, CustCount DESC;
            """;

        using var reader = cmd.ExecuteReader();
        int idx = 1;
        while (reader.Read())
        {
            list.Add(new SupplyArea
            {
                AreaId = idx++,
                CityHub = reader.GetString(0),
                BranchId = reader.GetString(1),
                MarketName = reader.GetString(2),
                DivisionType = "Intra-City / Assigned Market",
                CustomerCount = reader.GetInt32(3)
            });
        }
        return list;
    }

    public IReadOnlyList<Vehicle> GetVehicles()
    {
        var list = new List<Vehicle>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Vehicle_ID, Vehicle_Name, Vehicle_Type, Mileage_Km_Per_Litre, Fuel_Capacity_Litres,
                   Max_Weight_Kg, Max_Volume_M3, Fuel_Type, Availability_Status, Notes
            FROM Vehicles
            ORDER BY Vehicle_ID;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Vehicle
            {
                VehicleId = reader.GetString(0),
                VehicleName = reader.GetString(1),
                VehicleType = reader.GetString(2),
                MileageKmPerLitre = reader.IsDBNull(3) ? null : reader.GetDouble(3),
                FuelCapacityLitres = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                MaxWeightKg = reader.IsDBNull(5) ? null : reader.GetDouble(5),
                MaxVolumeM3 = reader.IsDBNull(6) ? null : reader.GetDouble(6),
                FuelType = reader.IsDBNull(7) ? string.Empty : reader.GetString(7),
                AvailabilityStatus = reader.GetString(8),
                Notes = reader.IsDBNull(9) ? string.Empty : reader.GetString(9)
            });
        }
        return list;
    }

    public void UpsertVehicle(Vehicle v)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM Vehicles WHERE Vehicle_ID = @id)
                UPDATE Vehicles
                SET Vehicle_Name = @name, Vehicle_Type = @type, Mileage_Km_Per_Litre = @mil,
                    Fuel_Capacity_Litres = @cap, Max_Weight_Kg = @w, Max_Volume_M3 = @vol,
                    Fuel_Type = @fuel, Availability_Status = @avail, Notes = @notes
                WHERE Vehicle_ID = @id;
            ELSE
                INSERT INTO Vehicles (Vehicle_ID, Vehicle_Name, Vehicle_Type, Mileage_Km_Per_Litre, Fuel_Capacity_Litres,
                                      Max_Weight_Kg, Max_Volume_M3, Fuel_Type, Availability_Status, Notes)
                VALUES (@id, @name, @type, @mil, @cap, @w, @vol, @fuel, @avail, @notes);
            """;
        cmd.Parameters.AddWithValue("@id", v.VehicleId);
        cmd.Parameters.AddWithValue("@name", v.VehicleName);
        cmd.Parameters.AddWithValue("@type", v.VehicleType);
        cmd.Parameters.AddWithValue("@mil", v.MileageKmPerLitre.HasValue ? v.MileageKmPerLitre.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@cap", v.FuelCapacityLitres.HasValue ? v.FuelCapacityLitres.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@w", v.MaxWeightKg.HasValue ? v.MaxWeightKg.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@vol", v.MaxVolumeM3.HasValue ? v.MaxVolumeM3.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@fuel", v.FuelType ?? string.Empty);
        cmd.Parameters.AddWithValue("@avail", v.AvailabilityStatus);
        cmd.Parameters.AddWithValue("@notes", v.Notes ?? string.Empty);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<Booking> GetBookings()
    {
        var list = new List<Booking>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT b.Booking_ID, b.Customer_ID, c.Customer_Name, b.Assigned_Branch_ID, c.City_hub,
                   b.Order_Details, b.Weight_Kg, b.Volume_M3, b.Order_Value_PKR, b.Priority, b.Status, b.Created_At
            FROM Bookings b
            JOIN Customers c ON b.Customer_ID = c.Customer_ID
            ORDER BY b.Created_At DESC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Booking
            {
                BookingId = reader.GetString(0),
                CustomerId = reader.GetString(1),
                CustomerName = reader.GetString(2),
                AssignedBranchId = reader.GetString(3),
                CityHub = reader.GetString(4),
                OrderDetails = reader.GetString(5),
                WeightKg = reader.IsDBNull(6) ? null : reader.GetDouble(6),
                VolumeM3 = reader.IsDBNull(7) ? null : reader.GetDouble(7),
                OrderValuePkr = reader.IsDBNull(8) ? null : Convert.ToDecimal(reader.GetDouble(8)),
                Priority = reader.GetString(9),
                Status = reader.GetString(10),
                CreatedAt = DateTime.TryParse(reader.GetString(11), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public void UpsertBooking(Booking b)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM Bookings WHERE Booking_ID = @id)
                UPDATE Bookings
                SET Customer_ID = @cid, Assigned_Branch_ID = @bid, Order_Details = @det,
                    Weight_Kg = @w, Volume_M3 = @vol, Order_Value_PKR = @val, Priority = @pri, Status = @st
                WHERE Booking_ID = @id;
            ELSE
                INSERT INTO Bookings (Booking_ID, Customer_ID, Assigned_Branch_ID, Order_Details, Weight_Kg, Volume_M3,
                                      Order_Value_PKR, Priority, Status, Created_At)
                VALUES (@id, @cid, @bid, @det, @w, @vol, @val, @pri, @st, @ts);
            """;
        cmd.Parameters.AddWithValue("@id", b.BookingId);
        cmd.Parameters.AddWithValue("@cid", b.CustomerId);
        cmd.Parameters.AddWithValue("@bid", b.AssignedBranchId);
        cmd.Parameters.AddWithValue("@det", b.OrderDetails);
        cmd.Parameters.AddWithValue("@w", b.WeightKg.HasValue ? b.WeightKg.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@vol", b.VolumeM3.HasValue ? b.VolumeM3.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@val", b.OrderValuePkr.HasValue ? (double)b.OrderValuePkr.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@pri", b.Priority);
        cmd.Parameters.AddWithValue("@st", b.Status);
        cmd.Parameters.AddWithValue("@ts", b.CreatedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void SaveRouteExecution(RouteExecutionRecord r)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO RouteExecutionHistory
                (Run_ID, Graph_Mode, Algorithm_Name, Source_Node_ID, Destination_Node_ID,
                 Path_Sequence, Total_Distance_KM, Vertex_Count, Edge_Count, Execution_Time_Ms, Executed_At)
            VALUES (@id, @mode, @algo, @src, @dst, @path, @km, @v, @e, @ms, @ts);
            """;
        cmd.Parameters.AddWithValue("@id", r.RunId);
        cmd.Parameters.AddWithValue("@mode", r.GraphMode);
        cmd.Parameters.AddWithValue("@algo", r.AlgorithmName);
        cmd.Parameters.AddWithValue("@src", r.SourceNodeId);
        cmd.Parameters.AddWithValue("@dst", (object?)r.DestinationNodeId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@path", (object?)r.PathSequence ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@km", r.TotalDistanceKm.HasValue ? r.TotalDistanceKm.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@v", r.VertexCount);
        cmd.Parameters.AddWithValue("@e", r.EdgeCount);
        cmd.Parameters.AddWithValue("@ms", r.ExecutionTimeMs);
        cmd.Parameters.AddWithValue("@ts", r.ExecutedAt.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<RouteExecutionRecord> GetRouteExecutions(int limit = 200)
    {
        var list = new List<RouteExecutionRecord>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT TOP (@lim)
                   Run_ID, Graph_Mode, Algorithm_Name, Source_Node_ID, Destination_Node_ID,
                   Path_Sequence, Total_Distance_KM, Vertex_Count, Edge_Count, Execution_Time_Ms, Executed_At
            FROM RouteExecutionHistory
            ORDER BY Executed_At DESC;
            """;
        cmd.Parameters.AddWithValue("@lim", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new RouteExecutionRecord
            {
                RunId = reader.GetString(0),
                GraphMode = reader.GetString(1),
                AlgorithmName = reader.GetString(2),
                SourceNodeId = reader.GetString(3),
                DestinationNodeId = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                PathSequence = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                TotalDistanceKm = reader.IsDBNull(6) ? null : reader.GetDouble(6),
                VertexCount = reader.GetInt32(7),
                EdgeCount = reader.GetInt32(8),
                ExecutionTimeMs = reader.GetDouble(9),
                ExecutedAt = DateTime.TryParse(reader.GetString(10), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public void SaveDeliveryPlan(DeliveryPlan plan)
    {
        using var conn = _context.CreateOpenConnection();
        using var tx = conn.BeginTransaction();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                IF EXISTS (SELECT 1 FROM DeliveryPlans WHERE Plan_ID = @id)
                    UPDATE DeliveryPlans
                    SET Vehicle_ID = @veh, Total_Estimated_KM = @km, Configured_Mileage = @mil,
                        Estimated_Fuel_Litres = @fuel, Status = @st
                    WHERE Plan_ID = @id;
                ELSE
                    INSERT INTO DeliveryPlans
                        (Plan_ID, Source_Branch_ID, Vehicle_ID, Total_Estimated_KM, Configured_Mileage, Estimated_Fuel_Litres, Status, Created_At)
                    VALUES (@id, @br, @veh, @km, @mil, @fuel, @st, @ts);
                """;
            cmd.Parameters.AddWithValue("@id", plan.PlanId);
            cmd.Parameters.AddWithValue("@br", plan.SourceBranchId);
            cmd.Parameters.AddWithValue("@veh", string.IsNullOrWhiteSpace(plan.VehicleId) ? DBNull.Value : plan.VehicleId);
            cmd.Parameters.AddWithValue("@km", plan.TotalEstimatedKm);
            cmd.Parameters.AddWithValue("@mil", plan.ConfiguredMileage.HasValue ? plan.ConfiguredMileage.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@fuel", plan.EstimatedFuelLitres.HasValue ? plan.EstimatedFuelLitres.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@st", plan.Status);
            cmd.Parameters.AddWithValue("@ts", plan.CreatedAt.ToString("O"));
            cmd.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM DeliveryPlanStops WHERE Plan_ID = @pid;";
            del.Parameters.AddWithValue("@pid", plan.PlanId);
            del.ExecuteNonQuery();
        }

        using (var ins = conn.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO DeliveryPlanStops (Plan_ID, Stop_Order, Node_ID, Node_Type, Leg_Distance_KM, Booking_ID)
                VALUES (@pid, @ord, @nid, @nt, @km, @bid);
                """;
            var pPid = ins.Parameters.Add("@pid", SqlDbType.NVarChar, 64);
            var pOrd = ins.Parameters.Add("@ord", SqlDbType.Int);
            var pNid = ins.Parameters.Add("@nid", SqlDbType.NVarChar, 32);
            var pNt = ins.Parameters.Add("@nt", SqlDbType.NVarChar, 32);
            var pKm = ins.Parameters.Add("@km", SqlDbType.Float);
            var pBid = ins.Parameters.Add("@bid", SqlDbType.NVarChar, 64);

            foreach (var stop in plan.Stops)
            {
                pPid.Value = plan.PlanId;
                pOrd.Value = stop.StopOrder;
                pNid.Value = stop.NodeId;
                pNt.Value = stop.NodeType;
                pKm.Value = stop.LegDistanceKm;
                pBid.Value = string.IsNullOrWhiteSpace(stop.BookingId) ? DBNull.Value : stop.BookingId;
                ins.ExecuteNonQuery();
            }
        }

        tx.Commit();
    }

    public IReadOnlyList<DeliveryPlan> GetDeliveryPlans()
    {
        var list = new List<DeliveryPlan>();
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Plan_ID, Source_Branch_ID, COALESCE(Vehicle_ID, ''), Total_Estimated_KM,
                   Configured_Mileage, Estimated_Fuel_Litres, Status, Created_At
            FROM DeliveryPlans
            ORDER BY Created_At DESC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DeliveryPlan
            {
                PlanId = reader.GetString(0),
                SourceBranchId = reader.GetString(1),
                VehicleId = reader.GetString(2),
                TotalEstimatedKm = reader.GetDouble(3),
                ConfiguredMileage = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                EstimatedFuelLitres = reader.IsDBNull(5) ? null : reader.GetDouble(5),
                Status = reader.GetString(6),
                CreatedAt = DateTime.TryParse(reader.GetString(7), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public string? GetSetting(string key)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Setting_Value FROM AppSettings WHERE Setting_Key = @k;";
        cmd.Parameters.AddWithValue("@k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SaveSetting(string key, string value)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM AppSettings WHERE Setting_Key = @k)
                UPDATE AppSettings SET Setting_Value = @v WHERE Setting_Key = @k;
            ELSE
                INSERT INTO AppSettings (Setting_Key, Setting_Value) VALUES (@k, @v);
            """;
        cmd.Parameters.AddWithValue("@k", key);
        cmd.Parameters.AddWithValue("@v", value);
        cmd.ExecuteNonQuery();
    }

    public void DeleteVehicle(string vehicleId)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Vehicles WHERE Vehicle_ID = @id;";
        cmd.Parameters.AddWithValue("@id", vehicleId);
        cmd.ExecuteNonQuery();
    }

    public Dictionary<string, double> GetFuelPricesPkr()
    {
        var prices = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        TryLoadFuelPrice(prices, "Diesel", "FuelPrice_Diesel");
        TryLoadFuelPrice(prices, "Petrol", "FuelPrice_Petrol");
        TryLoadFuelPrice(prices, "CNG / Hybrid", "FuelPrice_CNG");
        return prices;
    }

    public void SaveFuelPricesPkr(double? diesel, double? petrol, double? cng)
    {
        SaveSetting("FuelPrice_Diesel", diesel.HasValue ? diesel.Value.ToString("0.##") : string.Empty);
        SaveSetting("FuelPrice_Petrol", petrol.HasValue ? petrol.Value.ToString("0.##") : string.Empty);
        SaveSetting("FuelPrice_CNG", cng.HasValue ? cng.Value.ToString("0.##") : string.Empty);
    }

    public void BackupToFile(string bakFilePath)
    {
        using var conn = _context.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 180;
        cmd.CommandText = """
            DECLARE @sql NVARCHAR(1000) =
                N'BACKUP DATABASE [' + REPLACE(@db, N']', N']]') + N'] TO DISK = @path WITH INIT, FORMAT, NAME = N''PakistanDistribution Backup'';';
            EXEC sp_executesql @sql, N'@path NVARCHAR(500)', @path = @p;
            """;
        cmd.Parameters.AddWithValue("@db", _context.DatabaseName);
        cmd.Parameters.AddWithValue("@p", bakFilePath);
        cmd.ExecuteNonQuery();
    }

    private void TryLoadFuelPrice(Dictionary<string, double> target, string fuelType, string key)
    {
        var raw = GetSetting(key);
        if (double.TryParse(raw, out double val) && val > 0)
            target[fuelType] = val;
    }
}
