namespace BatchImageProcessor.Core.Models;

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
