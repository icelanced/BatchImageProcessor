using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Interfaces;

public interface IImageProcessor
{
    /// <summary>
    /// Обрабатывает один файл. При использовании в BatchProcessor реализация
    /// должна поддерживать параллельные вызовы для независимых файлов.
    /// </summary>
    ProcessingResult Process(
        string inputPath, string outputPath, ProcessingOptions options,
        CancellationToken cancellationToken = default);
}
