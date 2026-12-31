using System.Windows;
using System.Windows.Controls;
using PakistanRouteOptimization.UI.Controls;
using PakistanRouteOptimization.UI.ViewModels;

namespace PakistanRouteOptimization.UI.Views;

public partial class FullSupplyTourView : UserControl
{
    public FullSupplyTourView()
    {
        InitializeComponent();
    }

    private void PopOutGraph_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is FullSupplyTourViewModel vm)
        {
            InteractiveGraphCanvas.OpenMaximizedGraphWindow(
                this,
                "Full-Screen Option B Supply Tour Graph",
                vm,
                nameof(vm.MacroSequenceText),
                nameof(vm.GraphCaptionText));
        }
    }
}
