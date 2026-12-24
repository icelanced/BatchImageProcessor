using BatchImageProcessor.Core.Interfaces;

namespace BatchImageProcessor.Core.Models;

public sealed record ProcessingOptions
{
    public IReadOnlyList<IImageOperation> Operations { get; init; } = [];
    public TiffCompressionOptions TiffCompression { get; init; } = new();
    public int JpegQuality { get; init; } = 85;
    public bool PreserveDates { get; init; }

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Operations);
        ArgumentNullException.ThrowIfNull(TiffCompression);
        TiffCompression.Validate();
        if (JpegQuality is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(JpegQuality));
        foreach (var operation in Operations)
            ArgumentNullException.ThrowIfNull(operation);
    }
}
