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
