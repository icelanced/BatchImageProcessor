using BatchImageProcessor.Core.Interfaces;

namespace BatchImageProcessor.Core.Models;

public enum TiffCompression { None, Lzw, Deflate, Jpeg, Rle }

public sealed record ProcessingOptions
{
    public IReadOnlyList<IImageOperation> Operations { get; init; } = [];
    public TiffCompression Compression { get; init; } = TiffCompression.Lzw;
    public int DeflateLevel { get; init; } = 6;
    public int JpegQuality { get; init; } = 85;
    public bool PreserveDates { get; init; }

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Operations);
        if (!Enum.IsDefined(Compression))
            throw new ArgumentOutOfRangeException(nameof(Compression));
        if (DeflateLevel is < 1 or > 9)
            throw new ArgumentOutOfRangeException(nameof(DeflateLevel));
        if (JpegQuality is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(JpegQuality));
        foreach (var operation in Operations)
            ArgumentNullException.ThrowIfNull(operation);
    }
}
