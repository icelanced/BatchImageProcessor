using BatchImageProcessor.Core.Models;
using ImageMagick;

namespace BatchImageProcessor.Core.Interfaces;

/// <summary>
/// Операция применяется к каждой странице изображения. При пакетной обработке
/// операция может одновременно применяться к разным изображениям.
/// </summary>
public interface IImageOperation
{
    string Name { get; }
    void Execute(IMagickImage<ushort> image);
}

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
