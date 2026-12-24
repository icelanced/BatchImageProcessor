using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Operations;
using BatchImageProcessor.Core.Services;
using ImageMagick;
using NUnit.Framework;

namespace BatchImageProcessor.Tests;

public sealed class ImageProcessorTests
{
    private string _directory = null!;
    private readonly MagickImageProcessor _processor = new();

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BatchImageProcessor.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void ResizeRotateAndConvert()
    {
        string input = CreatePng();
        string output = Path.Combine(_directory, "result.jpg");

        var result = _processor.Process(input, output, new ProcessingOptions
        {
            Operations = [new ResizeOperation(80, 40), new RotateOperation(90)]
        });

        using var image = new MagickImage(output);
        Assert.That(image.Format, Is.EqualTo(MagickFormat.Jpeg));
        Assert.That(image.Width, Is.EqualTo(40));
        Assert.That(image.Height, Is.EqualTo(80));
        Assert.That(result.OutputBytes, Is.EqualTo(new FileInfo(output).Length));
        Assert.That(result.OriginalBytes, Is.EqualTo(new FileInfo(input).Length));
    }

    [TestCase(TiffCompression.None, CompressionMethod.NoCompression)]
    [TestCase(TiffCompression.Lzw, CompressionMethod.LZW)]
    [TestCase(TiffCompression.Deflate, CompressionMethod.Zip)]
    [TestCase(TiffCompression.Jpeg, CompressionMethod.JPEG)]
    [TestCase(TiffCompression.Rle, CompressionMethod.RLE)]
    public void WritesRequestedCompression(TiffCompression method, CompressionMethod expected)
    {
        string output = Path.Combine(_directory, "result.tiff");
        _processor.Process(CreatePng(), output, new ProcessingOptions
        {
            Compression = method
        });

        using var image = new MagickImage(output);
        Assert.That(image.Format, Is.EqualTo(MagickFormat.Tiff));
        Assert.That(image.Compression, Is.EqualTo(expected));
    }

    [Test]
    public void PreservesEveryPageAndCompressesTiff()
    {
        string input = Path.Combine(_directory, "source.tiff");
        using (var images = new MagickImageCollection())
        {
            images.Add(new MagickImage(MagickColors.Red, 120, 80));
            images.Add(new MagickImage(MagickColors.Blue, 100, 60));
            images.Write(input, MagickFormat.Tiff);
        }
        string output = Path.Combine(_directory, "result.tiff");

        var result = _processor.Process(input, output, new ProcessingOptions
        {
            Operations = [new RotateOperation(90)],
            Compression = TiffCompression.Lzw
        });

        using var processed = new MagickImageCollection(output);
        Assert.That(result.PageCount, Is.EqualTo(2));
        Assert.That(processed.Count, Is.EqualTo(2));
        Assert.That(processed[0].Width, Is.EqualTo(80));
        Assert.That(processed[1].Width, Is.EqualTo(60));
        Assert.That(processed.All(page => page.Compression == CompressionMethod.LZW), Is.True);
    }

    [Test]
    public void DeflateLevelsChangeOutputSizeWithoutChangingPixels()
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

        string input = Path.Combine(_directory, "pattern.png");
        using (var original = new MagickImage())
        {
            original.ReadPixels(pixels, new PixelReadSettings(size, size, StorageType.Char, "RGB"));
            original.Write(input);
        }

        var fast = _processor.Process(input, Path.Combine(_directory, "fast.tiff"),
            new ProcessingOptions { Compression = TiffCompression.Deflate, DeflateLevel = 1 });
        var best = _processor.Process(input, Path.Combine(_directory, "best.tiff"),
            new ProcessingOptions { Compression = TiffCompression.Deflate, DeflateLevel = 9 });

        using var source = new MagickImage(input);
        using var compressed = new MagickImage(best.OutputPath);
        Assert.That(best.OutputBytes, Is.LessThan(fast.OutputBytes));
        Assert.That(source.Compare(compressed, ErrorMetric.Absolute), Is.EqualTo(0));
    }

    [Test]
    public void PreservesFileDates()
    {
        string input = CreatePng();
        string output = Path.Combine(_directory, "result.tiff");
        File.SetCreationTimeUtc(input, new DateTime(2020, 5, 1, 10, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(input, new DateTime(2021, 6, 2, 11, 0, 0, DateTimeKind.Utc));

        _processor.Process(input, output, new ProcessingOptions { PreserveDates = true });

        Assert.That(File.GetCreationTimeUtc(output), Is.EqualTo(File.GetCreationTimeUtc(input)));
        Assert.That(File.GetLastWriteTimeUtc(output), Is.EqualTo(File.GetLastWriteTimeUtc(input)));
    }

    [Test]
    public void ExistingDestinationIsProtected()
    {
        string input = CreatePng();
        string output = Path.Combine(_directory, "result.tiff");
        File.WriteAllText(output, "existing");
        Assert.Throws<IOException>(() => _processor.Process(input, output, new ProcessingOptions()));
        Assert.That(File.ReadAllText(output), Is.EqualTo("existing"));
    }

    [Test]
    public void FailedImageOperationLeavesNoPartialFile()
    {
        string input = CreatePng();
        string output = Path.Combine(_directory, "result.tiff");
        var options = new ProcessingOptions { Operations = [new InvalidOperation()] };
        Assert.Throws<ArgumentException>(() => _processor.Process(input, output, options));
        Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { input }));
    }

    private sealed class InvalidOperation() : ImageOperationBase("Ошибка операции")
    {
        public override void Execute(IMagickImage<ushort> image) => throw new ArgumentException("Ошибка операции.");
    }

    private string CreatePng()
    {
        string path = Path.Combine(_directory, "source.png");
        using var image = new MagickImage(MagickColors.Red, 160, 80);
        image.Write(path);
        return path;
    }
}
