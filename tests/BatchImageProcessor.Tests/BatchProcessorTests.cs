using BatchImageProcessor.Core.Events;
using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;
using ImageMagick;
using NUnit.Framework;

namespace BatchImageProcessor.Tests;

public sealed class BatchProcessorTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "BatchImageProcessor.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task ProcessesRealFilesAndReportsErrorsProgressAndStatistics()
    {
        var requests = CreateRequests(4);
        for (int index = 0; index < requests.Length; index++)
        {
            if (index == 1)
            {
                File.WriteAllText(requests[index].InputPath, "invalid image");
                continue;
            }

            using var image = new MagickImage(MagickColors.Blue, 120, 80);
            image.Write(requests[index].InputPath);
        }

        var processor = new BatchProcessor();
        var progress = new List<ProcessingProgressEventArgs>();
        var completed = new List<BatchFileResult>();
        var logs = new List<ProcessingLogEventArgs>();
        processor.ProgressChanged += (_, args) => progress.Add(args);
        processor.FileProcessed += (_, args) => completed.Add(args.File);
        processor.LogReceived += (_, args) => logs.Add(args);

        var statistics = await processor.ProcessAsync(
            requests,
            new ProcessingOptions { Compression = TiffCompression.Deflate, DeflateLevel = 9 },
            maxDegreeOfParallelism: 2);

        Assert.That(statistics.TotalFiles, Is.EqualTo(4));
        Assert.That(statistics.SucceededFiles, Is.EqualTo(3));
        Assert.That(statistics.FailedFiles, Is.EqualTo(1));
        Assert.That(statistics.CancelledFiles, Is.Zero);
        Assert.That(statistics.PageCount, Is.EqualTo(3));
        Assert.That(statistics.Results.Select(result => result.Request), Is.EqualTo(requests));
        Assert.That(statistics.Results[1].Status, Is.EqualTo(BatchFileStatus.Failed));
        Assert.That(statistics.Results[1].ErrorMessage, Is.Not.Null.And.Not.Empty);
        Assert.That(File.Exists(requests[1].OutputPath), Is.False);
        Assert.That(statistics.Elapsed, Is.GreaterThan(TimeSpan.Zero));

        var successfulRequests = requests.Where((_, index) => index != 1);
        Assert.That(statistics.OriginalBytes, Is.EqualTo(successfulRequests.Sum(file => new FileInfo(file.InputPath).Length)));
        Assert.That(statistics.OutputBytes, Is.EqualTo(successfulRequests.Sum(file => new FileInfo(file.OutputPath).Length)));
        Assert.That(statistics.SavedBytes, Is.EqualTo(statistics.OriginalBytes - statistics.OutputBytes));
        Assert.That(statistics.CompressionRatio, Is.EqualTo((double)statistics.OriginalBytes / statistics.OutputBytes));
        Assert.That(statistics.SavingsPercent, Is.EqualTo(
            100.0 * (1.0 - (double)statistics.OutputBytes / statistics.OriginalBytes)));

        Assert.That(progress.Select(item => item.CompletedFiles), Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
        Assert.That(progress.Select(item => item.Percent), Is.EqualTo(new[] { 0d, 25, 50, 75, 100 }));
        Assert.That(progress[^1].FailedFiles, Is.EqualTo(1));
        Assert.That(progress[^1].SucceededFiles, Is.EqualTo(3));
        Assert.That(completed, Is.EquivalentTo(statistics.Results));
        Assert.That(logs.Any(log => log.Level == ProcessingLogLevel.Error &&
            log.InputPath == requests[1].InputPath), Is.True);

        foreach (var request in successfulRequests)
        {
            using var output = new MagickImage(request.OutputPath);
            Assert.That(output.Compression, Is.EqualTo(CompressionMethod.Zip));
        }
    }

    [Test]
    public async Task RunsConcurrentlyButNeverExceedsRequestedLimit()
    {
        var bothStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        int active = 0;
        int maximum = 0;
        var counterLock = new object();
        var processor = new BatchProcessor(new DelegateImageProcessor((request, options, token) =>
        {
            lock (counterLock)
            {
                active++;
                maximum = Math.Max(maximum, active);
                if (active == 2)
                    bothStarted.TrySetResult();
            }

            try
            {
                if (!release.Wait(TimeSpan.FromSeconds(15), token))
                    throw new TimeoutException("Тест не освободил обработчик.");
                return CreateResult(request);
            }
            finally
            {
                lock (counterLock)
                    active--;
            }
        }));

        var processing = processor.ProcessAsync(CreateRequests(8), new ProcessingOptions(), 2);

        try
        {
            await bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(processing.IsCompleted, Is.False);
            Assert.That(Volatile.Read(ref active), Is.EqualTo(2));
        }
        finally
        {
            release.Set();
        }

        var statistics = await processing.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(maximum, Is.EqualTo(2));
        Assert.That(statistics.SucceededFiles, Is.EqualTo(8));
    }

    [Test]
    public async Task CancellationPreservesCompletedResultsAndCancelsRunningAndQueuedFiles()
    {
        var requests = CreateRequests(5);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        int invocations = 0;
        var processor = new BatchProcessor(new DelegateImageProcessor((request, options, token) =>
        {
            int number = Interlocked.Increment(ref invocations);
            if (number == 1)
                return CreateResult(request);

            secondStarted.TrySetResult();
            if (!token.WaitHandle.WaitOne(TimeSpan.FromSeconds(15)))
                throw new TimeoutException("Тест не отправил отмену.");
            token.ThrowIfCancellationRequested();
            return CreateResult(request);
        }));

        var progress = new List<ProcessingProgressEventArgs>();
        var logs = new List<ProcessingLogEventArgs>();
        var completed = new List<BatchFileResult>();
        processor.ProgressChanged += (_, args) => progress.Add(args);
        processor.LogReceived += (_, args) => logs.Add(args);
        processor.FileProcessed += (_, args) => completed.Add(args.File);

        var processing = processor.ProcessAsync(requests, new ProcessingOptions(), 1, cancellation.Token);
        try
        {
            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            cancellation.Cancel();
        }

        var statistics = await processing.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(invocations, Is.EqualTo(2));
        Assert.That(statistics.SucceededFiles, Is.EqualTo(1));
        Assert.That(statistics.CancelledFiles, Is.EqualTo(4));
        Assert.That(statistics.FailedFiles, Is.Zero);
        Assert.That(statistics.WasCancelled, Is.True);
        Assert.That(statistics.OriginalBytes, Is.EqualTo(100));
        Assert.That(statistics.OutputBytes, Is.EqualTo(40));
        Assert.That(statistics.Results[0].Status, Is.EqualTo(BatchFileStatus.Succeeded));
        Assert.That(statistics.Results.Skip(1).All(result => result.Status == BatchFileStatus.Cancelled), Is.True);
        Assert.That(progress.Select(item => item.CompletedFiles), Is.EqualTo(Enumerable.Range(0, 6)));
        Assert.That(progress[^1].Percent, Is.EqualTo(100));
        Assert.That(completed, Is.EquivalentTo(statistics.Results));
        Assert.That(logs.Count(log => log.Level == ProcessingLogLevel.Warning &&
            log.InputPath is not null), Is.EqualTo(4));
    }

    [Test]
    public async Task PreCancelledBatchDoesNotStartAnyFiles()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        int invocations = 0;
        var processor = new BatchProcessor(new DelegateImageProcessor((request, options, token) =>
        {
            Interlocked.Increment(ref invocations);
            return CreateResult(request);
        }));

        var statistics = await processor.ProcessAsync(CreateRequests(3), new ProcessingOptions(), 2, cancellation.Token);

        Assert.That(invocations, Is.Zero);
        Assert.That(statistics.CancelledFiles, Is.EqualTo(3));
        Assert.That(statistics.WasCancelled, Is.True);
        Assert.That(statistics.OutputBytes, Is.Zero);
        Assert.That(statistics.CompressionRatio, Is.Zero);
        Assert.That(statistics.SavingsPercent, Is.Zero);
    }

    [Test]
    public async Task CancellationDuringRealImageOperationLeavesNoTemporaryOrOutputFiles()
    {
        var requests = CreateRequests(2);
        foreach (var request in requests)
        {
            using var image = new MagickImage(MagickColors.Red, 120, 80);
            image.Write(request.InputPath);
        }

        using var cancellation = new CancellationTokenSource();
        var processor = new BatchProcessor();
        var statistics = await processor.ProcessAsync(requests,
            new ProcessingOptions { Operations = [new CancelOperation(cancellation)] },
            1, cancellation.Token);

        Assert.That(statistics.CancelledFiles, Is.EqualTo(2));
        Assert.That(statistics.SucceededFiles, Is.Zero);
        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(requests.Select(file => file.InputPath)));
    }

    [Test]
    public async Task EmptyBatchReportsCompletedProgressAndZeroStatistics()
    {
        var processor = new BatchProcessor();
        var progress = new List<ProcessingProgressEventArgs>();
        processor.ProgressChanged += (_, args) => progress.Add(args);

        var statistics = await processor.ProcessAsync([], new ProcessingOptions());

        Assert.That(statistics.Results, Is.Empty);
        Assert.That(statistics.TotalFiles, Is.Zero);
        Assert.That(statistics.WasCancelled, Is.False);
        Assert.That(statistics.SavedBytes, Is.Zero);
        Assert.That(progress, Has.Count.EqualTo(1));
        Assert.That(progress[0].Percent, Is.EqualTo(100));
    }

    [Test]
    public void RejectsDuplicateDestinationsAndOutputsMatchingInputs()
    {
        var requests = CreateRequests(2);
        var processor = new BatchProcessor();

        Assert.ThrowsAsync<ArgumentException>(() => processor.ProcessAsync(
            [requests[0], requests[1] with { OutputPath = requests[0].OutputPath }], new ProcessingOptions()));
        Assert.ThrowsAsync<ArgumentException>(() => processor.ProcessAsync(
            [requests[0], requests[1] with { OutputPath = requests[0].InputPath }], new ProcessingOptions()));
        Assert.That(Directory.GetFiles(_directory), Is.Empty);
    }

    [Test]
    public void RejectsNonPositiveConcurrency()
    {
        var processor = new BatchProcessor();
        Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            processor.ProcessAsync(CreateRequests(1), new ProcessingOptions(), 0));
    }

    [Test]
    public async Task CanBeReusedAfterCancellationAndRejectsAnOverlappingRun()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        int invocations = 0;
        var processor = new BatchProcessor(new DelegateImageProcessor((request, options, token) =>
        {
            if (Interlocked.Increment(ref invocations) == 1)
            {
                started.TrySetResult();
                if (!token.WaitHandle.WaitOne(TimeSpan.FromSeconds(15)))
                    throw new TimeoutException("Тест не отправил отмену.");
                token.ThrowIfCancellationRequested();
            }
            return CreateResult(request);
        }));

        var firstRun = processor.ProcessAsync(CreateRequests(1), new ProcessingOptions(), 1, cancellation.Token);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.ThrowsAsync<InvalidOperationException>(() =>
                processor.ProcessAsync(CreateRequests(1), new ProcessingOptions()));
        }
        finally
        {
            cancellation.Cancel();
        }

        Assert.That((await firstRun.WaitAsync(TimeSpan.FromSeconds(10))).WasCancelled, Is.True);
        Assert.That((await processor.ProcessAsync(CreateRequests(1), new ProcessingOptions())).SucceededFiles,
            Is.EqualTo(1));
    }

    [Test]
    public async Task SubscriberFailureDoesNotInterruptProcessingOrOtherSubscribers()
    {
        var processor = new BatchProcessor(new DelegateImageProcessor(
            (request, options, token) => CreateResult(request)));
        int notifications = 0;
        processor.ProgressChanged += (_, _) => throw new InvalidOperationException("Ошибка интерфейса.");
        processor.ProgressChanged += (_, _) => notifications++;

        var statistics = await processor.ProcessAsync(CreateRequests(3), new ProcessingOptions());

        Assert.That(statistics.SucceededFiles, Is.EqualTo(3));
        Assert.That(notifications, Is.EqualTo(4));
    }

    private BatchFileRequest[] CreateRequests(int count) =>
        Enumerable.Range(0, count).Select(index => new BatchFileRequest(
            Path.Combine(_directory, $"input-{index}.png"),
            Path.Combine(_directory, $"output-{index}.tiff"))).ToArray();

    private static ProcessingResult CreateResult(BatchFileRequest request) =>
        new(request.InputPath, request.OutputPath, 100, 40, 1, TimeSpan.FromMilliseconds(10));

    private sealed class CancelOperation(CancellationTokenSource cancellation) : IImageOperation
    {
        public string Name => "Отмена во время обработки";
        public void Execute(IMagickImage<ushort> image) => cancellation.Cancel();
    }

    private sealed class DelegateImageProcessor(
        Func<BatchFileRequest, ProcessingOptions, CancellationToken, ProcessingResult> process) : IImageProcessor
    {
        public ProcessingResult Process(
            string inputPath, string outputPath, ProcessingOptions options,
            CancellationToken cancellationToken = default) =>
            process(new BatchFileRequest(inputPath, outputPath), options, cancellationToken);
    }
}
