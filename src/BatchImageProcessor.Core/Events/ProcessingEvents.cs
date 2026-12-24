using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Events;

public sealed class ProcessingProgressEventArgs(int totalFiles, int completedFiles, int failedFiles, int cancelledFiles, FileResult? file) : EventArgs
{
    public int TotalFiles { get; } = totalFiles;
    public int CompletedFiles { get; } = completedFiles;
    public int FailedFiles { get; } = failedFiles;
    public int CancelledFiles { get; } = cancelledFiles;
    public double Percent => TotalFiles == 0 ? 100 : 100.0 * CompletedFiles / TotalFiles;
    public FileResult? File { get; } = file;
}
