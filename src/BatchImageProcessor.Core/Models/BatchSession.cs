using BatchImageProcessor.Core.Operations;
using BatchImageProcessor.Core.Interfaces;

namespace BatchImageProcessor.Core.Models;

public enum TiffCompression { None, Lzw, Deflate, Jpeg, Rle }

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

    internal IReadOnlyList<IImageOperation> CreateOperations()
    {
        if (Threads is < 1 or > 64 || DeflateLevel is < 1 or > 9 || JpegQuality is < 1 or > 100)
            throw new ArgumentException("Проверьте число потоков, уровень Deflate и качество JPEG.");
        if (!Enum.IsDefined(Compression) || !double.IsFinite(Rotation))
            throw new ArgumentException("Некорректный метод сжатия или угол поворота.");
        if ((Width == 0) != (Height == 0))
            throw new ArgumentException("Для изменения размера укажите обе стороны или два нуля.");
        var operations = new List<IImageOperation>();
        if (Width != 0) operations.Add(new ResizeOperation(Width, Height, PreserveAspectRatio));
        if (Rotation != 0) operations.Add(new RotateOperation(Rotation));
        if (Grayscale) operations.Add(new GrayscaleOperation());
        return operations;
    }
}
