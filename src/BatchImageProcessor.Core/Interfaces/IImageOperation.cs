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
