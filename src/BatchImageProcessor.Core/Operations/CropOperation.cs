using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

public sealed class CropOperation : ImageOperationBase
{
    public CropOperation(int x, int y, uint width, uint height)
    {
        if (x < 0 || y < 0 || width == 0 || height == 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Некорректная область обрезки.");
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public int X { get; }
    public int Y { get; }
    public uint Width { get; }
    public uint Height { get; }
    public override string Name => "Обрезка";

    public override void Execute(IMagickImage<ushort> image)
    {
        if ((long)X + Width > image.Width || (long)Y + Height > image.Height)
            throw new ArgumentException("Область обрезки выходит за границы изображения.");
        image.Crop(new MagickGeometry(X, Y, Width, Height));
        image.ResetPage();
    }
}
