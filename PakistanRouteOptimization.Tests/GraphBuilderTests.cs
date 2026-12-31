using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Tests;

public sealed class GraphBuilderTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;
    private readonly DatabaseContext _ctx;

    public GraphBuilderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PakGraphTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = $"PakGraphTest_{Guid.NewGuid():N}";
        _ctx = new DatabaseContext(_dbPath);
        SeedCompactSqliteDataset();
    }

    public void Dispose()
    {
        try { _ctx.DropDatabaseIfExists(); } catch { }
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    private void SeedCompactSqliteDataset()
    {
        var sampleDir = Path.Combine(_tempDir, "SeedData");
        Directory.CreateDirectory(sampleDir);
        Directory.CreateDirectory(Path.Combine(sampleDir, "Customer_customer_km_corrected"));

        File.WriteAllText(Path.Combine(sampleDir, "Cities.csv"),
            "City_ID,City_hub,Original_branches,New_branches,Total_branches,Original_customers,New_customers,Total_customers\n" +
            "CITY01,Karachi,2,0,2,2,0,2\n" +
            "CITY09,Lahore,1,1,2,1,1,2\n");

        File.WriteAllText(Path.Combine(sampleDir, "Branches.csv"),
            "Branch_ID,Published_branch_name,Approx_latitude,Approx_longitude,Source_URL,City_hub,Record_status\n" +
            "B001,Mehran Town,24.84,67.13,https://premiergroup.com.pk/network,Karachi,Original modeled branch\n" +
            "B002,F.B Area,24.93,67.07,https://premiergroup.com.pk/network,Karachi,Original modeled branch\n" +
            "B051,Lahore,31.52,74.35,https://premiergroup.com.pk/network,Lahore,Original modeled branch\n" +
            "B069,Lahore extension B069,31.475,74.32,,Lahore,New synthetic branch; not verified Premier location\n");

        File.WriteAllText(Path.Combine(sampleDir, "Customers.csv"),
            "Customer_ID,Customer_name,Assigned_branch,Market,Type,Synthetic_latitude,Synthetic_longitude,Assigned_distance_km,City_hub,Record_status\n" +
            "C0001,Shop 1,B001,Mehran Town,Pharmacy,24.845,67.089,5.153,Karachi,Original synthetic customer\n" +
            "C0002,Shop 2,B001,Mehran Town,Grocery,24.807,67.144,4.858,Karachi,Original synthetic customer\n" +
            "C0021,Shop 3,B002,F.B Area,Supermarket,24.930,67.059,1.348,Karachi,Original synthetic customer\n" +
            "C1400,Shop 4,B069,Lahore Ext,Cosmetics retailer,31.480,74.330,2.100,Lahore,New synthetic customer\n");

        File.WriteAllText(Path.Combine(sampleDir, "Branch_branch_km_1.csv"),
            "Branch_ID,B001,B002,B051,B069\n" +
            "B001,0,14.619,1275.0,1270.0\n" +
            "B002,14.619,0,1268.0,1263.0\n" +
            "B051,1275.0,1268.0,0,7.500\n" +
            "B069,1270.0,1263.0,7.500,0\n");

        File.WriteAllText(Path.Combine(sampleDir, "Branch_customer_km_1.csv"),
            "Customer_ID,B001,B002,B051,B069\n" +
            "C0001,5.153,12.100,1278.0,1273.0\n" +
            "C0002,4.858,15.400,1279.0,1274.0\n" +
            "C0021,15.800,1.348,1269.0,1264.0\n" +
            "C1400,1271.0,1265.0,8.200,2.100\n");

        File.WriteAllText(Path.Combine(sampleDir, "Customer_customer_km_corrected", "block_01.csv"),
            "Customer_ID,C0001,C0002,C0021,C1400\n" +
            "C0001,0,8.200,12.400,1275.5\n" +
            "C0002,8.200,0,16.100,1276.0\n" +
            "C0021,12.400,16.100,0,1266.0\n" +
            "C1400,1275.5,1276.0,1266.0,0\n");

        var report = new CsvImportService(_ctx).ImportAll(sampleDir);
        Assert.True(report.Success);
    }

    [Fact]
    public void ModeA_HeadOfficeWithoutConnections_LeavesHeadOfficeDisconnectedWithWarning()
    {
        var service = new GraphService(_ctx);
        var graph = service.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeA_HeadOfficeToBranches,
            BranchIds = ["B001", "B002"]
        });

        Assert.Equal(3, graph.Graph.VertexCount); // HO-001, B001, B002
        Assert.NotEmpty(graph.Warnings);

        var conn = service.AnalyzeConnectivity(graph, "HO-001");
        Assert.False(conn.IsFullyConnected);
        Assert.Equal(1, conn.ReachableCount); // only HO-001 itself
        Assert.Contains("B001", conn.UnreachableNodeIds);
        Assert.Contains("B002", conn.UnreachableNodeIds);
    }

    [Fact]
    public void ModeA_HeadOfficeWithConfiguredConnections_ConnectsNetwork()
    {
        var distRepo = new DistanceRepository(_ctx);
        distRepo.SaveHeadOfficeProfile(new HeadOfficeProfile
        {
            HeadOfficeId = "HO-001",
            Name = "Central H.O.",
            CityHub = "Karachi",
            IsConfigured = true
        });
        distRepo.UpsertHeadOfficeConnection(new HeadOfficeConnection
        {
            HeadOfficeId = "HO-001",
            BranchId = "B001",
            DistanceKm = 6.5,
            DistanceSource = "User Entry"
        });

        var service = new GraphService(_ctx);
        var graph = service.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeA_HeadOfficeToBranches,
            BranchIds = ["B001", "B002"],
            IncludeBranchToBranchEdges = true
        });

        var conn = service.AnalyzeConnectivity(graph, "HO-001");
        Assert.True(conn.IsFullyConnected);
        Assert.Equal(3, conn.ReachableCount);
    }

    [Fact]
    public void ModeC_And_ModeD_And_MatrixBuilder_WorkFromSqlite()
    {
        var service = new GraphService(_ctx);

        // Mode C: Karachi -> B001 -> assigned customers
        var modeC = service.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeC_BranchToCustomers,
            CityHubFilter = "Karachi",
            BranchIds = ["B001"],
            IncludeBranchToCustomerEdges = true,
            IncludeCustomerToCustomerEdges = true
        });
        Assert.Equal(3, modeC.Graph.VertexCount); // B001, C0001, C0002
        Assert.True(service.AnalyzeConnectivity(modeC, "B001").IsFullyConnected);

        // Mode D: Customer to Customer
        var modeD = service.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeD_CustomerToCustomer,
            CustomerIds = ["C0001", "C0002", "C1400"],
            IncludeCustomerToCustomerEdges = true
        });
        Assert.Equal(3, modeD.Graph.VertexCount);

        var mat = service.BuildMatrix(modeD);
        Assert.Equal(3, mat.VertexCount);
        int i0 = mat.IndexById["C0001"];
        int i1 = mat.IndexById["C0002"];
        Assert.Equal(0.0, mat.Matrix[i0, i0]);
        Assert.Equal(8.200, mat.Matrix[i0, i1], 3);

        // Disconnected Custom Network (no edges enabled)
        var disconnected = service.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeE_CustomNetwork,
            BranchIds = ["B001", "B051"],
            IncludeBranchToBranchEdges = false
        });
        var matDisc = service.BuildMatrix(disconnected);
        Assert.True(double.IsPositiveInfinity(matDisc.Matrix[matDisc.IndexById["B001"], matDisc.IndexById["B051"]]));
    }
}
