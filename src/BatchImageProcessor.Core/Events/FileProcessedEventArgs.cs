using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Events;

public sealed class FileProcessedEventArgs(BatchFileResult file) : EventArgs
{
    public BatchFileResult File { get; } = file;
}
