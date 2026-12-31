using System.Windows;
using System.Windows.Media;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class NavItemViewModel : ObservableObject
{
    private bool _isSelected;

    public AppScreen Screen { get; init; }
    public string Title { get; init; } = string.Empty;
    public string SectionGroup { get; init; } = string.Empty;
    public Geometry? Icon { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class PlaceholderScreenViewModel : ViewModelBase
{
    private readonly AppScreen _screen;
    private readonly string _title;
    private readonly string _breadcrumb;

    public PlaceholderScreenViewModel(AppScreen screen, string title, string breadcrumb)
    {
        _screen = screen;
        _title = title;
        _breadcrumb = breadcrumb;
    }

    public override AppScreen ScreenId => _screen;
    public override string PageTitle => _title;
    public override string Breadcrumb => _breadcrumb;
    public override string Subtitle => "Screen shell initialized — implementation in upcoming phase.";
}
