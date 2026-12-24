namespace BatchImageProcessor.Core.Models;

/// <summary>Общая статистика. Размеры учитывают только успешно обработанные файлы.</summary>
public sealed class BatchStatistics
{
    internal BatchStatistics(BatchFileResult[] results, TimeSpan elapsed)
    {
        Results = Array.AsReadOnly(results);
        Elapsed = elapsed;

        foreach (var file in Results)
        {
            switch (file.Status)
            {
                case BatchFileStatus.Succeeded:
                    SucceededFiles++;
                    OriginalBytes += file.Result!.OriginalBytes;
                    OutputBytes += file.Result.OutputBytes;
                    PageCount += file.Result.PageCount;
                    break;
                case BatchFileStatus.Failed:
                    FailedFiles++;
                    break;
                case BatchFileStatus.Cancelled:
                    CancelledFiles++;
                    break;
            }
        }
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
