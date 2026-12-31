using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PakistanRouteOptimization.UI.Controls;

public partial class InteractiveGraphCanvas : UserControl
{
    private Point _lastDragPoint;
    private bool _isDragging;
    private INotifyCollectionChanged? _subscribedCollection;

    public static readonly DependencyProperty NodesProperty =
        DependencyProperty.Register(nameof(Nodes), typeof(IEnumerable), typeof(InteractiveGraphCanvas),
            new PropertyMetadata(null, OnNodesChanged));

    public static readonly DependencyProperty EdgesProperty =
        DependencyProperty.Register(nameof(Edges), typeof(IEnumerable), typeof(InteractiveGraphCanvas), new PropertyMetadata(null));

    public static readonly DependencyProperty NodeClickCommandProperty =
        DependencyProperty.Register(nameof(NodeClickCommand), typeof(ICommand), typeof(InteractiveGraphCanvas), new PropertyMetadata(null));

    public static readonly DependencyProperty ShowEdgeLabelsProperty =
        DependencyProperty.Register(nameof(ShowEdgeLabels), typeof(bool), typeof(InteractiveGraphCanvas), new PropertyMetadata(true));

    public static readonly DependencyProperty HasActivePathProperty =
        DependencyProperty.Register(nameof(HasActivePath), typeof(bool), typeof(InteractiveGraphCanvas), new PropertyMetadata(false));

    public IEnumerable? Nodes { get => (IEnumerable?)GetValue(NodesProperty); set => SetValue(NodesProperty, value); }
    public IEnumerable? Edges { get => (IEnumerable?)GetValue(EdgesProperty); set => SetValue(EdgesProperty, value); }
    public ICommand? NodeClickCommand { get => (ICommand?)GetValue(NodeClickCommandProperty); set => SetValue(NodeClickCommandProperty, value); }
    public bool ShowEdgeLabels { get => (bool)GetValue(ShowEdgeLabelsProperty); set => SetValue(ShowEdgeLabelsProperty, value); }
    public bool HasActivePath { get => (bool)GetValue(HasActivePathProperty); set => SetValue(HasActivePathProperty, value); }

    public InteractiveGraphCanvas()
    {
        InitializeComponent();
        Loaded += (_, _) => ScheduleFitToView();
        ViewportHost.SizeChanged += (_, _) => ScheduleFitToView();
    }

    private static void OnNodesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InteractiveGraphCanvas canvas) return;

        if (canvas._subscribedCollection is not null)
        {
            canvas._subscribedCollection.CollectionChanged -= canvas.OnNodesCollectionChanged;
            canvas._subscribedCollection = null;
        }

        if (e.NewValue is INotifyCollectionChanged ncc)
        {
            canvas._subscribedCollection = ncc;
            ncc.CollectionChanged += canvas.OnNodesCollectionChanged;
        }

        canvas.ScheduleFitToView();
    }

    private void OnNodesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => ScheduleFitToView();

    private void ScheduleFitToView()
        => Dispatcher.BeginInvoke(FitToView, DispatcherPriority.Loaded);

    public void FitToView()
    {
        if (ViewportHost.ActualWidth <= 20 || ViewportHost.ActualHeight <= 20)
        {
            ResetView();
            return;
        }

        if (TryGetNodeBounds(out double minX, out double minY, out double maxX, out double maxY))
        {
            double padX = 95.0;
            double padY = 65.0;
            double left = Math.Max(0, minX - padX);
            double top = Math.Max(0, minY - padY);
            double spanX = Math.Max(180.0, (maxX - minX) + (2 * padX));
            double spanY = Math.Max(140.0, (maxY - minY) + (2 * padY));

            double availW = Math.Max(100.0, ViewportHost.ActualWidth - 24);
            double availH = Math.Max(100.0, ViewportHost.ActualHeight - 44);
            double scale = Math.Clamp(Math.Min(availW / spanX, availH / spanY), 0.35, 1.45);

            ZoomScale.ScaleX = scale;
            ZoomScale.ScaleY = scale;

            double centerX = (left + (spanX / 2.0)) * scale;
            double centerY = (top + (spanY / 2.0)) * scale;
            PanTranslate.X = (ViewportHost.ActualWidth / 2.0) - centerX;
            PanTranslate.Y = ((ViewportHost.ActualHeight - 28.0) / 2.0) - centerY;
            return;
        }

        double scaleX = (ViewportHost.ActualWidth - 40) / 1000.0;
        double scaleY = (ViewportHost.ActualHeight - 60) / 640.0;
        double fallbackScale = Math.Clamp(Math.Min(scaleX, scaleY), 0.35, 1.5);
        ZoomScale.ScaleX = fallbackScale;
        ZoomScale.ScaleY = fallbackScale;
        PanTranslate.X = Math.Max(0, (ViewportHost.ActualWidth - (1000.0 * fallbackScale)) / 2.0);
        PanTranslate.Y = Math.Max(0, (ViewportHost.ActualHeight - (640.0 * fallbackScale) - 24) / 2.0);
    }

    private bool TryGetNodeBounds(out double minX, out double minY, out double maxX, out double maxY)
    {
        minX = double.MaxValue;
        minY = double.MaxValue;
        maxX = double.MinValue;
        maxY = double.MinValue;
        int count = 0;

        if (Nodes is not null)
        {
            foreach (var item in Nodes)
            {
                if (item is null) continue;
                var type = item.GetType();
                var xProp = type.GetProperty("X");
                var yProp = type.GetProperty("Y");
                if (xProp?.GetValue(item) is double x && yProp?.GetValue(item) is double y)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                    count++;
                }
            }
        }

        return count > 0;
    }

    public void ResetView()
    {
        ZoomScale.ScaleX = 0.85;
        ZoomScale.ScaleY = 0.85;
        PanTranslate.X = 10;
        PanTranslate.Y = 10;
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ApplyZoom(1.18);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ApplyZoom(1.0 / 1.18);
    private void Fit_Click(object sender, RoutedEventArgs e) => FitToView();
    private void Reset_Click(object sender, RoutedEventArgs e) => ResetView();

    private void ViewportHost_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        double factor = e.Delta > 0 ? 1.12 : (1.0 / 1.12);
        ApplyZoom(factor);
    }

    private void ApplyZoom(double factor)
    {
        double next = Math.Clamp(ZoomScale.ScaleX * factor, 0.3, 3.0);
        ZoomScale.ScaleX = next;
        ZoomScale.ScaleY = next;
    }

    private void ViewportHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _lastDragPoint = e.GetPosition(ViewportHost);
        ViewportHost.CaptureMouse();
    }

    private void ViewportHost_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        Point curr = e.GetPosition(ViewportHost);
        PanTranslate.X += curr.X - _lastDragPoint.X;
        PanTranslate.Y += curr.Y - _lastDragPoint.Y;
        _lastDragPoint = curr;
    }

    private void ViewportHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isDragging = false;
        ViewportHost.ReleaseMouseCapture();
    }

    public static void OpenMaximizedGraphWindow(
        DependencyObject sourceVisual,
        string windowTitle,
        object viewModel,
        string sequencePropertyName,
        string captionPropertyName)
    {
        var canvas = new InteractiveGraphCanvas();
        canvas.SetBinding(NodesProperty, new Binding("VisualNodes") { Source = viewModel });
        canvas.SetBinding(EdgesProperty, new Binding("VisualEdges") { Source = viewModel });
        canvas.SetBinding(ShowEdgeLabelsProperty, new Binding("ShowEdgeLabels") { Source = viewModel });
        canvas.SetBinding(HasActivePathProperty, new Binding("HasActivePath") { Source = viewModel });
        canvas.SetBinding(NodeClickCommandProperty, new Binding("NodeClickCommand") { Source = viewModel });

        var header = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 10, 16, 10)
        };

        var headerDock = new DockPanel();
        var closeBtn = new Button
        {
            Content = "Close Full Window",
            Padding = new Thickness(12, 6, 12, 6)
        };
        DockPanel.SetDock(closeBtn, Dock.Right);

        var titleStack = new StackPanel();
        var seqText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(15, 118, 110))
        };
        seqText.SetBinding(TextBlock.TextProperty, new Binding(sequencePropertyName) { Source = viewModel });

        var statsText = new TextBlock
        {
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105))
        };
        statsText.SetBinding(TextBlock.TextProperty, new Binding(captionPropertyName) { Source = viewModel });

        titleStack.Children.Add(seqText);
        titleStack.Children.Add(statsText);
        headerDock.Children.Add(closeBtn);
        headerDock.Children.Add(titleStack);
        header.Child = headerDock;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(header, 0);
        Grid.SetRow(canvas, 1);
        root.Children.Add(header);
        root.Children.Add(canvas);

        var popup = new Window
        {
            Title = windowTitle,
            Content = root,
            WindowState = WindowState.Maximized,
            Owner = Window.GetWindow(sourceVisual),
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252))
        };
        closeBtn.Click += (_, _) => popup.Close();
        popup.Show();
    }
}
