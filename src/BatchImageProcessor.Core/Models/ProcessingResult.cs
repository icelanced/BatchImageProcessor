namespace BatchImageProcessor.Core.Models;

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
