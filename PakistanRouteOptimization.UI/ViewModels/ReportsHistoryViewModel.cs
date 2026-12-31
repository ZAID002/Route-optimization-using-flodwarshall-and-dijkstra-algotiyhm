using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class ReportsHistoryViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private string _searchText = string.Empty;
    private string _selectedAlgorithmFilter = "All Algorithms";

    public override AppScreen ScreenId => AppScreen.ReportsHistory;
    public override string PageTitle => "Reports & History";
    public override string Breadcrumb => "Home / Analytics / Reports & History";
    public override string Subtitle => "MS SQL execution history for Dijkstra, Floyd-Warshall, Comparisons & Delivery Plans";

    public ObservableCollection<string> AlgorithmFilters { get; } = new()
    {
        "All Algorithms",
        "Dijkstra",
        "Floyd-Warshall",
        "Comparison"
    };

    public ObservableCollection<RouteExecutionRecord> Executions { get; } = new();
    public ObservableCollection<DeliveryPlan> DeliveryPlans { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) Reload(); }
    }

    public string SelectedAlgorithmFilter
    {
        get => _selectedAlgorithmFilter;
        set { if (SetProperty(ref _selectedAlgorithmFilter, value)) Reload(); }
    }

    public int ExecutionsCount => Executions.Count;
    public string AvgTimeText => Executions.Count > 0 ? $"{Executions.Average(e => e.ExecutionTimeMs):N3} ms" : "0 ms";

    public ICommand ExportCsvCommand { get; }

    public ReportsHistoryViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;
        ExportCsvCommand = new RelayCommand(ExportHistoryCsv);

        _workspace.DatabaseChanged += (_, _) => Reload();
        Reload();
    }

    public override void OnNavigatedTo() => Reload();

    private void Reload()
    {
        var q = SearchText?.Trim() ?? string.Empty;
        Executions.Clear();
        foreach (var r in _workspace.Distribution.GetRouteExecutions(300))
        {
            if (SelectedAlgorithmFilter != "All Algorithms" &&
                !r.AlgorithmName.Contains(SelectedAlgorithmFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrEmpty(q) &&
                !r.RunId.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !r.SourceNodeId.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !r.DestinationNodeId.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !r.PathSequence.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            Executions.Add(r);
        }

        DeliveryPlans.Clear();
        foreach (var p in _workspace.Distribution.GetDeliveryPlans())
            DeliveryPlans.Add(p);

        OnPropertyChanged(nameof(ExecutionsCount));
        OnPropertyChanged(nameof(AvgTimeText));
    }

    private void ExportHistoryCsv()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV Files (*.csv)|*.csv",
            FileName = $"PakistanRouteHistory_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new StringBuilder();
        sb.AppendLine("Run_ID,Graph_Mode,Algorithm_Name,Source_Node_ID,Destination_Node_ID,Total_Distance_KM_Estimated,Vertex_Count,Edge_Count,Execution_Time_Ms,Executed_At,Path_Sequence");
        foreach (var r in Executions)
        {
            sb.AppendLine($"\"{r.RunId}\",\"{r.GraphMode}\",\"{r.AlgorithmName}\",\"{r.SourceNodeId}\",\"{r.DestinationNodeId}\",{r.TotalDistanceKm?.ToString("0.###") ?? ""},{r.VertexCount},{r.EdgeCount},{r.ExecutionTimeMs:0.####},\"{r.ExecutedAt:O}\",\"{r.PathSequence}\"");
        }
        File.WriteAllText(dlg.FileName, sb.ToString());
        _dialogService.ShowToast("Report Exported", $"Exported {Executions.Count} records to {Path.GetFileName(dlg.FileName)}.", NotificationKind.Success);
    }
}
