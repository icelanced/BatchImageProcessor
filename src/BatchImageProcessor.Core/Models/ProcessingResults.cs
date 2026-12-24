namespace BatchImageProcessor.Core.Models;

public sealed record BatchFileRequest(string InputPath, string OutputPath);

public sealed record ProcessingResult(
    string InputPath,
    string OutputPath,
    long OriginalBytes,
    long OutputBytes,
    int PageCount,
    TimeSpan Elapsed)
{
    public double SavingsPercent => OriginalBytes > 0
        ? 100.0 * (1.0 - (double)OutputBytes / OriginalBytes) : 0;
    public double CompressionRatio => OutputBytes > 0
        ? (double)OriginalBytes / OutputBytes : 0;
}

public enum BatchFileStatus
{
    Succeeded,
    Failed,
    Cancelled
}

/// <summary>Итог обработки одного задания, включая ошибки и отмену.</summary>
public sealed record BatchFileResult
{
    private BatchFileResult(
        BatchFileRequest request, BatchFileStatus status, ProcessingResult? result,
        string? errorMessage, TimeSpan elapsed)
    {
        Request = request;
        Status = status;
        Result = result;
        ErrorMessage = errorMessage;
        Elapsed = elapsed;
    }

    public BatchFileRequest Request { get; }
    public BatchFileStatus Status { get; }
    public ProcessingResult? Result { get; }
    public string? ErrorMessage { get; }
    public TimeSpan Elapsed { get; }

    internal static BatchFileResult Success(BatchFileRequest request, ProcessingResult result) =>
        new(request, BatchFileStatus.Succeeded, result, null, result.Elapsed);

    internal static BatchFileResult Failure(BatchFileRequest request, string errorMessage, TimeSpan elapsed) =>
        new(request, BatchFileStatus.Failed, null, errorMessage, elapsed);

    internal static BatchFileResult Cancel(BatchFileRequest request, TimeSpan elapsed = default) =>
        new(request, BatchFileStatus.Cancelled, null, null, elapsed);
}

/// <summary>Общая статистика. Размеры учитывают только успешно обработанные файлы.</summary>
public sealed class BatchStatistics
{
    internal BatchStatistics(BatchFileResult[] results, TimeSpan elapsed)
    {
        Results = Array.AsReadOnly(results);
        Elapsed = elapsed;

        SucceededFiles = results.Count(file => file.Status == BatchFileStatus.Succeeded);
        FailedFiles = results.Count(file => file.Status == BatchFileStatus.Failed);
        CancelledFiles = results.Count(file => file.Status == BatchFileStatus.Cancelled);
        OriginalBytes = results.Sum(file => file.Result?.OriginalBytes ?? 0);
        OutputBytes = results.Sum(file => file.Result?.OutputBytes ?? 0);
        PageCount = results.Sum(file => (long)(file.Result?.PageCount ?? 0));
    }

    public IReadOnlyList<BatchFileResult> Results { get; }
    public int TotalFiles => Results.Count;
    public int SucceededFiles { get; }
    public int FailedFiles { get; }
    public int CancelledFiles { get; }
    public bool WasCancelled => CancelledFiles != 0;
    public long OriginalBytes { get; }
    public long OutputBytes { get; }
    public long SavedBytes => OriginalBytes - OutputBytes;
    public long PageCount { get; }
    public TimeSpan Elapsed { get; }
    public double SavingsPercent => OriginalBytes > 0
        ? 100.0 * (1.0 - (double)OutputBytes / OriginalBytes) : 0;
    public double CompressionRatio => OutputBytes > 0
        ? (double)OriginalBytes / OutputBytes : 0;
}
