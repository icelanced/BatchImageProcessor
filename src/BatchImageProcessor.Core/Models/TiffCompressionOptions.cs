namespace BatchImageProcessor.Core.Models;

public sealed record TiffCompressionOptions(
    TiffCompression Method = TiffCompression.Lzw,
    int DeflateLevel = 6,
    int JpegQuality = 85)
{
    public void Validate()
    {
        if (!Enum.IsDefined(Method))
            throw new ArgumentOutOfRangeException(nameof(Method));
        if (DeflateLevel is < 1 or > 9)
            throw new ArgumentOutOfRangeException(nameof(DeflateLevel));
        if (JpegQuality is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(JpegQuality));
    }
}
