using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.Core.Services;

namespace PakistanRouteOptimization.Tests;

public sealed class EndToEndDistributionTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public EndToEndDistributionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PakE2ETest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = $"PakE2ETest_{Guid.NewGuid():N}";
    }

    public void Dispose()
    {
        try { new DatabaseContext(_dbPath).DropDatabaseIfExists(); } catch { }
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Booking_Vehicle_SupplyArea_And_DeliveryPlanning_PersistInSqlite()
    {
        var sampleDir = Path.Combine(_tempDir, "MiniData");
        Directory.CreateDirectory(sampleDir);
        Directory.CreateDirectory(Path.Combine(sampleDir, "Customer_customer_km_corrected"));

        File.WriteAllText(Path.Combine(sampleDir, "Cities.csv"),
            "City_ID,City_hub,Original_branches,New_branches,Total_branches,Original_customers,New_customers,Total_customers\n" +
            "CITY01,Karachi,1,0,1,2,0,2\n");
        File.WriteAllText(Path.Combine(sampleDir, "Branches.csv"),
            "Branch_ID,Published_branch_name,Approx_latitude,Approx_longitude,Source_URL,City_hub,Record_status\n" +
            "B001,Mehran Town,24.84,67.13,https://premiergroup.com.pk/network,Karachi,Original modeled branch\n");
        File.WriteAllText(Path.Combine(sampleDir, "Customers.csv"),
            "Customer_ID,Customer_name,Assigned_branch,Market,Type,Synthetic_latitude,Synthetic_longitude,Assigned_distance_km,City_hub,Record_status\n" +
            "C0001,Shop 1,B001,Mehran Town,Pharmacy,24.845,67.089,5.153,Karachi,Original synthetic customer\n" +
            "C0002,Shop 2,B001,Mehran Town,Grocery,24.807,67.144,4.858,Karachi,Original synthetic customer\n");
        File.WriteAllText(Path.Combine(sampleDir, "Branch_branch_km_1.csv"), "Branch_ID,B001\nB001,0\n");
        File.WriteAllText(Path.Combine(sampleDir, "Branch_customer_km_1.csv"), "Customer_ID,B001\nC0001,5.153\nC0002,4.858\n");
        File.WriteAllText(Path.Combine(sampleDir, "Customer_customer_km_corrected", "b01.csv"),
            "Customer_ID,C0001,C0002\nC0001,0,8.200\nC0002,8.200,0\n");

        var ctx = new DatabaseContext(_dbPath);
        Assert.True(new CsvImportService(ctx).ImportAll(sampleDir).Success);

        var distrib = new DistributionRepository(ctx);
        var areas = distrib.GetSupplyAreas("Karachi");
        Assert.Single(areas);
        Assert.Equal(2, areas[0].CustomerCount);

        var van = new Vehicle
        {
            VehicleId = "VAN-01",
            VehicleName = "Configured Van 1",
            VehicleType = "Van",
            MileageKmPerLitre = 10.0,
            FuelCapacityLitres = 55.0,
            AvailabilityStatus = "Available"
        };
        distrib.UpsertVehicle(van);

        var b1 = new Booking { BookingId = "BK-1", CustomerId = "C0001", AssignedBranchId = "B001", OrderDetails = "Paint boxes" };
        var b2 = new Booking { BookingId = "BK-2", CustomerId = "C0002", AssignedBranchId = "B001", OrderDetails = "Pharmacy stock" };
        distrib.UpsertBooking(b1);
        distrib.UpsertBooking(b2);

        var planner = new DeliveryPlanningService(ctx);
        var plan = planner.BuildAndSavePlan("PLAN-1", "B001", new[] { b1, b2 }, van);

        // B001 -> C0001 (5.153) + C0001 -> C0002 (8.200) = 13.353 km; 13.353 / 10 = 1.34 L
        Assert.Equal(13.353, plan.TotalEstimatedKm, 3);
        Assert.Equal(1.34, plan.EstimatedFuelLitres);
        Assert.Single(distrib.GetDeliveryPlans());
    }

    [Fact]
    public void Comparison_OnActualBranches75x75_MatchesDijkstraAndFloydWarshall()
    {
        var dataDir = LocateWorkspaceDataDir();
        var ctx = new DatabaseContext(_dbPath);
        new DatabaseInitializer(ctx).Initialize();

        // Import Cities + Branches + BranchDistances via partial mini-copy without waiting for 2.25M customer matrix
        var quickDir = Path.Combine(_tempDir, "QuickBranchOnly");
        Directory.CreateDirectory(quickDir);
        Directory.CreateDirectory(Path.Combine(quickDir, "Customer_customer_km_corrected"));
        File.Copy(Path.Combine(dataDir, "Cities.csv"), Path.Combine(quickDir, "Cities.csv"));
        File.Copy(Path.Combine(dataDir, "Branches.csv"), Path.Combine(quickDir, "Branches.csv"));
        File.Copy(Path.Combine(dataDir, "Branch_branch_km (1).csv"), Path.Combine(quickDir, "Branch_branch_km_1.csv"));
        File.WriteAllText(Path.Combine(quickDir, "Customers.csv"),
            "Customer_ID,Customer_name,Assigned_branch,Market,Type,Synthetic_latitude,Synthetic_longitude,Assigned_distance_km,City_hub,Record_status\n");
        File.WriteAllText(Path.Combine(quickDir, "Branch_customer_km_1.csv"), "Customer_ID,B001\n");

        Assert.True(new CsvImportService(ctx).ImportAll(quickDir).Success);

        var graphService = new GraphService(ctx);
        // Use sparse 3-nearest-neighbors per branch so multi-hop paths differ from direct edges!
        var graph = graphService.BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeB_BranchToBranch,
            IncludeBranchToBranchEdges = true,
            MaxNeighborsPerNode = 3
        });

        Assert.Equal(75, graph.Graph.VertexCount);

        var comp = new AlgorithmComparisonService();
        var res = comp.Compare(graph.Graph, "B001", "B051", floydMaxVertices: 100);
        Assert.True(res.DistancesMatch);
        Assert.True(res.DijkstraReachable);
        Assert.True(res.DijkstraDistanceKm > 0);
    }

    [Fact]
    public void HierarchicalTourService_OptionB_VisitsCustomersAndHandsOffDirectly_MatchingDijkstraAndFloydWarshall()
    {
        var sampleDir = Path.Combine(_tempDir, "OptionBData");
        Directory.CreateDirectory(sampleDir);
        Directory.CreateDirectory(Path.Combine(sampleDir, "Customer_customer_km_corrected"));

        File.WriteAllText(Path.Combine(sampleDir, "Cities.csv"),
            "City_ID,City_hub,Original_branches,New_branches,Total_branches,Original_customers,New_customers,Total_customers\n" +
            "CITY01,Karachi,2,0,2,3,0,3\n");
        File.WriteAllText(Path.Combine(sampleDir, "Branches.csv"),
            "Branch_ID,Published_branch_name,Approx_latitude,Approx_longitude,Source_URL,City_hub,Record_status\n" +
            "B001,Mehran Town,24.84,67.13,https://premiergroup.com.pk/network,Karachi,Original modeled branch\n" +
            "B002,F.B Area,24.92,67.06,https://premiergroup.com.pk/network,Karachi,Original modeled branch\n");
        File.WriteAllText(Path.Combine(sampleDir, "Customers.csv"),
            "Customer_ID,Customer_name,Assigned_branch,Market,Type,Synthetic_latitude,Synthetic_longitude,Assigned_distance_km,City_hub,Record_status\n" +
            "C0001,Shop 1,B001,Mehran Town,Pharmacy,24.845,67.089,4.0,Karachi,Original synthetic customer\n" +
            "C0002,Shop 2,B001,Mehran Town,Grocery,24.850,67.095,9.0,Karachi,Original synthetic customer\n" +
            "C0003,Shop 3,B002,F.B Area,Pharmacy,24.922,67.062,3.0,Karachi,Original synthetic customer\n");
        File.WriteAllText(Path.Combine(sampleDir, "Branch_branch_km_1.csv"),
            "Branch_ID,B001,B002\nB001,0,15.0\nB002,15.0,0\n");
        File.WriteAllText(Path.Combine(sampleDir, "Branch_customer_km_1.csv"),
            "Customer_ID,B001,B002\nC0001,4.0,14.0\nC0002,9.0,5.0\nC0003,16.0,3.0\n");
        File.WriteAllText(Path.Combine(sampleDir, "Customer_customer_km_corrected", "b01.csv"),
            "Customer_ID,C0001,C0002,C0003\nC0001,0,2.5,12.0\nC0002,2.5,0,7.0\nC0003,12.0,7.0,0\n");

        var ctx = new DatabaseContext(_dbPath);
        Assert.True(new CsvImportService(ctx).ImportAll(sampleDir).Success);

        var distRepo = new DistanceRepository(ctx);
        distRepo.UpsertHeadOfficeConnection(new HeadOfficeConnection
        {
            HeadOfficeId = "HO-001", BranchId = "B001", DistanceKm = 10.0, DistanceSource = "Test"
        });
        distRepo.UpsertHeadOfficeConnection(new HeadOfficeConnection
        {
            HeadOfficeId = "HO-001", BranchId = "B002", DistanceKm = 12.0, DistanceSource = "Test"
        });

        var macroGraph = new GraphService(ctx).BuildSubgraph(new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeA_HeadOfficeToBranches,
            BranchIds = new List<string> { "B001", "B002" },
            IncludeHeadOffice = true,
            IncludeBranchToBranchEdges = true
        });

        var service = new HierarchicalTourService(ctx);
        var result = service.PlanOptionBTour(
            macroGraph.Graph,
            "HO-001",
            outboundBranchIds: new[] { "B001" },
            returnOnlyBranchIds: new[] { "B002" },
            strictBypassReturnNodesOnOutbound: true);

        Assert.True(result.IsFeasible);
        Assert.True(result.AllLegsMatchBetweenAlgorithms);
        Assert.Equal(2, result.TotalBranchesVisited);
        Assert.Equal(3, result.TotalCustomersVisited);
        Assert.Equal(result.TotalDijkstraDistanceKm, result.TotalFloydWarshallDistanceKm!.Value, 3);

        // Verify Option B Direct Handoff: C0002 (last customer of B001) goes directly to B002 (5.0 km), NOT backtracking to B001!
        var handoffLeg = result.Legs.Single(l => l.Scope == "Direct Handoff");
        Assert.Equal("C0002", handoffLeg.FromNodeId);
        Assert.Equal("B002", handoffLeg.ToNodeId);
        Assert.Equal(5.0, handoffLeg.DijkstraDistanceKm, 3);

        // Total: HO->B001 (10) + B001->C0001 (4) + C0001->C0002 (2.5) + C0002->B002 (5) + B002->C0003 (3) + C0003->B002->HO (3+12=15) = 39.5
        Assert.Equal(39.5, result.TotalDijkstraDistanceKm, 3);

        // Also verify One-Way Option B (returnToHeadOffice: false) stops cleanly at C0003 without Return to H.O.
        var oneWay = service.PlanOptionBTour(
            macroGraph.Graph,
            "HO-001",
            outboundBranchIds: new[] { "B001", "B002" },
            returnOnlyBranchIds: Array.Empty<string>(),
            strictBypassReturnNodesOnOutbound: true,
            returnToHeadOffice: false);

        Assert.True(oneWay.IsFeasible);
        Assert.True(oneWay.AllLegsMatchBetweenAlgorithms);
        Assert.DoesNotContain(oneWay.Legs, l => l.Phase == "Return to H.O.");
        Assert.Equal("C0003", oneWay.Legs.Last().ToNodeId);
        Assert.Equal(new[] { "HO-001", "B001", "B002" }, oneWay.MacroBranchSequence);
        // 10 + 4 + 2.5 + 5 + 3 = 24.5 km (no +15 back to H.O.)
        Assert.Equal(24.5, oneWay.TotalDijkstraDistanceKm, 3);
        Assert.Equal(24.5, oneWay.TotalFloydWarshallDistanceKm!.Value, 3);

        // Verify FloydWarshallOnly mode for Return Option B tour (runs Floyd-Warshall on both Outbound & Return)
        var fwTour = service.PlanOptionBTour(
            macroGraph.Graph,
            "HO-001",
            outboundBranchIds: new[] { "B001" },
            returnOnlyBranchIds: new[] { "B002" },
            strictBypassReturnNodesOnOutbound: true,
            returnToHeadOffice: true,
            algorithmMode: RouteAlgorithmMode.FloydWarshallOnly);

        Assert.True(fwTour.IsFeasible);
        Assert.Equal(0, fwTour.TotalDijkstraTimeMs);
        Assert.True(fwTour.TotalFloydWarshallTimeMs > 0);
        Assert.Equal(39.5, fwTour.EffectiveTotalDistanceKm, 3);
        Assert.All(fwTour.Legs, l =>
        {
            Assert.Equal("Floyd-Warshall", l.Status);
            Assert.Null(l.DijkstraDisplayDistanceKm);
            Assert.NotNull(l.FloydWarshallDistanceKm);
            Assert.Equal(l.FloydWarshallDistanceKm!.Value, l.EffectiveDistanceKm!.Value, 3);
            Assert.True(l.EffectiveDistanceKm!.Value > 0);
        });

        var fwCustomerLeg = fwTour.Legs.Single(l => l.Scope == "Customer Visit" && l.FromNodeId == "C0001" && l.ToNodeId == "C0002");
        Assert.Equal(2.5, fwCustomerLeg.EffectiveDistanceKm!.Value, 3);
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
        throw new DirectoryNotFoundException("Could not locate Data directory.");
    }
}
