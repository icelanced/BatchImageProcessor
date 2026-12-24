using System.Diagnostics;
using BatchImageProcessor.Core.Events;
using BatchImageProcessor.Core.Interfaces;
using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Services;

/// <summary>Обрабатывает независимые файлы параллельно с ограничением количества рабочих задач.</summary>
public sealed class BatchProcessor
{
    private readonly IImageProcessor _imageProcessor;
    private int _isRunning;

    public BatchProcessor() : this(new MagickImageProcessor())
    {
    }

    public BatchProcessor(IImageProcessor imageProcessor)
    {
        _imageProcessor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
    }

    /// <summary>Начальный прогресс и изменение после каждого завершённого задания.</summary>
    public event EventHandler<ProcessingProgressEventArgs>? ProgressChanged;
    /// <summary>Ровно одно итоговое событие на каждое задание.</summary>
    public event EventHandler<FileProcessedEventArgs>? FileProcessed;
    /// <summary>Сообщения о запуске, результатах и ошибках.</summary>
    public event EventHandler<ProcessingLogEventArgs>? LogReceived;

    /// <summary>
    /// Возвращает статистику в исходном порядке заданий, в том числе при отмене.
    /// Ошибки отдельных файлов отражаются в результатах. Некорректные параметры
    /// пакета приводят к исключению до записи файлов.
    /// </summary>
    public async Task<BatchStatistics> ProcessAsync(
        IEnumerable<BatchFileRequest> files,
        ProcessingOptions options,
        int maxDegreeOfParallelism = 4,
        CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
            throw new InvalidOperationException("Этот обработчик уже выполняет пакет.");

        try
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDegreeOfParallelism);
            options.Validate();

            var requests = ValidateRequests(files);
            // Фиксируем состав операций перед запуском. Операции должны быть потокобезопасными.
            var batchOptions = options with { Operations = Array.AsReadOnly(options.Operations.ToArray()) };
            return await RunAsync(requests, batchOptions, maxDegreeOfParallelism, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _isRunning, 0);
        }
    }

    private async Task<BatchStatistics> RunAsync(
        BatchFileRequest[] requests, ProcessingOptions options,
        int maxDegreeOfParallelism, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var results = new BatchFileResult[requests.Length];
        var eventLock = new object();
        int succeeded = 0;
        int failed = 0;
        int cancelled = 0;

        void ReportProgress() => Publish(ProgressChanged,
            new ProcessingProgressEventArgs(requests.Length, succeeded, failed, cancelled));

        void Log(ProcessingLogLevel level, string message, string? inputPath = null)
        {
            lock (eventLock)
                Publish(LogReceived, new ProcessingLogEventArgs(level, message, inputPath));
        }

        void Complete(int index, BatchFileResult file)
        {
            lock (eventLock)
            {
                results[index] = file;
                switch (file.Status)
                {
                    case BatchFileStatus.Succeeded:
                        succeeded++;
                        Log(ProcessingLogLevel.Information, "Файл обработан.", file.Request.InputPath);
                        break;
                    case BatchFileStatus.Failed:
                        failed++;
                        Log(ProcessingLogLevel.Error, file.ErrorMessage!, file.Request.InputPath);
                        break;
                    case BatchFileStatus.Cancelled:
                        cancelled++;
                        Log(ProcessingLogLevel.Warning, "Обработка отменена.", file.Request.InputPath);
                        break;
                }
                Publish(FileProcessed, new FileProcessedEventArgs(file));
                ReportProgress();
            }
        }

        Log(ProcessingLogLevel.Information,
            $"Запуск обработки: {requests.Length} файлов, до {maxDegreeOfParallelism} параллельно.");
        ReportProgress();

        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, requests.Length),
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = maxDegreeOfParallelism,
                    CancellationToken = cancellationToken,
                    TaskScheduler = TaskScheduler.Default
                },
                (index, token) =>
                {
                    var request = requests[index];
                    Log(ProcessingLogLevel.Information, "Начата обработка файла.", request.InputPath);
                    var file = ProcessFile(request, options, token);
                    Complete(index, file);
                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Parallel.ForEachAsync ждёт завершения уже запущенных обработчиков.
            // Задания, до которых очередь не дошла, тоже получают итоговый статус.
            for (int index = 0; index < requests.Length; index++)
            {
                if (results[index] is null)
                    Complete(index, BatchFileResult.Cancel(requests[index]));
            }
        }

        stopwatch.Stop();
        var statistics = new BatchStatistics(results, stopwatch.Elapsed);
        Log(statistics.WasCancelled ? ProcessingLogLevel.Warning : ProcessingLogLevel.Information,
            $"Пакет завершён. Успешно: {succeeded}, ошибок: {failed}, отменено: {cancelled}.");
        return statistics;
    }

    private BatchFileResult ProcessFile(
        BatchFileRequest request, ProcessingOptions options, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = _imageProcessor.Process(
                request.InputPath, request.OutputPath, options, cancellationToken);
            return BatchFileResult.Success(request, result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return BatchFileResult.Cancel(request, stopwatch.Elapsed);
        }
        catch (Exception exception)
        {
            return BatchFileResult.Failure(request, exception.Message, stopwatch.Elapsed);
        }
    }

    private static BatchFileRequest[] ValidateRequests(IEnumerable<BatchFileRequest> files)
    {
        var requests = files.Select(file =>
        {
            ArgumentNullException.ThrowIfNull(file);
            return new BatchFileRequest(
                Path.GetFullPath(file.InputPath), Path.GetFullPath(file.OutputPath));
        }).ToArray();

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var inputs = requests.Select(file => file.InputPath).ToHashSet(comparer);
        var outputs = new HashSet<string>(comparer);
        foreach (var request in requests)
        {
            if (inputs.Contains(request.OutputPath))
                throw new ArgumentException("Выходной путь совпадает с исходным файлом пакета.", nameof(files));
            if (!outputs.Add(request.OutputPath))
                throw new ArgumentException("Несколько заданий используют один выходной путь.", nameof(files));
        }
        return requests;
    }

    // Подписчики вызываются последовательно. Ошибка отображения прогресса
    // не должна прерывать обработку или мешать остальным подписчикам.
    private void Publish<T>(EventHandler<T>? handlers, T args) where T : EventArgs
    {
        if (handlers is null)
            return;

        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, args);
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Ошибка подписчика {typeof(T).Name}: {exception}");
            }
        }
    }
}
