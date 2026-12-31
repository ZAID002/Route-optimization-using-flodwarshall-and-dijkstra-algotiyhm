using PakistanRouteOptimization.Core.DataAccess;

namespace PakistanRouteOptimization.Tests;

public sealed class DatabaseImportTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public DatabaseImportTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PakDistTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = $"PakDistTest_{Guid.NewGuid():N}";
    }

    public void Dispose()
    {
        try { new DatabaseContext(_dbPath).DropDatabaseIfExists(); } catch { }
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { /* ignore temp cleanup lock */ }
        }
    }

    private static string LocateWorkspaceDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "Data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "Cities.csv")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate workspace Data directory.");
    }

    [Fact]
    public void DatabaseInitializer_CreatesSchema_WithUnconfiguredHeadOffice()
    {
        var ctx = new DatabaseContext(_dbPath);
        new DatabaseInitializer(ctx).Initialize();

        var distRepo = new DistanceRepository(ctx);
        var ho = distRepo.GetHeadOfficeProfile();
        var conns = distRepo.GetHeadOfficeConnections();

        Assert.False(ho.IsConfigured);
        Assert.Null(ho.Latitude);
        Assert.Null(ho.Longitude);
        Assert.Empty(conns);
    }

    [Fact]
    public void CsvImportService_ImportsActualData_WithExactCounts_AndPreventsDuplicates()
    {
        var dataDir = LocateWorkspaceDataDir();
        var ctx = new DatabaseContext(_dbPath);
        var importer = new CsvImportService(ctx);

        // First import of full real dataset (20 cities, 75 branches, 1,500 customers, 16 matrix blocks)
        var report = importer.ImportAll(dataDir);

        Assert.True(report.Success, string.Join("; ", report.Errors));
        Assert.Equal(0, report.TotalInvalidRecords);
        Assert.Equal(0, report.TotalMissingDistanceCells);

        var cityRepo = new CityRepository(ctx);
        var branchRepo = new BranchRepository(ctx);
        var custRepo = new CustomerRepository(ctx);
        var distRepo = new DistanceRepository(ctx);
        var distribRepo = new DistributionRepository(ctx);

        Assert.Equal(20, cityRepo.GetCount());
        Assert.Equal(75, branchRepo.GetCount());
        Assert.Equal(1500, custRepo.GetCount());
        Assert.Equal(5625, distRepo.GetBranchDistanceCount());
        Assert.Equal(112500, distRepo.GetBranchCustomerDistanceCount());
        Assert.Equal(2250000, distRepo.GetCustomerDistanceCount());

        // Verify metadata & original/synthetic flags
        var meta = distribRepo.GetDatasetMetadata();
        Assert.Equal("20261130", meta["Seed"]);
        Assert.Equal(66, branchRepo.GetAll(isSynthetic: false).Count);
        Assert.Equal(9, branchRepo.GetAll(isSynthetic: true).Count);
        Assert.Equal(1320, custRepo.Query(isSynthetic: false).Count);
        Assert.Equal(180, custRepo.Query(isSynthetic: true).Count);

        // Verify subset distance query & Assigned_distance_km parity
        var c1 = custRepo.GetById("C0001")!;
        Assert.Equal("B001", c1.AssignedBranch);
        Assert.Equal(5.153, distRepo.GetBranchCustomerDistance("B001", "C0001")!.Value, 3);
        Assert.Equal(c1.AssignedDistanceKm!.Value, distRepo.GetBranchCustomerDistance("B001", "C0001")!.Value, 3);

        var ccEdges = distRepo.GetCustomerDistancesForSubset(new[] { "C0001", "C0002", "C1500" });
        Assert.Equal(6, ccEdges.Count); // 3 * 2 directed pairs

        // Second import must prevent duplicates
        var repeatReport = importer.ImportAll(dataDir);
        Assert.True(repeatReport.Success);
        Assert.True(repeatReport.TotalDuplicateRecords > 0);
        Assert.Equal(20, cityRepo.GetCount());
        Assert.Equal(75, branchRepo.GetCount());
        Assert.Equal(1500, custRepo.GetCount());
        Assert.Equal(2250000, distRepo.GetCustomerDistanceCount());
    }

    [Fact]
    public void CsvImportService_RejectsInvalidForeignKeys_NegativeAndMissingDistances()
    {
        var sampleDir = Path.Combine(_tempDir, "BadSampleData");
        Directory.CreateDirectory(sampleDir);
        Directory.CreateDirectory(Path.Combine(sampleDir, "Customer_customer_km_corrected"));

        File.WriteAllText(Path.Combine(sampleDir, "Cities.csv"),
            "City_ID,City_hub,Original_branches,New_branches,Total_branches,Original_customers,New_customers,Total_customers\n" +
            "CITY01,Karachi,1,0,1,1,0,1\n");

        File.WriteAllText(Path.Combine(sampleDir, "Branches.csv"),
            "Branch_ID,Published_branch_name,Approx_latitude,Approx_longitude,Source_URL,City_hub,Record_status\n" +
            "B001,Mehran Town,24.84,67.13,https://example.com,Karachi,Original modeled branch\n" +
            "B999,Bad City Branch,24.84,67.13,,UnknownCity,New synthetic branch\n");

        File.WriteAllText(Path.Combine(sampleDir, "Customers.csv"),
            "Customer_ID,Customer_name,Assigned_branch,Market,Type,Synthetic_latitude,Synthetic_longitude,Assigned_distance_km,City_hub,Record_status\n" +
            "C0001,Shop 1,B001,Mehran Town,Pharmacy,24.84,67.08,5.153,Karachi,Original synthetic customer\n" +
            "C9999,Bad FK Shop,B888,Nowhere,Pharmacy,24.84,67.08,5.0,Karachi,New synthetic customer\n");

        File.WriteAllText(Path.Combine(sampleDir, "Branch_branch_km_1.csv"),
            "Branch_ID,B001\nB001,0.000\n");

        File.WriteAllText(Path.Combine(sampleDir, "Branch_customer_km_1.csv"),
            "Customer_ID,B001\nC0001,-3.5\n");

        File.WriteAllText(Path.Combine(sampleDir, "Customer_customer_km_corrected", "block_01.csv"),
            "Customer_ID,C0001\nC0001,\n");

        var ctx = new DatabaseContext(_dbPath);
        var report = new CsvImportService(ctx).ImportAll(sampleDir);

        Assert.True(report.Success);
        Assert.Equal(1, new BranchRepository(ctx).GetCount()); // B999 rejected
        Assert.Equal(1, new CustomerRepository(ctx).GetCount()); // C9999 rejected
        Assert.Null(new DistanceRepository(ctx).GetBranchCustomerDistance("B001", "C0001")); // negative rejected
        Assert.Null(new DistanceRepository(ctx).GetCustomerDistance("C0001", "C0001")); // missing cell NOT converted to 0
        Assert.Equal(1, report.TotalMissingDistanceCells);
    }
}
