using BatchImageProcessor.Core.Events;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;
using ImageMagick;
using NUnit.Framework;

namespace BatchImageProcessor.Tests;

public sealed class BatchProcessorTests
{
    private string _folder = null!;
    [SetUp] public void Setup() => Directory.CreateDirectory(_folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
    [TearDown] public void Cleanup() => Directory.Delete(_folder, true);

    private BatchSession CreateBatch(int count)
    {
        var session = new BatchSession { OutputDirectory = Path.Combine(_folder, "result"), Threads = 2 };
        using var image = new MagickImage(MagickColors.Blue, 120, 80);
        for (int i = 0; i < count; i++)
        {
            string path = Path.Combine(_folder, $"input-{i}.png");
            image.Write(path);
            session.Files.Add(path);
        }
        return session;
    }

    [Test]
    public async Task ProcessesBatchReportsProgressErrorsDatesAndStatistics()
    {
        var session = CreateBatch(4);
        File.WriteAllText(session.Files[1], "invalid image");
        var date = new DateTime(2020, 5, 1, 10, 0, 0, DateTimeKind.Utc);
        File.SetCreationTimeUtc(session.Files[0], date);
        File.SetLastWriteTimeUtc(session.Files[0], date);
        var processor = new BatchProcessor();
        var progress = new List<ProcessingProgressEventArgs>();
        var logs = new List<string>();
        processor.ProgressChanged += (_, _) => throw new InvalidOperationException("Ошибка интерфейса.");
        processor.ProgressChanged += (_, value) => progress.Add(value);
        processor.LogReceived += (_, text) => logs.Add(text);
        var stats = await processor.ProcessAsync(session);
        Assert.That(stats.SucceededFiles, Is.EqualTo(3));
        Assert.That(stats.FailedFiles, Is.EqualTo(1));
        Assert.That(stats.Results.Select(file => file.Request.InputPath), Is.EqualTo(session.Files));
        Assert.That(stats.Results[1].Error, Is.Not.Null.And.Not.Empty);
        Assert.That(File.Exists(stats.Results[1].Request.OutputPath), Is.False);
        Assert.That(progress.Select(p => p.CompletedFiles), Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
        Assert.That(progress[^1].Percent, Is.EqualTo(100));
        Assert.That(logs.Any(text => text.Contains("Failed")), Is.True);
        Assert.That(stats.OriginalBytes, Is.EqualTo(stats.Results.Where(f => f.Status == FileStatus.Succeeded).Sum(f => new FileInfo(f.Request.InputPath).Length)));
        Assert.That(stats.OutputBytes, Is.EqualTo(stats.Results.Where(f => f.Status == FileStatus.Succeeded).Sum(f => new FileInfo(f.Request.OutputPath).Length)));
        Assert.That(stats.CompressionRatio, Is.EqualTo((double)stats.OriginalBytes / stats.OutputBytes));
        Assert.That(File.GetCreationTimeUtc(stats.Results[0].Request.OutputPath), Is.EqualTo(date));
        Assert.That(File.GetLastWriteTimeUtc(stats.Results[0].Request.OutputPath), Is.EqualTo(date));
        string report = Path.Combine(_folder, "report.csv");
        StatisticsExporter.SaveCsv(report, stats);
        Assert.That(File.ReadAllText(report), Does.Contain("Failed").And.Contain("ИТОГО"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CancelsUnprocessedFiles(bool beforeStart)
    {
        var session = CreateBatch(4) with { Threads = 1 };
        using var cancellation = new CancellationTokenSource();
        var processor = new BatchProcessor();
        if (beforeStart) cancellation.Cancel();
        else processor.ProgressChanged += (_, value) => { if (value.CompletedFiles == 1) cancellation.Cancel(); };
        var stats = await processor.ProcessAsync(session, cancellation.Token);
        Assert.That(stats.SucceededFiles, Is.EqualTo(beforeStart ? 0 : 1));
        Assert.That(stats.CancelledFiles, Is.EqualTo(beforeStart ? 4 : 3));
        Assert.That(stats.WasCancelled, Is.True);
        Assert.That(stats.Results.Count(file => File.Exists(file.Request.OutputPath)), Is.EqualTo(stats.SucceededFiles));
        Assert.That(Directory.EnumerateFiles(_folder, "*.tmp", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void RejectsInvalidSettings()
    {
        var session = CreateBatch(1);
        Assert.ThrowsAsync<ArgumentException>(() => new BatchProcessor().ProcessAsync(session with { Width = 60 }));
        Assert.ThrowsAsync<ArgumentException>(() => new BatchProcessor().ProcessAsync(session with { Threads = 0 }));
        Assert.ThrowsAsync<ArgumentException>(() => new BatchProcessor().ProcessAsync(session with { DeflateLevel = 0 }));
        Assert.That(Directory.Exists(session.OutputDirectory), Is.False);
    }
}
