namespace PakistanRouteOptimization.UI.Models;

public enum LocationType
{
    HeadOffice,
    Branch,
    Customer
}

public enum OrderStatus
{
    Pending,
    Planned,
    InTransit,
    Delivered,
    Cancelled
}

public enum OrderPriority
{
    Low,
    Normal,
    High,
    Urgent
}

public enum VehicleType
{
    Bike,
    LoaderRickshaw,
    Pickup,
    Truck
}

public enum FuelType
{
    Petrol,
    Diesel,
    CngHybrid
}

public enum VehicleSelectionMode
{
    AutomaticRecommendation,
    ManualSelection
}

public enum RouteDestinationRule
{
    ReturnToStart,
    FinishAtSelectedDestination
}

public enum RouteStatus
{
    DraftDemo,
    Saved,
    Completed,
    Archived
}

public enum NotificationKind
{
    Info,
    Success,
    Warning,
    Error
}

public enum BranchOriginType
{
    Original,
    Synthetic
}

public enum GraphEdgeRelationshipType
{
    BranchToBranch,
    BranchToCustomer,
    CustomerToCustomer
}

public enum DatasetCategory
{
    Master,
    DistanceMatrix
}
