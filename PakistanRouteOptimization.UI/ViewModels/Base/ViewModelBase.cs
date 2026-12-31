namespace PakistanRouteOptimization.UI.ViewModels.Base;

/// <summary>
/// Navigation screen identifiers for the 18 application screens.
/// </summary>
public enum AppScreen
{
    Dashboard,
    CityManagement,
    BranchManagement,
    CustomerManagement,
    DatabaseImportValidation,
    DistanceMatrixViewer,
    GraphExplorer,
    NetworkSelection,
    DijkstraAlgorithm,
    FloydWarshallAlgorithm,
    AlgorithmComparison,
    HeadOfficeRoutePlanner,
    FullSupplyTour,
    BookingManagement,
    SupplyAreaManagement,
    VehicleManagement,
    DeliveryPlanning,
    ReportsHistory,
    HeadOfficeConfiguration,
    Settings
}

/// <summary>
/// Base class for all top-level screen ViewModels.
/// </summary>
public abstract class ViewModelBase : ObservableObject
{
    public abstract AppScreen ScreenId { get; }
    public abstract string PageTitle { get; }
    public abstract string Breadcrumb { get; }
    public virtual string Subtitle => string.Empty;

    public virtual void OnNavigatedTo()
    {
    }
}
