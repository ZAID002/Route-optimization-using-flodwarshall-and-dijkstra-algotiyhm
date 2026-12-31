using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

/// <summary>
/// Shell ViewModel coordinating the 18-screen sidebar navigation, top header, and toast notifications.
/// </summary>
public sealed class MainWindowViewModel : ObservableObject
{
    private readonly INavigationService _navigationService;
    private readonly IDialogService _dialogService;
    private readonly AppWorkspaceService _workspace;
    private readonly Dictionary<AppScreen, ViewModelBase> _screens = new();
    private readonly DispatcherTimer _toastTimer;

    private ViewModelBase _currentViewModel = null!;
    private bool _isSidebarCompact;
    private bool _isToastVisible;
    private string _toastTitle = string.Empty;
    private string _toastMessage = string.Empty;
    private NotificationKind _toastKind = NotificationKind.Info;

    public ObservableCollection<NavItemViewModel> NavItems { get; } = new();

    public ViewModelBase CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public bool IsSidebarCompact
    {
        get => _isSidebarCompact;
        set
        {
            if (SetProperty(ref _isSidebarCompact, value))
                OnPropertyChanged(nameof(SidebarWidth));
        }
    }

    public GridLength SidebarWidth => IsSidebarCompact ? new GridLength(72) : new GridLength(256);

    public bool IsToastVisible
    {
        get => _isToastVisible;
        set => SetProperty(ref _isToastVisible, value);
    }

    public string ToastTitle { get => _toastTitle; set => SetProperty(ref _toastTitle, value); }
    public string ToastMessage { get => _toastMessage; set => SetProperty(ref _toastMessage, value); }
    public NotificationKind ToastKind { get => _toastKind; set => SetProperty(ref _toastKind, value); }

    public string HeadOfficeSummary
    {
        get
        {
            var ho = _workspace.Distances.GetHeadOfficeProfile();
            var connCount = _workspace.Distances.GetHeadOfficeConnections(ho.HeadOfficeId).Count;
            return ho.IsConfigured
                ? $"{ho.HeadOfficeId} • {ho.CityHub} ({connCount} links)"
                : $"{ho.HeadOfficeId} • Unconfigured ({connCount} links)";
        }
    }

    public string DbStatusPillText
    {
        get
        {
            int c = _workspace.Cities.GetCount();
            int b = _workspace.Branches.GetCount();
            return c > 0 ? $"MS SQL DB • {c} HUBS • {b} BR" : "MS SQL DB • EMPTY (IMPORT DATA)";
        }
    }

    public ICommand NavigateCommand { get; }
    public ICommand ToggleSidebarCommand { get; }
    public ICommand DismissToastCommand { get; }
    public ICommand QuickOpenComparisonCommand { get; }

    public MainWindowViewModel(
        INavigationService navigationService,
        IDialogService dialogService,
        AppWorkspaceService workspace)
    {
        _navigationService = navigationService;
        _dialogService = dialogService;
        _workspace = workspace;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        };

        _dialogService.ToastRequested += (_, args) =>
        {
            ToastTitle = args.Title;
            ToastMessage = args.Message;
            ToastKind = args.Kind;
            IsToastVisible = true;
            _toastTimer.Stop();
            _toastTimer.Start();
        };

        _navigationService.ScreenChanged += (_, screen) => ActivateScreen(screen);

        NavigateCommand = new RelayCommand(param =>
        {
            if (param is AppScreen screen)
                _navigationService.NavigateTo(screen);
        });

        ToggleSidebarCommand = new RelayCommand(() => IsSidebarCompact = !IsSidebarCompact);
        DismissToastCommand = new RelayCommand(() =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        });
        QuickOpenComparisonCommand = new RelayCommand(() => _navigationService.NavigateTo(AppScreen.AlgorithmComparison));

        _workspace.DatabaseChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HeadOfficeSummary));
            OnPropertyChanged(nameof(DbStatusPillText));
        };

        InitializeNavigation();
    }

    public void RegisterScreen(ViewModelBase viewModel)
    {
        _screens[viewModel.ScreenId] = viewModel;
        if (CurrentViewModel is null && viewModel.ScreenId == AppScreen.Dashboard)
        {
            ActivateScreen(AppScreen.Dashboard);
        }
        else if (CurrentViewModel?.ScreenId == viewModel.ScreenId)
        {
            CurrentViewModel = viewModel;
            viewModel.OnNavigatedTo();
        }
    }

    private void InitializeNavigation()
    {
        AddNav(AppScreen.Dashboard, "Dashboard", "Overview", "IconDashboard");
        AddNav(AppScreen.CityManagement, "City Management", "Master Data", "IconLocation");
        AddNav(AppScreen.CustomerManagement, "Customer Management", "Master Data", "IconOrders");
        AddNav(AppScreen.DatabaseImportValidation, "Database Import", "Database & Matrices", "IconExport");
        AddNav(AppScreen.DistanceMatrixViewer, "Distance Matrix Viewer", "Database & Matrices", "IconReports");
        AddNav(AppScreen.GraphExplorer, "Graph Explorer", "Graph & Algorithms", "IconGraph");
        AddNav(AppScreen.NetworkSelection, "Network Selection", "Graph & Algorithms", "IconRoute");
        AddNav(AppScreen.DijkstraAlgorithm, "Dijkstra Algorithm", "Graph & Algorithms", "IconRoute");
        AddNav(AppScreen.FloydWarshallAlgorithm, "Floyd-Warshall", "Graph & Algorithms", "IconResults");
        AddNav(AppScreen.AlgorithmComparison, "Algorithm Comparison", "Graph & Algorithms", "IconResults");
        AddNav(AppScreen.HeadOfficeRoutePlanner, "H.O. Route Planner", "Graph & Algorithms", "IconRoute");
        AddNav(AppScreen.FullSupplyTour, "Full Supply Tour", "Graph & Algorithms", "IconRoute");
        AddNav(AppScreen.SupplyAreaManagement, "Supply Areas", "Distribution", "IconLocation");
        AddNav(AppScreen.VehicleManagement, "Vehicle / Van Mgmt", "Distribution", "IconVehicle");
        AddNav(AppScreen.ReportsHistory, "Reports & History", "Analytics", "IconReports");
        AddNav(AppScreen.HeadOfficeConfiguration, "Head Office Config", "System", "IconSettings");
        AddNav(AppScreen.Settings, "Settings", "System", "IconSettings");

        foreach (var item in NavItems)
        {
            _screens[item.Screen] = new PlaceholderScreenViewModel(
                item.Screen,
                item.Title,
                $"Home / {item.SectionGroup} / {item.Title}");
        }

        ActivateScreen(AppScreen.Dashboard);
    }

    private void AddNav(AppScreen screen, string title, string group, string iconKey)
    {
        var geometry = Application.Current?.TryFindResource(iconKey) as Geometry;
        NavItems.Add(new NavItemViewModel
        {
            Screen = screen,
            Title = title,
            SectionGroup = group,
            Icon = geometry,
            IsSelected = screen == AppScreen.Dashboard
        });
    }

    private void ActivateScreen(AppScreen screen)
    {
        foreach (var item in NavItems)
            item.IsSelected = item.Screen == screen;

        if (_screens.TryGetValue(screen, out var vm))
        {
            CurrentViewModel = vm;
            vm.OnNavigatedTo();
        }
    }
}
