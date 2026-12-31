using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.Services;

/// <summary>
/// Manages navigation across all 18 application screens.
/// </summary>
public interface INavigationService
{
    AppScreen CurrentScreen { get; }
    event EventHandler<AppScreen>? ScreenChanged;
    void NavigateTo(AppScreen screen);
}
