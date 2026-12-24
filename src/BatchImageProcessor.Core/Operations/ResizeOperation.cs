using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

public sealed class ResizeOperation : ImageOperationBase
{
    public ResizeOperation(uint width, uint height, bool preserveAspectRatio = true)
    {
        if (width == 0 || height == 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Размеры должны быть положительными.");
        Width = width;
        Height = height;
        PreserveAspectRatio = preserveAspectRatio;
    }

    public uint Width { get; }
    public uint Height { get; }
    public bool PreserveAspectRatio { get; }
    public override string Name => "Изменение размера";

    public override void Execute(IMagickImage<ushort> image)
    {
        var geometry = new MagickGeometry(Width, Height)
        {
            IgnoreAspectRatio = !PreserveAspectRatio
        };
        image.Resize(geometry);
    }
}
