using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.Services;

public sealed class NavigationService : INavigationService
{
    public AppScreen CurrentScreen { get; private set; } = AppScreen.Dashboard;
    public event EventHandler<AppScreen>? ScreenChanged;

    public void NavigateTo(AppScreen screen)
    {
        CurrentScreen = screen;
        ScreenChanged?.Invoke(this, screen);
    }
}
