using BatchImageProcessor.Core.Interfaces;
using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

internal abstract class ImageOperationBase(string name) : IImageOperation
{
    public string Name { get; } = name;
    public abstract void Execute(IMagickImage<ushort> image);
}

internal sealed class ResizeOperation(uint width, uint height, bool preserveAspectRatio) : ImageOperationBase("Изменение размера")
{
    public override void Execute(IMagickImage<ushort> image) =>
        image.Resize(new MagickGeometry(width, height) { IgnoreAspectRatio = !preserveAspectRatio });
}

internal sealed class RotateOperation(double degrees) : ImageOperationBase("Вращение")
{
    public override void Execute(IMagickImage<ushort> image)
    {
        image.Rotate(degrees);
        image.ResetPage();
    }
}

internal sealed class GrayscaleOperation() : ImageOperationBase("Оттенки серого")
{
    public override void Execute(IMagickImage<ushort> image) => image.ColorSpace = ColorSpace.Gray;
}
