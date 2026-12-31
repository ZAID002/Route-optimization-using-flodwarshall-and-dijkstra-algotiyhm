namespace PakistanRouteOptimization.Core.GraphEngine;

public enum GraphNodeType
{
    HeadOffice,
    CityHub,
    Branch,
    Customer
}

public enum GraphEdgeType
{
    HeadOfficeToBranch,
    BranchToBranch,
    BranchToCustomer,
    CustomerToCustomer
}

public enum DistanceStatus
{
    EstimatedHaversine125,
    UserConfigured,
    Unconfigured
}

public enum GraphSelectionMode
{
    ModeA_HeadOfficeToBranches,
    ModeB_BranchToBranch,
    ModeC_BranchToCustomers,
    ModeD_CustomerToCustomer,
    ModeE_CustomNetwork
}

public sealed class GraphNode
{
    public string NodeId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public GraphNodeType NodeType { get; init; }
    public string CityHub { get; init; } = string.Empty;
    public string DatabaseSourceId { get; init; } = string.Empty;
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public bool IsSynthetic { get; init; }
    public string RecordStatus { get; init; } = string.Empty;

    public override string ToString() => $"{NodeId} — {Name} ({NodeType})";
}

public sealed class GraphEdge
{
    public string SourceNodeId { get; init; } = string.Empty;
    public string DestinationNodeId { get; init; } = string.Empty;
    public double DistanceKm { get; init; }
    public GraphEdgeType EdgeType { get; init; }
    public string SourceDataset { get; init; } = string.Empty;
    public DistanceStatus DistanceStatus { get; init; }
}
