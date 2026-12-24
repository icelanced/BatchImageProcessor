using System.Diagnostics;
using BatchImageProcessor.Core.Events;
using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Services;

public sealed class BatchProcessor
{
    private int _running;
    public event EventHandler<ProcessingProgressEventArgs>? ProgressChanged;
    public event EventHandler<string>? LogReceived;

    public async Task<BatchStatistics> ProcessAsync(BatchSession session, CancellationToken token = default)
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
            throw new InvalidOperationException("Обработка уже выполняется.");
        try
        {
            session = session with { Files = session.Files.ToList() };
            var operations = session.CreateOperations();
            var requests = BatchFilePlanner.Plan(session);
            var results = new FileResult[requests.Count];
            var clock = Stopwatch.StartNew();
            var sync = new object();
            int completed = 0, failed = 0, cancelled = 0;

            void Progress(FileResult? file = null) => Publish(ProgressChanged,
                new ProcessingProgressEventArgs(requests.Count, completed, failed, cancelled, file));
            void Complete(int index, FileResult file)
            {
                lock (sync)
                {
                    results[index] = file;
                    completed++;
                    if (file.Status == FileStatus.Failed) failed++;
                    if (file.Status == FileStatus.Cancelled) cancelled++;
                    Publish(LogReceived, $"{Path.GetFileName(file.Request.InputPath)}: {file.Status} {file.Error}");
                    Progress(file);
                }
            }

            Publish(LogReceived, $"Запуск: {requests.Count} файлов, {session.Threads} задач. {string.Join(", ", operations.Select(operation => operation.Name))}");
            Progress();
            try
            {
                await Parallel.ForEachAsync(Enumerable.Range(0, requests.Count), new ParallelOptions
                {
                    MaxDegreeOfParallelism = session.Threads,
                    CancellationToken = token,
                    TaskScheduler = TaskScheduler.Default
                }, (index, cancellation) =>
                {
                    Complete(index, ProcessFile(requests[index], session, operations, cancellation));
                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Уже завершённые изображения остаются, остальные получают статус отмены.
                for (int i = 0; i < results.Length; i++)
                    if (results[i] is null)
                        Complete(i, new FileResult(requests[i], FileStatus.Cancelled, 0, 0, 0, TimeSpan.Zero));
            }
            Publish(LogReceived, $"Готово: {completed - failed - cancelled}; ошибок: {failed}; отменено: {cancelled}.");
            return new BatchStatistics(Array.AsReadOnly(results), clock.Elapsed);
        }
        finally { Volatile.Write(ref _running, 0); }
    }

    private static FileResult ProcessFile(BatchFileRequest file, BatchSession session, IReadOnlyList<IImageOperation> operations, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        try { return MagickImageProcessor.Process(file, session, operations, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new FileResult(file, FileStatus.Cancelled, 0, 0, 0, clock.Elapsed);
        }
        catch (Exception ex)
        {
            return new FileResult(file, FileStatus.Failed, 0, 0, 0, clock.Elapsed, ex.Message);
        }
    }

    private void Publish<T>(EventHandler<T>? handlers, T value)
    {
        if (handlers is null) return;
        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            try { handler(this, value); }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }
        }
    }
}
