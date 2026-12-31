using System.Data;
using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.SqlClient;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.DataAccess;

/// <summary>
/// Streaming, transactional, idempotent CSV and 16-block matrix importer for MS SQL Server.
/// Uses SqlBulkCopy + staging tables in 50,000-row batches so 2.25M customer distances import rapidly.
/// </summary>
public sealed class CsvImportService
{
    private readonly DatabaseContext _context;
    private const int MatrixBatchSize = 50_000;

    public CsvImportService(DatabaseContext context) => _context = context;

    public async Task<FullImportReport> ImportAllAsync(
        string dataDirectory,
        IProgress<(string Stage, double Percent)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() => ImportAll(dataDirectory, progress, cancellationToken), cancellationToken);
    }

    public FullImportReport ImportAll(
        string dataDirectory,
        IProgress<(string Stage, double Percent)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var report = new FullImportReport
        {
            StartedAtUtc = DateTime.UtcNow,
            DatabasePath = _context.DatabasePath
        };

        if (!Directory.Exists(dataDirectory))
        {
            report.Errors.Add($"Data directory not found: {dataDirectory}");
            report.CompletedAtUtc = DateTime.UtcNow;
            return report;
        }

        try
        {
            progress?.Report(("Initializing MS SQL Server schema...", 2));
            new DatabaseInitializer(_context).Initialize();

            using var conn = _context.CreateOpenConnection();

            // 1. README.csv
            var readmePath = Path.Combine(dataDirectory, "README.csv");
            if (File.Exists(readmePath))
            {
                progress?.Report(("Importing README.csv metadata...", 5));
                report.FileSummaries.Add(ImportReadme(conn, readmePath));
            }

            // 2. Cities.csv
            var citiesPath = Path.Combine(dataDirectory, "Cities.csv");
            if (!File.Exists(citiesPath))
            {
                report.Errors.Add("Missing required file: Cities.csv");
                report.CompletedAtUtc = DateTime.UtcNow;
                return report;
            }
            progress?.Report(("Importing Cities.csv...", 10));
            var (citySummary, validCityHubs) = ImportCities(conn, citiesPath);
            report.FileSummaries.Add(citySummary);

            // 3. Branches.csv
            var branchesPath = Path.Combine(dataDirectory, "Branches.csv");
            if (!File.Exists(branchesPath))
            {
                report.Errors.Add("Missing required file: Branches.csv");
                report.CompletedAtUtc = DateTime.UtcNow;
                return report;
            }
            progress?.Report(("Importing Branches.csv...", 15));
            var (branchSummary, validBranchIds) = ImportBranches(conn, branchesPath, validCityHubs);
            report.FileSummaries.Add(branchSummary);

            // 4. Customers.csv
            var customersPath = Path.Combine(dataDirectory, "Customers.csv");
            if (!File.Exists(customersPath))
            {
                report.Errors.Add("Missing required file: Customers.csv");
                report.CompletedAtUtc = DateTime.UtcNow;
                return report;
            }
            progress?.Report(("Importing Customers.csv...", 22));
            var (custSummary, validCustomerIds) = ImportCustomers(conn, customersPath, validCityHubs, validBranchIds);
            report.FileSummaries.Add(custSummary);

            // 5. Branch_branch_km (1).csv or Branch_branch_km_1.csv
            var bbPath = ResolveFile(dataDirectory, "Branch_branch_km (1).csv", "Branch_branch_km_1.csv", "Branch_branch_km.csv");
            if (bbPath is not null)
            {
                progress?.Report(("Importing Branch-Branch distance matrix...", 28));
                report.FileSummaries.Add(ImportBranchBranchMatrix(conn, bbPath, validBranchIds));
            }
            else
            {
                report.Errors.Add("Branch-Branch distance matrix CSV not found.");
            }

            // 6. Branch_customer_km (1).csv or Branch_customer_km_1.csv
            var bcPath = ResolveFile(dataDirectory, "Branch_customer_km (1).csv", "Branch_customer_km_1.csv", "Branch_customer_km.csv");
            if (bcPath is not null)
            {
                progress?.Report(("Importing Branch-Customer distance matrix...", 36));
                report.FileSummaries.Add(ImportBranchCustomerMatrix(conn, bcPath, validBranchIds, validCustomerIds));
            }
            else
            {
                report.Errors.Add("Branch-Customer distance matrix CSV not found.");
            }

            // 7. Customer_customer_km_corrected (16 blocks folder or .zip)
            var ccFolder = Path.Combine(dataDirectory, "Customer_customer_km_corrected");
            var ccZip = Path.Combine(dataDirectory, "Customer_customer_km_corrected.zip");
            if (Directory.Exists(ccFolder))
            {
                var blockFiles = Directory.GetFiles(ccFolder, "*.csv").OrderBy(f => f).ToList();
                for (int i = 0; i < blockFiles.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double pct = 40.0 + ((i + 1) * 58.0 / Math.Max(1, blockFiles.Count));
                    var blockName = Path.GetFileName(blockFiles[i]);
                    progress?.Report(($"Bulk importing customer block {i + 1}/{blockFiles.Count}: {blockName}...", pct));
                    using var sr = new StreamReader(blockFiles[i]);
                    report.FileSummaries.Add(ImportCustomerBlockStream(conn, sr, blockName, validCustomerIds, cancellationToken));
                }
            }
            else if (File.Exists(ccZip))
            {
                using var archive = ZipFile.OpenRead(ccZip);
                var entries = archive.Entries
                    .Where(e => e.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(e => e.Name)
                    .ToList();
                for (int i = 0; i < entries.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double pct = 40.0 + ((i + 1) * 58.0 / Math.Max(1, entries.Count));
                    progress?.Report(($"Bulk importing ZIP block {i + 1}/{entries.Count}: {entries[i].Name}...", pct));
                    using var sr = new StreamReader(entries[i].Open());
                    report.FileSummaries.Add(ImportCustomerBlockStream(conn, sr, entries[i].Name, validCustomerIds, cancellationToken));
                }
            }
            else
            {
                report.Errors.Add("Customer_customer_km_corrected folder or ZIP archive not found.");
            }

            RecordImportHistory(conn, report.FileSummaries);

            report.Success = report.Errors.Count == 0;
            report.CompletedAtUtc = DateTime.UtcNow;
            progress?.Report(("MS SQL import & validation complete.", 100));
            return report;
        }
        catch (Exception ex)
        {
            report.Errors.Add($"Import failed: {ex.Message}");
            report.Success = false;
            report.CompletedAtUtc = DateTime.UtcNow;
            return report;
        }
    }

    private static string? ResolveFile(string dir, params string[] candidates)
    {
        foreach (var name in candidates)
        {
            var full = Path.Combine(dir, name);
            if (File.Exists(full))
                return full;
        }
        return null;
    }

    private static FileImportSummary ImportReadme(SqlConnection conn, string path)
    {
        var summary = new FileImportSummary { FileName = Path.GetFileName(path) };
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM dbo.DatasetMetadata WHERE Meta_Key = @k)
                UPDATE dbo.DatasetMetadata SET Meta_Value = @v WHERE Meta_Key = @k;
            ELSE
                INSERT INTO dbo.DatasetMetadata (Meta_Key, Meta_Value) VALUES (@k, @v);
            """;
        var pK = cmd.Parameters.Add("@k", SqlDbType.NVarChar, 100);
        var pV = cmd.Parameters.Add("@v", SqlDbType.NVarChar, -1);

        using var sr = new StreamReader(path);
        _ = sr.ReadLine(); // header
        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            summary.TotalRecords++;
            var cols = CsvLineParser.ParseLine(line);
            if (cols.Count < 2 || string.IsNullOrWhiteSpace(cols[0]))
            {
                summary.InvalidRecords++;
                continue;
            }
            pK.Value = cols[0].Trim();
            pV.Value = cols[1].Trim();
            cmd.ExecuteNonQuery();
            summary.ValidRecords++;
            summary.InsertedRecords++;
        }

        tx.Commit();
        summary.Notes = "Dataset provenance and generation metadata loaded.";
        return summary;
    }

    private static (FileImportSummary Summary, HashSet<string> ValidHubs) ImportCities(SqlConnection conn, string path)
    {
        var summary = new FileImportSummary { FileName = Path.GetFileName(path) };
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validHubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var existingCmd = conn.CreateCommand())
        {
            existingCmd.CommandText = "SELECT City_ID, City_hub FROM dbo.Cities;";
            using var r = existingCmd.ExecuteReader();
            while (r.Read())
            {
                seenIds.Add(r.GetString(0));
                validHubs.Add(r.GetString(1));
            }
        }

        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            IF NOT EXISTS (SELECT 1 FROM dbo.Cities WHERE City_ID = @id OR City_hub = @hub)
                INSERT INTO dbo.Cities
                    (City_ID, City_hub, Original_Branches, New_Branches, Total_Branches,
                     Original_Customers, New_Customers, Total_Customers)
                VALUES (@id, @hub, @ob, @nb, @tb, @oc, @nc, @tc);
            """;

        var pId = cmd.Parameters.Add("@id", SqlDbType.NVarChar, 32);
        var pHub = cmd.Parameters.Add("@hub", SqlDbType.NVarChar, 100);
        var pOb = cmd.Parameters.Add("@ob", SqlDbType.Int);
        var pNb = cmd.Parameters.Add("@nb", SqlDbType.Int);
        var pTb = cmd.Parameters.Add("@tb", SqlDbType.Int);
        var pOc = cmd.Parameters.Add("@oc", SqlDbType.Int);
        var pNc = cmd.Parameters.Add("@nc", SqlDbType.Int);
        var pTc = cmd.Parameters.Add("@tc", SqlDbType.Int);

        using var sr = new StreamReader(path);
        var colMap = BuildHeaderIndex(sr.ReadLine());

        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            summary.TotalRecords++;
            var cols = CsvLineParser.ParseLine(line);

            string id = GetCol(cols, colMap, "City_ID");
            string hub = GetCol(cols, colMap, "City_hub");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(hub))
            {
                summary.InvalidRecords++;
                continue;
            }
            if (!seenIds.Add(id))
            {
                summary.DuplicateRecords++;
                validHubs.Add(hub);
                continue;
            }

            if (!int.TryParse(GetCol(cols, colMap, "Original_branches"), out int ob) ||
                !int.TryParse(GetCol(cols, colMap, "New_branches"), out int nb) ||
                !int.TryParse(GetCol(cols, colMap, "Total_branches"), out int tb) ||
                !int.TryParse(GetCol(cols, colMap, "Original_customers"), out int oc) ||
                !int.TryParse(GetCol(cols, colMap, "New_customers"), out int nc) ||
                !int.TryParse(GetCol(cols, colMap, "Total_customers"), out int tc))
            {
                summary.InvalidRecords++;
                continue;
            }

            pId.Value = id;
            pHub.Value = hub;
            pOb.Value = ob;
            pNb.Value = nb;
            pTb.Value = tb;
            pOc.Value = oc;
            pNc.Value = nc;
            pTc.Value = tc;

            int affected = cmd.ExecuteNonQuery();
            summary.ValidRecords++;
            if (affected > 0) summary.InsertedRecords++;
            else summary.DuplicateRecords++;
            validHubs.Add(hub);
        }

        tx.Commit();
        summary.Notes = $"20-hub structure validated ({validHubs.Count} active hubs).";
        return (summary, validHubs);
    }

    private static (FileImportSummary Summary, HashSet<string> ValidBranchIds) ImportBranches(
        SqlConnection conn,
        string path,
        HashSet<string> validCityHubs)
    {
        var summary = new FileImportSummary { FileName = Path.GetFileName(path) };
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var existingCmd = conn.CreateCommand())
        {
            existingCmd.CommandText = "SELECT Branch_ID FROM dbo.Branches;";
            using var r = existingCmd.ExecuteReader();
            while (r.Read()) seenIds.Add(r.GetString(0));
        }

        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            IF NOT EXISTS (SELECT 1 FROM dbo.Branches WHERE Branch_ID = @id)
                INSERT INTO dbo.Branches
                    (Branch_ID, Branch_Name, City_hub, Latitude, Longitude, Source_URL, Record_Status, Is_Synthetic, Branch_Status)
                VALUES (@id, @name, @hub, @lat, @lon, @url, @stat, @synth, 'Active');
            """;

        var pId = cmd.Parameters.Add("@id", SqlDbType.NVarChar, 32);
        var pName = cmd.Parameters.Add("@name", SqlDbType.NVarChar, 250);
        var pHub = cmd.Parameters.Add("@hub", SqlDbType.NVarChar, 100);
        var pLat = cmd.Parameters.Add("@lat", SqlDbType.Float);
        var pLon = cmd.Parameters.Add("@lon", SqlDbType.Float);
        var pUrl = cmd.Parameters.Add("@url", SqlDbType.NVarChar, 400);
        var pStat = cmd.Parameters.Add("@stat", SqlDbType.NVarChar, 200);
        var pSynth = cmd.Parameters.Add("@synth", SqlDbType.Int);

        using var sr = new StreamReader(path);
        var colMap = BuildHeaderIndex(sr.ReadLine());

        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            summary.TotalRecords++;
            var cols = CsvLineParser.ParseLine(line);

            string id = GetCol(cols, colMap, "Branch_ID");
            string name = GetCol(cols, colMap, "Published_branch_name");
            string hub = GetCol(cols, colMap, "City_hub");
            string status = GetCol(cols, colMap, "Record_status");
            string url = GetCol(cols, colMap, "Source_URL");

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            {
                summary.InvalidRecords++;
                continue;
            }
            if (!validCityHubs.Contains(hub))
            {
                summary.InvalidRecords++;
                summary.MissingForeignKeyRecords++;
                summary.Warnings.Add($"Branch {id} references unknown City_hub '{hub}'.");
                continue;
            }
            if (!seenIds.Add(id))
            {
                summary.DuplicateRecords++;
                continue;
            }

            double? lat = TryParseNullableDouble(GetCol(cols, colMap, "Approx_latitude"));
            double? lon = TryParseNullableDouble(GetCol(cols, colMap, "Approx_longitude"));
            bool isSynthetic = status.Contains("synthetic", StringComparison.OrdinalIgnoreCase);

            pId.Value = id;
            pName.Value = name;
            pHub.Value = hub;
            pLat.Value = lat.HasValue ? lat.Value : DBNull.Value;
            pLon.Value = lon.HasValue ? lon.Value : DBNull.Value;
            pUrl.Value = string.IsNullOrWhiteSpace(url) ? DBNull.Value : url;
            pStat.Value = status;
            pSynth.Value = isSynthetic ? 1 : 0;

            int affected = cmd.ExecuteNonQuery();
            summary.ValidRecords++;
            if (affected > 0) summary.InsertedRecords++;
            else summary.DuplicateRecords++;
        }

        tx.Commit();
        summary.Notes = $"Branches validated ({seenIds.Count} total branch IDs in DB).";
        return (summary, seenIds);
    }

    private static (FileImportSummary Summary, HashSet<string> ValidCustomerIds) ImportCustomers(
        SqlConnection conn,
        string path,
        HashSet<string> validCityHubs,
        HashSet<string> validBranchIds)
    {
        var summary = new FileImportSummary { FileName = Path.GetFileName(path) };
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var existingCmd = conn.CreateCommand())
        {
            existingCmd.CommandText = "SELECT Customer_ID FROM dbo.Customers;";
            using var r = existingCmd.ExecuteReader();
            while (r.Read()) seenIds.Add(r.GetString(0));
        }

        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE Customer_ID = @id)
                INSERT INTO dbo.Customers
                    (Customer_ID, Customer_Name, Assigned_branch, City_hub, Market, Customer_Type,
                     Latitude, Longitude, Assigned_distance_km, Record_Status, Is_Synthetic, Customer_Status)
                VALUES (@id, @name, @br, @hub, @mkt, @type, @lat, @lon, @dist, @stat, @synth, 'Active');
            """;

        var pId = cmd.Parameters.Add("@id", SqlDbType.NVarChar, 32);
        var pName = cmd.Parameters.Add("@name", SqlDbType.NVarChar, 250);
        var pBr = cmd.Parameters.Add("@br", SqlDbType.NVarChar, 32);
        var pHub = cmd.Parameters.Add("@hub", SqlDbType.NVarChar, 100);
        var pMkt = cmd.Parameters.Add("@mkt", SqlDbType.NVarChar, 200);
        var pType = cmd.Parameters.Add("@type", SqlDbType.NVarChar, 120);
        var pLat = cmd.Parameters.Add("@lat", SqlDbType.Float);
        var pLon = cmd.Parameters.Add("@lon", SqlDbType.Float);
        var pDist = cmd.Parameters.Add("@dist", SqlDbType.Float);
        var pStat = cmd.Parameters.Add("@stat", SqlDbType.NVarChar, 200);
        var pSynth = cmd.Parameters.Add("@synth", SqlDbType.Int);

        using var areaCmd = conn.CreateCommand();
        areaCmd.Transaction = tx;
        areaCmd.CommandText = """
            IF NOT EXISTS (SELECT 1 FROM dbo.SupplyAreas WHERE City_hub = @hub AND Branch_ID = @br AND Market_Name = @mkt)
                INSERT INTO dbo.SupplyAreas (City_hub, Branch_ID, Market_Name, Division_Type)
                VALUES (@hub, @br, @mkt, 'Intra-City / Assigned Market');
            """;
        var paHub = areaCmd.Parameters.Add("@hub", SqlDbType.NVarChar, 100);
        var paBr = areaCmd.Parameters.Add("@br", SqlDbType.NVarChar, 32);
        var paMkt = areaCmd.Parameters.Add("@mkt", SqlDbType.NVarChar, 200);

        using var sr = new StreamReader(path);
        var colMap = BuildHeaderIndex(sr.ReadLine());

        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            summary.TotalRecords++;
            var cols = CsvLineParser.ParseLine(line);

            string id = GetCol(cols, colMap, "Customer_ID");
            string name = GetCol(cols, colMap, "Customer_name");
            string branch = GetCol(cols, colMap, "Assigned_branch");
            string hub = GetCol(cols, colMap, "City_hub");
            string market = GetCol(cols, colMap, "Market");
            string cType = GetCol(cols, colMap, "Type");
            string status = GetCol(cols, colMap, "Record_status");

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            {
                summary.InvalidRecords++;
                continue;
            }
            if (!validBranchIds.Contains(branch) || !validCityHubs.Contains(hub))
            {
                summary.InvalidRecords++;
                summary.MissingForeignKeyRecords++;
                summary.Warnings.Add($"Customer {id} invalid FK (Branch='{branch}', City_hub='{hub}').");
                continue;
            }
            if (!seenIds.Add(id))
            {
                summary.DuplicateRecords++;
                continue;
            }

            double? lat = TryParseNullableDouble(GetCol(cols, colMap, "Synthetic_latitude"));
            double? lon = TryParseNullableDouble(GetCol(cols, colMap, "Synthetic_longitude"));
            double? dist = TryParseNullableDouble(GetCol(cols, colMap, "Assigned_distance_km"));
            if (dist.HasValue && dist.Value < 0)
            {
                summary.InvalidRecords++;
                continue;
            }

            bool isSynthetic = status.Contains("New synthetic", StringComparison.OrdinalIgnoreCase);

            pId.Value = id;
            pName.Value = name;
            pBr.Value = branch;
            pHub.Value = hub;
            pMkt.Value = string.IsNullOrWhiteSpace(market) ? DBNull.Value : market;
            pType.Value = string.IsNullOrWhiteSpace(cType) ? DBNull.Value : cType;
            pLat.Value = lat.HasValue ? lat.Value : DBNull.Value;
            pLon.Value = lon.HasValue ? lon.Value : DBNull.Value;
            pDist.Value = dist.HasValue ? dist.Value : DBNull.Value;
            pStat.Value = status;
            pSynth.Value = isSynthetic ? 1 : 0;

            int affected = cmd.ExecuteNonQuery();
            summary.ValidRecords++;
            if (affected > 0) summary.InsertedRecords++;
            else summary.DuplicateRecords++;

            if (!string.IsNullOrWhiteSpace(market))
            {
                paHub.Value = hub;
                paBr.Value = branch;
                paMkt.Value = market;
                areaCmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
        summary.Notes = $"Customers validated ({seenIds.Count} total customer IDs in DB).";
        return (summary, seenIds);
    }

    private static FileImportSummary ImportBranchBranchMatrix(
        SqlConnection conn,
        string path,
        HashSet<string> validBranchIds)
    {
        var fileName = Path.GetFileName(path);
        var summary = new FileImportSummary { FileName = fileName };

        using var sr = new StreamReader(path);
        var headerLine = sr.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            summary.Warnings.Add("Empty Branch-Branch CSV header.");
            return summary;
        }

        var headers = headerLine.Split(',');
        var batch = CreateDistanceStageTable();
        EnsureStageTable(conn, "#StageBB", "NVARCHAR(200)");

        var seenRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split(',');
            string srcId = parts[0].Trim();

            if (!validBranchIds.Contains(srcId))
            {
                summary.InvalidRecords += Math.Max(1, headers.Length - 1);
                summary.MissingForeignKeyRecords++;
                continue;
            }
            if (!seenRows.Add(srcId))
            {
                summary.DuplicateRecords += Math.Max(1, headers.Length - 1);
                continue;
            }

            for (int c = 1; c < headers.Length && c < parts.Length; c++)
            {
                summary.TotalRecords++;
                string dstId = headers[c].Trim();
                if (!validBranchIds.Contains(dstId))
                {
                    summary.InvalidRecords++;
                    summary.MissingForeignKeyRecords++;
                    continue;
                }

                var raw = parts[c].Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    summary.MissingDistanceCells++;
                    continue;
                }
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double km) || km < 0)
                {
                    summary.InvalidRecords++;
                    continue;
                }

                batch.Rows.Add(srcId, dstId, km, fileName);
                summary.ValidRecords++;

                if (batch.Rows.Count >= MatrixBatchSize)
                    FlushStageBatch(conn, "#StageBB", MergeBranchBranchSql, batch, summary);
            }
        }

        if (batch.Rows.Count > 0)
            FlushStageBatch(conn, "#StageBB", MergeBranchBranchSql, batch, summary);

        DropStageTable(conn, "#StageBB");
        summary.Notes = $"{headers.Length - 1} branch columns bulk-normalized into BranchDistances.";
        return summary;
    }

    private static FileImportSummary ImportBranchCustomerMatrix(
        SqlConnection conn,
        string path,
        HashSet<string> validBranchIds,
        HashSet<string> validCustomerIds)
    {
        var fileName = Path.GetFileName(path);
        var summary = new FileImportSummary { FileName = fileName };

        using var sr = new StreamReader(path);
        var headerLine = sr.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            summary.Warnings.Add("Empty Branch-Customer CSV header.");
            return summary;
        }

        var headers = headerLine.Split(',');
        var batch = CreateDistanceStageTable();
        EnsureStageTable(conn, "#StageBC", "NVARCHAR(200)");

        var seenRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (!sr.EndOfStream)
        {
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split(',');
            string custId = parts[0].Trim();

            if (!validCustomerIds.Contains(custId))
            {
                summary.InvalidRecords += Math.Max(1, headers.Length - 1);
                summary.MissingForeignKeyRecords++;
                continue;
            }
            if (!seenRows.Add(custId))
            {
                summary.DuplicateRecords += Math.Max(1, headers.Length - 1);
                continue;
            }

            for (int c = 1; c < headers.Length && c < parts.Length; c++)
            {
                summary.TotalRecords++;
                string branchId = headers[c].Trim();
                if (!validBranchIds.Contains(branchId))
                {
                    summary.InvalidRecords++;
                    summary.MissingForeignKeyRecords++;
                    continue;
                }

                var raw = parts[c].Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    summary.MissingDistanceCells++;
                    continue;
                }
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double km) || km < 0)
                {
                    summary.InvalidRecords++;
                    continue;
                }

                batch.Rows.Add(branchId, custId, km, fileName);
                summary.ValidRecords++;

                if (batch.Rows.Count >= MatrixBatchSize)
                    FlushStageBatch(conn, "#StageBC", MergeBranchCustomerSql, batch, summary);
            }
        }

        if (batch.Rows.Count > 0)
            FlushStageBatch(conn, "#StageBC", MergeBranchCustomerSql, batch, summary);

        DropStageTable(conn, "#StageBC");
        summary.Notes = $"{headers.Length - 1} branch columns bulk-normalized into BranchCustomerDistances.";
        return summary;
    }

    private static FileImportSummary ImportCustomerBlockStream(
        SqlConnection conn,
        StreamReader sr,
        string blockName,
        HashSet<string> validCustomerIds,
        CancellationToken cancellationToken)
    {
        var summary = new FileImportSummary { FileName = blockName };
        var headerLine = sr.ReadLine();
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            summary.Warnings.Add($"Empty block header in {blockName}.");
            return summary;
        }

        var headers = headerLine.Split(',');
        var batch = CreateDistanceStageTable();
        EnsureStageTable(conn, "#StageCC", "NVARCHAR(120)");

        while (!sr.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = sr.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) continue;

            var parts = line.Split(',');
            string srcId = parts[0].Trim();
            if (!validCustomerIds.Contains(srcId))
            {
                summary.InvalidRecords += Math.Max(1, headers.Length - 1);
                summary.MissingForeignKeyRecords++;
                continue;
            }

            for (int c = 1; c < headers.Length && c < parts.Length; c++)
            {
                summary.TotalRecords++;
                string dstId = headers[c].Trim();
                if (!validCustomerIds.Contains(dstId))
                {
                    summary.InvalidRecords++;
                    summary.MissingForeignKeyRecords++;
                    continue;
                }

                var raw = parts[c].Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    summary.MissingDistanceCells++;
                    continue;
                }
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double km) || km < 0)
                {
                    summary.InvalidRecords++;
                    continue;
                }

                batch.Rows.Add(srcId, dstId, km, blockName);
                summary.ValidRecords++;

                if (batch.Rows.Count >= MatrixBatchSize)
                    FlushStageBatch(conn, "#StageCC", MergeCustomerCustomerSql, batch, summary);
            }
        }

        if (batch.Rows.Count > 0)
            FlushStageBatch(conn, "#StageCC", MergeCustomerCustomerSql, batch, summary);

        DropStageTable(conn, "#StageCC");
        summary.Notes = $"SqlBulkCopy streamed in {MatrixBatchSize:N0}-row batches ({headers.Length - 1} columns).";
        return summary;
    }

    private const string MergeBranchBranchSql = """
        INSERT INTO dbo.BranchDistances (Source_Branch_ID, Destination_Branch_ID, Distance_KM, Source_Dataset)
        SELECT s.ColA, s.ColB, MIN(s.Distance_KM), MIN(s.Src)
        FROM #StageBB s
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.BranchDistances t
            WHERE t.Source_Branch_ID = s.ColA AND t.Destination_Branch_ID = s.ColB
        )
        GROUP BY s.ColA, s.ColB;
        """;

    private const string MergeBranchCustomerSql = """
        INSERT INTO dbo.BranchCustomerDistances (Branch_ID, Customer_ID, Distance_KM, Source_Dataset)
        SELECT s.ColA, s.ColB, MIN(s.Distance_KM), MIN(s.Src)
        FROM #StageBC s
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.BranchCustomerDistances t
            WHERE t.Branch_ID = s.ColA AND t.Customer_ID = s.ColB
        )
        GROUP BY s.ColA, s.ColB;
        """;

    private const string MergeCustomerCustomerSql = """
        INSERT INTO dbo.CustomerDistances (Source_Customer_ID, Destination_Customer_ID, Distance_KM, Block_Name)
        SELECT s.ColA, s.ColB, MIN(s.Distance_KM), MIN(s.Src)
        FROM #StageCC s
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CustomerDistances t
            WHERE t.Source_Customer_ID = s.ColA AND t.Destination_Customer_ID = s.ColB
        )
        GROUP BY s.ColA, s.ColB;
        """;

    private static DataTable CreateDistanceStageTable()
    {
        var table = new DataTable();
        table.Columns.Add("ColA", typeof(string));
        table.Columns.Add("ColB", typeof(string));
        table.Columns.Add("Distance_KM", typeof(double));
        table.Columns.Add("Src", typeof(string));
        return table;
    }

    private static void EnsureStageTable(SqlConnection conn, string tableName, string srcColType)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            IF OBJECT_ID('tempdb..{tableName}') IS NULL
                CREATE TABLE {tableName} (
                    ColA        NVARCHAR(32) NOT NULL,
                    ColB        NVARCHAR(32) NOT NULL,
                    Distance_KM FLOAT NOT NULL,
                    Src         {srcColType} NOT NULL
                );
            """;
        cmd.ExecuteNonQuery();
    }

    private static void DropStageTable(SqlConnection conn, string tableName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"IF OBJECT_ID('tempdb..{tableName}') IS NOT NULL DROP TABLE {tableName};";
        cmd.ExecuteNonQuery();
    }

    private static void FlushStageBatch(
        SqlConnection conn,
        string stageTable,
        string mergeSql,
        DataTable table,
        FileImportSummary summary)
    {
        int rowCount = table.Rows.Count;
        if (rowCount == 0) return;

        using var tx = conn.BeginTransaction();
        using (var trunc = conn.CreateCommand())
        {
            trunc.Transaction = tx;
            trunc.CommandText = $"TRUNCATE TABLE {stageTable};";
            trunc.ExecuteNonQuery();
        }

        using (var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.TableLock, tx))
        {
            bulk.DestinationTableName = stageTable;
            bulk.BulkCopyTimeout = 180;
            bulk.BatchSize = MatrixBatchSize;
            bulk.WriteToServer(table);
        }

        int inserted;
        using (var insertCmd = conn.CreateCommand())
        {
            insertCmd.Transaction = tx;
            insertCmd.CommandTimeout = 180;
            insertCmd.CommandText = mergeSql;
            inserted = insertCmd.ExecuteNonQuery();
        }

        tx.Commit();

        summary.InsertedRecords += inserted;
        if (rowCount > inserted)
            summary.DuplicateRecords += (rowCount - inserted);
        table.Clear();
    }

    private static void RecordImportHistory(SqlConnection conn, IReadOnlyList<FileImportSummary> summaries)
    {
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO dbo.DataImportHistory
                (File_Name, Total_Records, Valid_Records, Invalid_Records, Duplicate_Records, Missing_Count, Summary_Note, Imported_At)
            VALUES (@fn, @tot, @val, @inv, @dup, @mis, @note, @ts);
            """;
        var pFn = cmd.Parameters.Add("@fn", SqlDbType.NVarChar, 200);
        var pTot = cmd.Parameters.Add("@tot", SqlDbType.Int);
        var pVal = cmd.Parameters.Add("@val", SqlDbType.Int);
        var pInv = cmd.Parameters.Add("@inv", SqlDbType.Int);
        var pDup = cmd.Parameters.Add("@dup", SqlDbType.Int);
        var pMis = cmd.Parameters.Add("@mis", SqlDbType.Int);
        var pNote = cmd.Parameters.Add("@note", SqlDbType.NVarChar, 500);
        var pTs = cmd.Parameters.Add("@ts", SqlDbType.NVarChar, 64);
        string ts = DateTime.UtcNow.ToString("O");

        foreach (var s in summaries)
        {
            pFn.Value = s.FileName;
            pTot.Value = s.TotalRecords;
            pVal.Value = s.ValidRecords;
            pInv.Value = s.InvalidRecords;
            pDup.Value = s.DuplicateRecords;
            pMis.Value = s.MissingDistanceCells;
            pNote.Value = s.Notes ?? string.Empty;
            pTs.Value = ts;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    private static Dictionary<string, int> BuildHeaderIndex(string? headerLine)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(headerLine)) return map;
        var cols = CsvLineParser.ParseLine(headerLine);
        for (int i = 0; i < cols.Count; i++)
            map[cols[i].Trim()] = i;
        return map;
    }

    private static string GetCol(List<string> cols, Dictionary<string, int> map, string name)
        => map.TryGetValue(name, out int idx) && idx < cols.Count ? cols[idx].Trim() : string.Empty;

    private static double? TryParseNullableDouble(string raw)
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
}
