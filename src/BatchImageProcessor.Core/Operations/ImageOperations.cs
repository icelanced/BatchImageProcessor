using BatchImageProcessor.Core.Interfaces;
using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

/// <summary>Общая база операций: название и контракт выполнения.</summary>
public abstract class ImageOperationBase(string name) : IImageOperation
{
    public string Name { get; } = name;
    public abstract void Execute(IMagickImage<ushort> image);
}

public sealed class ResizeOperation : ImageOperationBase
{
    public ResizeOperation(uint width, uint height, bool preserveAspectRatio = true)
        : base("Изменение размера")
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

    public override void Execute(IMagickImage<ushort> image)
    {
        var geometry = new MagickGeometry(Width, Height)
        {
            IgnoreAspectRatio = !PreserveAspectRatio
        };
        image.Resize(geometry);
    }
}

public sealed class RotateOperation : ImageOperationBase
{
    public RotateOperation(double degrees) : base("Вращение")
    {
        if (!double.IsFinite(degrees))
            throw new ArgumentOutOfRangeException(nameof(degrees));
        Degrees = degrees;
    }

    public double Degrees { get; }

    public override void Execute(IMagickImage<ushort> image)
    {
        image.Rotate(Degrees);
        image.ResetPage();
    }
}

public sealed class GrayscaleOperation() : ImageOperationBase("Оттенки серого")
{
    public override void Execute(IMagickImage<ushort> image) => image.ColorSpace = ColorSpace.Gray;
}
