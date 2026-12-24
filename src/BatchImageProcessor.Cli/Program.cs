using System.CommandLine;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;

var root = new RootCommand("Пакетная обработка изображений и TIFF-сжатие.");
var process = new Command("process", "Выполнить пакетную обработку.");

Option<T> Add<T>(string name, string description, T defaultValue)
{
    var option = new Option<T>(name) { Description = description, DefaultValueFactory = _ => defaultValue };
    process.Options.Add(option);
    return option;
}

var input = Add<string[]>("--input", "Исходные файлы или папки.", []);
input.AllowMultipleArgumentsPerToken = true;
var output = Add("--output", "Каталог результата.", "");
var format = Add("--format", "original, tiff, jpg, png, bmp или webp.", "tiff");
var compression = Add("--compression", "Метод TIFF-сжатия.", TiffCompression.Lzw);
var level = Add("--level", "Уровень Deflate (1–9).", 6);
var quality = Add("--quality", "Качество JPEG (1–100).", 85);
var threads = Add("--threads", "Параллельных задач (1–64).", Math.Clamp(Environment.ProcessorCount, 1, 4));
var dates = Add("--preserve-dates", "Сохранить даты исходных файлов.", false);
var recursive = Add("--recursive", "Просмотреть вложенные папки.", false);
var width = Add("--width", "Новая ширина.", 0u);
var height = Add("--height", "Новая высота.", 0u);
var exact = Add("--exact-size", "Изменять пропорции при изменении размера.", false);
var rotate = Add("--rotate", "Вращение в градусах.", 0d);
var flipH = Add("--flip-horizontal", "Горизонтальное отражение.", false);
var flipV = Add("--flip-vertical", "Вертикальное отражение.", false);
var gray = Add("--grayscale", "Оттенки серого.", false);
var cropX = Add("--crop-x", "Координата X обрезки.", 0);
var cropY = Add("--crop-y", "Координата Y обрезки.", 0);
var cropW = Add("--crop-width", "Ширина обрезки.", 0u);
var cropH = Add("--crop-height", "Высота обрезки.", 0u);
var sessionPath = Add("--session", "Загрузить сохранённый JSON-сеанс.", "");
var saveSession = Add("--save-session", "Записать конфигурацию в JSON.", "");
var report = Add("--report", "Сохранить CSV-отчёт.", "");

process.SetAction(async (parsed, token) =>
{
    try
    {
        BatchSession session;
        string configPath = parsed.GetValue(sessionPath)!;
        if (!string.IsNullOrWhiteSpace(configPath))
        {
            if (process.Options.Any(option => option != sessionPath && option != saveSession && option != report &&
                parsed.GetResult(option) is { Implicit: false }))
                throw new ArgumentException("С --session доступны только --report и --save-session.");
            session = SessionStore.Load(configPath);
        }
        else
        {
            session = new BatchSession
            {
                Files = BatchFilePlanner.Discover(parsed.GetValue(input)!, parsed.GetValue(recursive)).ToList(),
                OutputDirectory = parsed.GetValue(output)!, Format = parsed.GetValue(format)!,
                Compression = parsed.GetValue(compression), DeflateLevel = parsed.GetValue(level),
                JpegQuality = parsed.GetValue(quality), Threads = parsed.GetValue(threads),
                PreserveDates = parsed.GetValue(dates), Width = parsed.GetValue(width), Height = parsed.GetValue(height),
                PreserveAspectRatio = !parsed.GetValue(exact), Rotation = parsed.GetValue(rotate),
                FlipHorizontal = parsed.GetValue(flipH), FlipVertical = parsed.GetValue(flipV),
                Grayscale = parsed.GetValue(gray), CropX = parsed.GetValue(cropX), CropY = parsed.GetValue(cropY),
                CropWidth = parsed.GetValue(cropW), CropHeight = parsed.GetValue(cropH)
            };
        }

        var options = session.ToProcessingOptions();
        var requests = BatchFilePlanner.Plan(session);
        string save = parsed.GetValue(saveSession)!;
        string csv = parsed.GetValue(report)!;
        EnsureAuxiliaryPath(save, requests);
        EnsureAuxiliaryPath(csv, requests);
        if (!string.IsNullOrEmpty(save) && !string.IsNullOrEmpty(csv) &&
            string.Equals(Path.GetFullPath(save), Path.GetFullPath(csv), OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("Укажите разные пути для JSON-сеанса и CSV-отчёта.");
        if (!string.IsNullOrEmpty(save))
            SessionStore.Save(save, session with { OutputDirectory = Path.GetFullPath(session.OutputDirectory) });

        var processor = new BatchProcessor();
        processor.ProgressChanged += (_, e) => Console.WriteLine($"[{e.Percent:F0}%] {e.CompletedFiles}/{e.TotalFiles}");
        processor.LogReceived += (_, e) =>
        {
            if (e.Level != BatchImageProcessor.Core.Events.ProcessingLogLevel.Information)
                Console.Error.WriteLine($"{e.Level}: {e.InputPath} {e.Message}");
        };
        processor.FileProcessed += (_, e) =>
        {
            if (e.File.Result is { } result)
                Console.WriteLine($"{Path.GetFileName(result.InputPath)}: {result.OriginalBytes:N0} → {result.OutputBytes:N0} байт, {result.SavingsPercent:F1}%, {result.Elapsed.TotalSeconds:F2} с");
        };

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += handler;
        try
        {
            var stats = await processor.ProcessAsync(requests, options, session.Threads, cancellation.Token);
            Console.WriteLine($"Итого: {stats.SucceededFiles} успешно, {stats.FailedFiles} ошибок, {stats.CancelledFiles} отменено.");
            Console.WriteLine($"{stats.OriginalBytes:N0} → {stats.OutputBytes:N0} байт; экономия {stats.SavingsPercent:F2}%; коэффициент {stats.CompressionRatio:F2}; {stats.Elapsed.TotalSeconds:F2} с.");
            if (!string.IsNullOrEmpty(csv))
                StatisticsExporter.SaveCsv(csv, stats);
            return stats.WasCancelled ? 130 : stats.FailedFiles > 0 ? 1 : 0;
        }
        finally { Console.CancelKeyPress -= handler; }
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
});

root.Subcommands.Add(process);
root.SetAction(_ => Console.WriteLine(HelpText.Cli));
if (args.Length != 0 && args[0] != "process" && !args[0].StartsWith('-'))
    return RunLegacy(args);
return await root.Parse(args).InvokeAsync();

static void EnsureAuxiliaryPath(string path, IReadOnlyList<BatchFileRequest> requests)
{
    if (string.IsNullOrEmpty(path)) return;
    string full = Path.GetFullPath(path);
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (requests.Any(r => string.Equals(r.InputPath, full, comparison) || string.Equals(r.OutputPath, full, comparison)))
        throw new ArgumentException("Путь отчёта или сеанса совпадает с изображением.");
}

static int RunLegacy(string[] arguments)
{
    try
    {
        var values = arguments.Where(value => value != "--preserve-dates").ToArray();
        if (values.Length is < 2 or > 4)
            throw new ArgumentException("Укажите входной и выходной файлы. Используйте --help.");
        var method = values.Length >= 3 ? Enum.Parse<TiffCompression>(values[2], true) : TiffCompression.Lzw;
        int level = values.Length == 4 ? int.Parse(values[3]) : method == TiffCompression.Jpeg ? 85 : 6;
        if (values.Length == 4 && method is not (TiffCompression.Deflate or TiffCompression.Jpeg))
            throw new ArgumentException("Уровень применим к JPEG или Deflate.");
        var result = new MagickImageProcessor().Process(values[0], values[1], new ProcessingOptions
        {
            PreserveDates = arguments.Contains("--preserve-dates"),
            TiffCompression = new(method, method == TiffCompression.Deflate ? level : 6,
                method == TiffCompression.Jpeg ? level : 85),
            JpegQuality = method == TiffCompression.Jpeg ? level : 85
        });
        Console.WriteLine($"{result.OriginalBytes:N0} → {result.OutputBytes:N0} байт; {result.SavingsPercent:F1}%; {result.Elapsed.TotalSeconds:F2} с");
        return 0;
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
}
