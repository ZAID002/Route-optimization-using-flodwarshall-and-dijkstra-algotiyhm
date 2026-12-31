using System.Windows;
using System.Windows.Controls;
using PakistanRouteOptimization.UI.Controls;
using PakistanRouteOptimization.UI.ViewModels;

namespace PakistanRouteOptimization.UI.Views;

public partial class HeadOfficeRoutePlannerView : UserControl
{
    public HeadOfficeRoutePlannerView()
    {
        InitializeComponent();
    }

    private void PopOutGraph_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is HeadOfficeRoutePlannerViewModel vm)
        {
            InteractiveGraphCanvas.OpenMaximizedGraphWindow(
                this,
                "Full-Screen Route Graph — H.O. Round-Trip Planner",
                vm,
                nameof(vm.FullSequenceText),
                nameof(vm.GraphCaptionText));
        }
    }
}
