using System.Windows;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI;

/// <summary>
/// Application composition root connecting all 18 screens to MS SQL (MS SQL PakistanDistribution).
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var workspace = new AppWorkspaceService();
        INavigationService navigationService = new NavigationService();
        var dialogService = new DialogService();

        var mainVm = new MainWindowViewModel(navigationService, dialogService, workspace);
        mainVm.RegisterScreen(new DashboardViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new CityManagementViewModel(workspace, navigationService));
        mainVm.RegisterScreen(new BranchManagementViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new CustomerManagementViewModel(workspace));
        mainVm.RegisterScreen(new DatabaseImportViewModel(workspace, dialogService));
        mainVm.RegisterScreen(new DistanceMatrixViewerViewModel(workspace));
        mainVm.RegisterScreen(new GraphExplorerViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new NetworkSelectionViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new DijkstraViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new FloydWarshallViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new ComparisonViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new HeadOfficeRoutePlannerViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new FullSupplyTourViewModel(workspace, navigationService, dialogService));
        mainVm.RegisterScreen(new BookingManagementViewModel(workspace, dialogService));
        mainVm.RegisterScreen(new SupplyAreaViewModel(workspace));
        mainVm.RegisterScreen(new VehicleManagementViewModel(workspace, dialogService));
        mainVm.RegisterScreen(new DeliveryPlanningViewModel(workspace, dialogService));
        mainVm.RegisterScreen(new ReportsHistoryViewModel(workspace, dialogService));
        mainVm.RegisterScreen(new HeadOfficeConfigViewModel(workspace, dialogService));
        mainVm.RegisterScreen(new SettingsViewModel(workspace, dialogService));

        navigationService.NavigateTo(AppScreen.Dashboard);

        var window = new MainWindow
        {
            DataContext = mainVm
        };
        MainWindow = window;
        window.Show();
    }
}
