namespace PakistanRouteOptimization.Core.Models;

public sealed class DistanceEntry
{
    public string SourceId { get; init; } = string.Empty;
    public string DestinationId { get; init; } = string.Empty;
    public double DistanceKm { get; init; }
    public string SourceDataset { get; init; } = string.Empty;
}

public sealed class FileImportSummary
{
    public string FileName { get; set; } = string.Empty;
    public int TotalRecords { get; set; }
    public int ValidRecords { get; set; }
    public int InsertedRecords { get; set; }
    public int InvalidRecords { get; set; }
    public int DuplicateRecords { get; set; }
    public int MissingDistanceCells { get; set; }
    public int MissingForeignKeyRecords { get; set; }
    public string Notes { get; set; } = string.Empty;
    public List<string> Warnings { get; } = [];
}

public sealed class FullImportReport
{
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime CompletedAtUtc { get; set; }
    public bool Success { get; set; }
    public string DatabasePath { get; set; } = string.Empty;
    public List<FileImportSummary> FileSummaries { get; } = [];
    public List<string> Errors { get; } = [];

    public int TotalValidRecords => FileSummaries.Sum(f => f.ValidRecords);
    public int TotalInvalidRecords => FileSummaries.Sum(f => f.InvalidRecords);
    public int TotalDuplicateRecords => FileSummaries.Sum(f => f.DuplicateRecords);
    public int TotalMissingDistanceCells => FileSummaries.Sum(f => f.MissingDistanceCells);
}
