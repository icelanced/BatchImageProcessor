namespace BatchImageProcessor.Core.Models;

public enum FileStatus { Succeeded, Failed, Cancelled }
public sealed record BatchFileRequest(string InputPath, string OutputPath);

public sealed record FileResult(BatchFileRequest Request, FileStatus Status, long OriginalBytes,
    long OutputBytes, int PageCount, TimeSpan Elapsed, string? Error = null)
{
    public double SavingsPercent => OriginalBytes > 0 ? 100.0 * (1.0 - (double)OutputBytes / OriginalBytes) : 0;
    public double CompressionRatio => OutputBytes > 0 ? (double)OriginalBytes / OutputBytes : 0;
}

public sealed record BatchStatistics(IReadOnlyList<FileResult> Results, TimeSpan Elapsed)
{
    public int SucceededFiles => Results.Count(file => file.Status == FileStatus.Succeeded);
    public int FailedFiles => Results.Count(file => file.Status == FileStatus.Failed);
    public int CancelledFiles => Results.Count(file => file.Status == FileStatus.Cancelled);
    public bool WasCancelled => CancelledFiles != 0;
    public long OriginalBytes => Results.Sum(file => file.OriginalBytes);
    public long OutputBytes => Results.Sum(file => file.OutputBytes);
    public long PageCount => Results.Sum(file => (long)file.PageCount);
    public double SavingsPercent => OriginalBytes > 0 ? 100.0 * (1.0 - (double)OutputBytes / OriginalBytes) : 0;
    public double CompressionRatio => OutputBytes > 0 ? (double)OriginalBytes / OutputBytes : 0;
}
