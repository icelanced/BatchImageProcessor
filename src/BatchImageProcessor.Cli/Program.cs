using System.CommandLine;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;

var root = new RootCommand("Пакетная обработка изображений и TIFF-сжатие.");
var process = new Command("process", "Выполнить пакетную обработку.");
var defaults = new BatchSession();

Option<T> Add<T>(string name, string description, T defaultValue)
{
    var option = new Option<T>(name) { Description = description, DefaultValueFactory = _ => defaultValue };
    process.Options.Add(option);
    return option;
}

var input = Add<string[]>("--input", "Исходные файлы или папки.", []);
input.AllowMultipleArgumentsPerToken = true;
var output = Add("--output", "Каталог результата.", defaults.OutputDirectory);
var format = Add("--format", "original, tiff, jpg, png, bmp или webp.", defaults.Format);
var compression = Add("--compression", "Метод TIFF-сжатия.", defaults.Compression);
var level = Add("--level", "Уровень Deflate (1–9).", defaults.DeflateLevel);
var quality = Add("--quality", "Качество JPEG (1–100).", defaults.JpegQuality);
var threads = Add("--threads", "Параллельных задач (1–64).", defaults.Threads);
var dates = Add("--preserve-dates", "Сохранить даты исходных файлов.", false);
var recursive = Add("--recursive", "Просмотреть вложенные папки.", false);
var width = Add("--width", "Новая ширина.", defaults.Width);
var height = Add("--height", "Новая высота.", defaults.Height);
var exact = Add("--exact-size", "Изменять пропорции при изменении размера.", !defaults.PreserveAspectRatio);
var rotate = Add("--rotate", "Вращение в градусах.", defaults.Rotation);
var flipH = Add("--flip-horizontal", "Горизонтальное отражение.", defaults.FlipHorizontal);
var flipV = Add("--flip-vertical", "Вертикальное отражение.", defaults.FlipVertical);
var gray = Add("--grayscale", "Оттенки серого.", defaults.Grayscale);
var cropX = Add("--crop-x", "Координата X обрезки.", defaults.CropX);
var cropY = Add("--crop-y", "Координата Y обрезки.", defaults.CropY);
var cropW = Add("--crop-width", "Ширина обрезки.", defaults.CropWidth);
var cropH = Add("--crop-height", "Высота обрезки.", defaults.CropHeight);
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
            SessionStore.Save(save, session);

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

        // System.CommandLine передаёт токен отмены при Ctrl+C.
        var stats = await processor.ProcessAsync(requests, options, session.Threads, token);
        Console.WriteLine($"Итого: {stats.SucceededFiles} успешно, {stats.FailedFiles} ошибок, {stats.CancelledFiles} отменено.");
        Console.WriteLine($"{stats.OriginalBytes:N0} → {stats.OutputBytes:N0} байт; экономия {stats.SavingsPercent:F2}%; коэффициент {stats.CompressionRatio:F2}; {stats.Elapsed.TotalSeconds:F2} с.");
        if (!string.IsNullOrEmpty(csv))
            StatisticsExporter.SaveCsv(csv, stats);
        return stats.WasCancelled ? 130 : stats.FailedFiles > 0 ? 1 : 0;
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
});

root.Subcommands.Add(process);
root.SetAction(_ => Console.WriteLine(HelpText.Cli));
return await root.Parse(args).InvokeAsync();

static void EnsureAuxiliaryPath(string path, IReadOnlyList<BatchFileRequest> requests)
{
    if (string.IsNullOrEmpty(path)) return;
    string full = Path.GetFullPath(path);
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (requests.Any(r => string.Equals(r.InputPath, full, comparison) || string.Equals(r.OutputPath, full, comparison)))
        throw new ArgumentException("Путь отчёта или сеанса совпадает с изображением.");
}
