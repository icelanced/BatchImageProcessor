using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

public sealed class GrayscaleOperation : ImageOperationBase
{
    public override string Name => "Оттенки серого";

    public override void Execute(IMagickImage<ushort> image)
    {
        image.ColorSpace = ColorSpace.Gray;
    }
}
