using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PakistanRouteOptimization.UI.Controls;

public partial class KpiCard : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(KpiCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(string), typeof(KpiCard), new PropertyMetadata("0"));

    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(KpiCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IconGeometryProperty =
        DependencyProperty.Register(nameof(IconGeometry), typeof(Geometry), typeof(KpiCard), new PropertyMetadata(null));

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(KpiCard),
            new PropertyMetadata(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F766E"))));

    public static readonly DependencyProperty AccentBackgroundProperty =
        DependencyProperty.Register(nameof(AccentBackground), typeof(Brush), typeof(KpiCard),
            new PropertyMetadata(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCFBF1"))));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public Geometry? IconGeometry { get => (Geometry?)GetValue(IconGeometryProperty); set => SetValue(IconGeometryProperty, value); }
    public Brush AccentBrush { get => (Brush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public Brush AccentBackground { get => (Brush)GetValue(AccentBackgroundProperty); set => SetValue(AccentBackgroundProperty, value); }

    public KpiCard()
    {
        InitializeComponent();
    }
}
