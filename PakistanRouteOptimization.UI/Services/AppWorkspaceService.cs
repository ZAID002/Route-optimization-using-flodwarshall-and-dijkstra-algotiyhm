using System.IO;
using PakistanRouteOptimization.Core.Algorithms;
using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.GraphEngine;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.Core.Services;

namespace PakistanRouteOptimization.UI.Services;

/// <summary>
/// Central MS SQL Server-backed application state & service locator shared across all MVVM screens.
/// Connects to local .\SQLEXPRESS01 (PakistanDistribution) or user-configured SQL Server instance.
/// </summary>
public sealed class AppWorkspaceService
{
    private const string ConfigFileName = "mssql_config.txt";

    public DatabaseContext DbContext { get; private set; } = null!;
    public DatabaseInitializer DbInitializer { get; private set; } = null!;
    public CsvImportService ImportService { get; private set; } = null!;
    public CityRepository Cities { get; private set; } = null!;
    public BranchRepository Branches { get; private set; } = null!;
    public CustomerRepository Customers { get; private set; } = null!;
    public DistanceRepository Distances { get; private set; } = null!;
    public DistributionRepository Distribution { get; private set; } = null!;
    public GraphService GraphService { get; private set; } = null!;
    public DijkstraAlgorithm Dijkstra { get; }
    public FloydWarshallAlgorithm FloydWarshall { get; }
    public AlgorithmComparisonService Comparison { get; }
    public RoundTripRouteService RoundTrip { get; }
    public HierarchicalTourService HierarchicalTour { get; private set; } = null!;
    public VehicleRecommendationService VehicleAdvisor { get; }
    public DeliveryPlanningService DeliveryPlanning { get; private set; } = null!;

    public string DefaultDataDirectory { get; }

    public GraphSelectionCriteria ActiveCriteria { get; set; }
    public NetworkGraph? ActiveGraph { get; private set; }
    public string? HighlightedSourceId { get; set; }
    public string? HighlightedDestinationId { get; set; }
    public HashSet<string> HighlightedPathNodes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> HighlightedPathEdges { get; } = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? DatabaseChanged;
    public event EventHandler? ActiveGraphChanged;

    public AppWorkspaceService()
    {
        DefaultDataDirectory = LocateDataDirectory();
        Dijkstra = new DijkstraAlgorithm();
        FloydWarshall = new FloydWarshallAlgorithm();
        Comparison = new AlgorithmComparisonService();
        RoundTrip = new RoundTripRouteService();
        VehicleAdvisor = new VehicleRecommendationService();

        ActiveCriteria = new GraphSelectionCriteria
        {
            Mode = GraphSelectionMode.ModeB_BranchToBranch,
            CityHubFilter = "Karachi",
            IncludeBranchToBranchEdges = true,
            IncludeBranchToCustomerEdges = true,
            IncludeCustomerToCustomerEdges = false
        };

        var (server, database) = LoadSavedConnection();
        ConnectTo(server, database, persistConfig: false);
    }

    public void ConnectTo(string serverName, string databaseName, bool persistConfig = true)
    {
        DbContext = new DatabaseContext(serverName, databaseName);
        DbInitializer = new DatabaseInitializer(DbContext);
        DbInitializer.Initialize();

        ImportService = new CsvImportService(DbContext);
        Cities = new CityRepository(DbContext);
        Branches = new BranchRepository(DbContext);
        Customers = new CustomerRepository(DbContext);
        Distances = new DistanceRepository(DbContext);
        Distribution = new DistributionRepository(DbContext);
        GraphService = new GraphService(DbContext);
        HierarchicalTour = new HierarchicalTourService(DbContext);
        DeliveryPlanning = new DeliveryPlanningService(DbContext);

        if (persistConfig)
            SaveConnectionConfig(serverName, databaseName);

        NotifyDatabaseChanged();
        RebuildActiveGraph();
    }

    public void NotifyDatabaseChanged() => DatabaseChanged?.Invoke(this, EventArgs.Empty);

    public NetworkGraph RebuildActiveGraph(bool clearHighlights = true)
    {
        if (clearHighlights)
        {
            HighlightedPathNodes.Clear();
            HighlightedPathEdges.Clear();
        }

        ActiveGraph = GraphService.BuildSubgraph(ActiveCriteria);
        ActiveGraphChanged?.Invoke(this, EventArgs.Empty);
        return ActiveGraph;
    }

    public void SetHighlightedPath(string sourceId, string destId, IReadOnlyList<string> pathSequence)
    {
        HighlightedSourceId = sourceId;
        HighlightedDestinationId = destId;
        HighlightedPathNodes.Clear();
        HighlightedPathEdges.Clear();

        for (int i = 0; i < pathSequence.Count; i++)
        {
            HighlightedPathNodes.Add(pathSequence[i]);
            if (i + 1 < pathSequence.Count)
            {
                HighlightedPathEdges.Add($"{pathSequence[i]}->{pathSequence[i + 1]}");
                HighlightedPathEdges.Add($"{pathSequence[i + 1]}->{pathSequence[i]}");
            }
        }

        ActiveGraphChanged?.Invoke(this, EventArgs.Empty);
    }

    public int GetFloydWarshallMaxVertices()
    {
        var raw = Distribution.GetSetting("FloydWarshallMaxVertices");
        return int.TryParse(raw, out int v) && v >= 5 ? v : FloydWarshallAlgorithm.DefaultMaxVerticesLimit;
    }

    public VehicleCostEstimate EvaluateRouteVehicleCost(
        double routeDistanceKm,
        string? cargoVolumeText,
        string? manualVehicleId = null)
    {
        double? vol = double.TryParse(cargoVolumeText, out double v) && v > 0 ? v : null;
        var fleet = Distribution.GetVehicles();
        var prices = Distribution.GetFuelPricesPkr();
        return VehicleAdvisor.RecommendAndEstimate(routeDistanceKm, vol, fleet, prices, manualVehicleId);
    }

    private (string Server, string Database) LoadSavedConnection()
    {
        string? cfgPath = ResolveConfigPath(mustExist: true);
        if (cfgPath is not null)
        {
            var lines = File.ReadAllLines(cfgPath);
            string srv = lines.Length > 0 && !string.IsNullOrWhiteSpace(lines[0]) ? lines[0].Trim() : DatabaseContext.DefaultServerName;
            string db = lines.Length > 1 && !string.IsNullOrWhiteSpace(lines[1]) ? lines[1].Trim() : DatabaseContext.DefaultDatabaseName;
            return (srv, db);
        }
        return (DatabaseContext.DefaultServerName, DatabaseContext.DefaultDatabaseName);
    }

    private void SaveConnectionConfig(string server, string database)
    {
        string path = ResolveConfigPath(mustExist: false)!;
        File.WriteAllLines(path, [server.Trim(), database.Trim()]);
    }

    private string? ResolveConfigPath(bool mustExist)
    {
        string[] candidates = !string.IsNullOrEmpty(DefaultDataDirectory)
            ? [Path.Combine(Path.GetDirectoryName(DefaultDataDirectory)!, ConfigFileName), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName)]
            : [Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName)];

        if (mustExist)
            return candidates.FirstOrDefault(File.Exists);
        return candidates[0];
    }

    private static string LocateDataDirectory()
    {
        foreach (string startPath in new[] { AppDomain.CurrentDomain.BaseDirectory, Environment.CurrentDirectory })
        {
            if (string.IsNullOrWhiteSpace(startPath)) continue;
            var dir = new DirectoryInfo(startPath);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "Data");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "Cities.csv")))
                    return candidate;
                dir = dir.Parent;
            }
        }
        return string.Empty;
    }
}
