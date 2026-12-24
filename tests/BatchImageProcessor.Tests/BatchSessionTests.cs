using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;
using BatchImageProcessor.Core.Operations;
using NUnit.Framework;

namespace BatchImageProcessor.Tests;

public sealed class BatchSessionTests
{
    private string _folder = null!;
    [SetUp] public void Setup() => Directory.CreateDirectory(_folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
    [TearDown] public void Cleanup() => Directory.Delete(_folder, true);

    [Test]
    public void SessionRoundTripPreservesAllOptions()
    {
        var path = Path.Combine(_folder, "session.json");
        var data = new BatchSession
        {
            Files = [Path.Combine(_folder, "image.png")], OutputDirectory = _folder,
            Format = "tiff", Compression = TiffCompression.Deflate, DeflateLevel = 9,
            Threads = 3, PreserveDates = false, Width = 600, Height = 400, Rotation = 90,
            CropWidth = 100, CropHeight = 100, FlipHorizontal = true, Grayscale = true
        };
        SessionStore.Save(path, data);
        var loaded = SessionStore.Load(path);

        Assert.That(loaded.Files, Is.EqualTo(data.Files));
        Assert.That(loaded.OutputDirectory, Is.EqualTo(data.OutputDirectory));
        Assert.That(loaded with { Files = data.Files }, Is.EqualTo(data));
        Assert.That(loaded.ToProcessingOptions().Operations.Select(operation => operation.GetType()),
            Is.EqualTo(new[] { typeof(CropOperation), typeof(ResizeOperation), typeof(RotateOperation),
                typeof(FlipOperation), typeof(GrayscaleOperation) }));
    }

    [Test]
    public void PlannerAvoidsCollisionsAndExistingOutputs()
    {
        string existing = Path.Combine(_folder, "scan.tiff");
        File.WriteAllText(existing, "existing");
        var session = new BatchSession
        {
            Files = [Path.Combine(_folder, "a", "scan.png"), Path.Combine(_folder, "b", "scan.jpg"), existing],
            OutputDirectory = _folder, Format = "tiff"
        };
        var requests = BatchFilePlanner.Plan(session);

        Assert.That(requests.Select(request => Path.GetFileName(request.OutputPath)),
            Is.EqualTo(new[] { "scan_2.tiff", "scan_3.tiff", "scan_4.tiff" }));
        Assert.That(File.ReadAllText(existing), Is.EqualTo("existing"));
    }

    [Test]
    public void DiscoversOnlySupportedImagesAndRespectsRecursion()
    {
        string nested = Directory.CreateDirectory(Path.Combine(_folder, "nested")).FullName;
        string png = Path.Combine(_folder, "one.PNG");
        string tif = Path.Combine(nested, "two.tif");
        File.WriteAllText(png, "");
        File.WriteAllText(tif, "");
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "");
        Assert.That(BatchFilePlanner.Discover([_folder]), Is.EqualTo(new[] { png }));
        Assert.That(BatchFilePlanner.Discover([_folder, png], true), Is.EquivalentTo(new[] { png, tif }));
    }

    [Test]
    public void ValidatesSizeAndThreadCount()
    {
        Assert.Throws<ArgumentException>(() => new BatchSession { Width = 50 }.ToProcessingOptions());
        Assert.Throws<ArgumentOutOfRangeException>(() => new BatchSession { Threads = 0 }.ToProcessingOptions());
    }

    [Test]
    public async Task ExportsReportWithErrorAndTotals()
    {
        var session = new BatchSession { OutputDirectory = _folder, Files = [Path.Combine(_folder, "missing.png")] };
        var stats = await new BatchProcessor().ProcessAsync(BatchFilePlanner.Plan(session), session.ToProcessingOptions());
        string path = Path.Combine(_folder, "report.csv");
        StatisticsExporter.SaveCsv(path, stats);
        string csv = File.ReadAllText(path);
        Assert.That(csv, Does.Contain("Failed").And.Contain("ИТОГО").And.Contain("missing.png"));
    }
}
