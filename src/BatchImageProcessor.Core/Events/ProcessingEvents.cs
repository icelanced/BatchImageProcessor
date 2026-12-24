using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Events;

public sealed class ProcessingProgressEventArgs(
    int totalFiles, int succeededFiles, int failedFiles, int cancelledFiles) : EventArgs
{
    public int TotalFiles { get; } = totalFiles;
    public int SucceededFiles { get; } = succeededFiles;
    public int FailedFiles { get; } = failedFiles;
    public int CancelledFiles { get; } = cancelledFiles;
    public int CompletedFiles => SucceededFiles + FailedFiles + CancelledFiles;
    public double Percent => TotalFiles == 0 ? 100 : 100.0 * CompletedFiles / TotalFiles;
}

public sealed class FileProcessedEventArgs(BatchFileResult file) : EventArgs
{
    public BatchFileResult File { get; } = file;
}

public enum ProcessingLogLevel
{
    Information,
    Warning,
    Error
}

public sealed class ProcessingLogEventArgs(
    ProcessingLogLevel level, string message, string? inputPath = null) : EventArgs
{
    public DateTimeOffset Timestamp { get; } = DateTimeOffset.UtcNow;
    public ProcessingLogLevel Level { get; } = level;
    public string Message { get; } = message;
    public string? InputPath { get; } = inputPath;
}
