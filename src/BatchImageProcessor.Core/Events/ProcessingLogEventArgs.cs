namespace BatchImageProcessor.Core.Events;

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
