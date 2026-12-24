using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Operations;

namespace BatchImageProcessor.Core.Models;

public sealed record BatchSession
{
    public List<string> Files { get; init; } = [];
    public string OutputDirectory { get; init; } = "";
    public string Format { get; init; } = "tiff";
    public TiffCompression Compression { get; init; } = TiffCompression.Lzw;
    public int DeflateLevel { get; init; } = 6;
    public int JpegQuality { get; init; } = 85;
    public int Threads { get; init; } = Math.Clamp(Environment.ProcessorCount, 1, 4);
    public bool PreserveDates { get; init; } = true;
    public uint Width { get; init; }
    public uint Height { get; init; }
    public bool PreserveAspectRatio { get; init; } = true;
    public double Rotation { get; init; }
    public bool FlipHorizontal { get; init; }
    public bool FlipVertical { get; init; }
    public bool Grayscale { get; init; }
    public int CropX { get; init; }
    public int CropY { get; init; }
    public uint CropWidth { get; init; }
    public uint CropHeight { get; init; }

    public ProcessingOptions ToProcessingOptions()
    {
        if (Threads is < 1 or > 64)
            throw new ArgumentOutOfRangeException(nameof(Threads), "Число потоков должно быть от 1 до 64.");
        if (!double.IsFinite(Rotation))
            throw new ArgumentOutOfRangeException(nameof(Rotation));
        if ((Width == 0) != (Height == 0) || (CropWidth == 0) != (CropHeight == 0))
            throw new ArgumentException("Для изменения размера и обрезки укажите обе стороны или два нуля.");

        var operations = new List<IImageOperation>();
        if (CropWidth != 0)
            operations.Add(new CropOperation(CropX, CropY, CropWidth, CropHeight));
        if (Width != 0)
            operations.Add(new ResizeOperation(Width, Height, PreserveAspectRatio));
        if (Rotation != 0)
            operations.Add(new RotateOperation(Rotation));
        if (FlipHorizontal)
            operations.Add(new FlipOperation(true));
        if (FlipVertical)
            operations.Add(new FlipOperation(false));
        if (Grayscale)
            operations.Add(new GrayscaleOperation());

        var options = new ProcessingOptions
        {
            Operations = operations.AsReadOnly(), PreserveDates = PreserveDates,
            JpegQuality = JpegQuality, TiffCompression = new(Compression, DeflateLevel, JpegQuality)
        };
        options.Validate();
        return options;
    }
}
