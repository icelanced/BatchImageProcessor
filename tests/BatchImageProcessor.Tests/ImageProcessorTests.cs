using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;
using ImageMagick;
using NUnit.Framework;

namespace BatchImageProcessor.Tests;

public sealed class ImageProcessorTests
{
    private string _folder = null!;
    [SetUp] public void Setup() => Directory.CreateDirectory(_folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
    [TearDown] public void Cleanup() => Directory.Delete(_folder, true);

    private string Image(string name = "source.png")
    {
        string path = Path.Combine(_folder, name);
        using var image = new MagickImage(MagickColors.Red, 160, 80);
        image.Write(path);
        return path;
    }
    private BatchSession Session(string input, string output = "result") => new() { Files = [input], OutputDirectory = Path.Combine(_folder, output) };
    private static async Task<FileResult> Process(BatchSession session)
    {
        var result = (await new BatchProcessor().ProcessAsync(session)).Results.Single();
        Assert.That(result.Status, Is.EqualTo(FileStatus.Succeeded), result.Error);
        return result;
    }

    [TestCase(TiffCompression.None, CompressionMethod.NoCompression)]
    [TestCase(TiffCompression.Lzw, CompressionMethod.LZW)]
    [TestCase(TiffCompression.Deflate, CompressionMethod.Zip)]
    [TestCase(TiffCompression.Jpeg, CompressionMethod.JPEG)]
    [TestCase(TiffCompression.Rle, CompressionMethod.RLE)]
    public async Task WritesRequestedCompression(TiffCompression method, CompressionMethod expected)
    {
        var result = await Process(Session(Image()) with { Compression = method });
        using var image = new MagickImage(result.Request.OutputPath);
        Assert.That(image.Format, Is.EqualTo(MagickFormat.Tiff));
        Assert.That(image.Compression, Is.EqualTo(expected));
    }

    [Test]
    public async Task ResizesRotatesAndConverts()
    {
        var result = await Process(Session(Image()) with { Format = "jpg", Width = 80, Height = 40, Rotation = 90, Grayscale = true });
        using var image = new MagickImage(result.Request.OutputPath);
        Assert.Multiple(() =>
        {
            Assert.That(image.Format, Is.EqualTo(MagickFormat.Jpeg));
            Assert.That(image.Width, Is.EqualTo(40));
            Assert.That(image.Height, Is.EqualTo(80));
            Assert.That(image.ColorSpace, Is.EqualTo(ColorSpace.Gray));
        });
    }

    [Test]
    public async Task PreservesAllTiffPages()
    {
        string input = Path.Combine(_folder, "source.tiff");
        using (var images = new MagickImageCollection())
        {
            images.Add(new MagickImage(MagickColors.Red, 120, 80));
            images.Add(new MagickImage(MagickColors.Blue, 100, 60));
            images.Write(input, MagickFormat.Tiff);
        }
        var result = await Process(Session(input) with { Rotation = 90 });
        using var processed = new MagickImageCollection(result.Request.OutputPath);
        Assert.That(result.PageCount, Is.EqualTo(2));
        Assert.That(processed.Select(page => page.Width), Is.EqualTo(new uint[] { 80, 60 }));
        Assert.That(processed.All(page => page.Compression == CompressionMethod.LZW), Is.True);
    }

    [Test]
    public async Task DeflateLevelsChangeSizeWithoutChangingPixels()
    {
        const int size = 512;
        var pixels = new byte[size * size * 3];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int offset = (y * size + x) * 3;
            pixels[offset] = (byte)((x * y) % 256);
            pixels[offset + 1] = (byte)((x + y) % 256);
            pixels[offset + 2] = (byte)((y / 8) * 4);
        }
        string input = Path.Combine(_folder, "pattern.png");
        using (var source = new MagickImage())
        {
            source.ReadPixels(pixels, new PixelReadSettings(size, size, StorageType.Char, "RGB"));
            source.Write(input);
        }
        var fast = await Process(Session(input, "fast") with { Compression = TiffCompression.Deflate, DeflateLevel = 1 });
        var best = await Process(Session(input, "best") with { Compression = TiffCompression.Deflate, DeflateLevel = 9 });
        using var original = new MagickImage(input);
        using var compressed = new MagickImage(best.Request.OutputPath);
        Assert.That(best.OutputBytes, Is.LessThan(fast.OutputBytes));
        Assert.That(original.Compare(compressed, ErrorMetric.Absolute), Is.EqualTo(0));
    }
}
