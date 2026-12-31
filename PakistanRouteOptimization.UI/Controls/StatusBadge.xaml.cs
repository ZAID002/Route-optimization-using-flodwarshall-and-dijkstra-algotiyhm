using System.Windows;
using System.Windows.Controls;

namespace PakistanRouteOptimization.UI.Controls;

public partial class StatusBadge : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(StatusBadge), new PropertyMetadata(string.Empty));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public StatusBadge()
    {
        InitializeComponent();
    }
}
