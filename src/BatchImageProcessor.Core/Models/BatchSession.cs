using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Operations;

namespace BatchImageProcessor.Core.Models;

public sealed record BatchSession
{
    public List<string> Files { get; set; } = [];
    public string OutputDirectory { get; set; } = "";
    public string Format { get; set; } = "tiff";
    public TiffCompression Compression { get; set; } = TiffCompression.Lzw;
    public int DeflateLevel { get; set; } = 6;
    public int JpegQuality { get; set; } = 85;
    public int Threads { get; set; } = Math.Clamp(Environment.ProcessorCount, 1, 4);
    public bool PreserveDates { get; set; } = true;
    public uint Width { get; set; }
    public uint Height { get; set; }
    public bool PreserveAspectRatio { get; set; } = true;
    public double Rotation { get; set; }
    public bool Grayscale { get; set; }

    public ProcessingOptions ToProcessingOptions()
    {
        if (Threads is < 1 or > 64)
            throw new ArgumentOutOfRangeException(nameof(Threads), "Число потоков должно быть от 1 до 64.");
        if ((Width == 0) != (Height == 0))
            throw new ArgumentException("Для изменения размера укажите обе стороны или два нуля.");

        var operations = new List<IImageOperation>();
        if (Width != 0)
            operations.Add(new ResizeOperation(Width, Height, PreserveAspectRatio));
        if (Rotation != 0)
            operations.Add(new RotateOperation(Rotation));
        if (Grayscale)
            operations.Add(new GrayscaleOperation());

        var options = new ProcessingOptions
        {
            Operations = operations.AsReadOnly(), PreserveDates = PreserveDates,
            Compression = Compression, DeflateLevel = DeflateLevel, JpegQuality = JpegQuality
        };
        options.Validate();
        return options;
    }
}
