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
var level = Add("--level", "Уровень ZIP (Deflate) (1–9).", defaults.DeflateLevel);
var quality = Add("--quality", "Качество JPEG (1–100).", defaults.JpegQuality);
var threads = Add("--threads", "Параллельных задач (1–64).", defaults.Threads);
var dates = Add("--preserve-dates", "Сохранить даты исходных файлов.", false);
var recursive = Add("--recursive", "Просмотреть вложенные папки.", false);
var width = Add("--width", "Новая ширина.", defaults.Width);
var height = Add("--height", "Новая высота.", defaults.Height);
var exact = Add("--exact-size", "Изменять пропорции при изменении размера.", !defaults.PreserveAspectRatio);
var rotate = Add("--rotate", "Вращение в градусах.", defaults.Rotation);
var gray = Add("--grayscale", "Оттенки серого.", defaults.Grayscale);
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
                Grayscale = parsed.GetValue(gray)
            };
        }

        string save = parsed.GetValue(saveSession)!;
        string csv = parsed.GetValue(report)!;
        var auxiliary = new[] { save, csv }.Where(path => path.Length > 0).Select(Path.GetFullPath).ToArray();
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (auxiliary.Distinct(comparer).Count() != auxiliary.Length ||
            auxiliary.Intersect(session.Files.Select(Path.GetFullPath), comparer).Any())
            throw new ArgumentException("Путь отчёта или сеанса совпадает с другим файлом.");
        var processor = new BatchProcessor();
        processor.ProgressChanged += (_, e) =>
        {
            if (e.File is { Status: FileStatus.Succeeded } result)
                Console.WriteLine($"{Path.GetFileName(result.Request.InputPath)}: {result.OriginalBytes:N0} → {result.OutputBytes:N0} байт, {result.SavingsPercent:F1}%, {result.Elapsed.TotalSeconds:F2} с");
            else if (e.File is { } file)
                Console.Error.WriteLine($"{file.Status}: {file.Request.InputPath} {file.Error}");
            Console.WriteLine($"[{e.Percent:F0}%] {e.CompletedFiles}/{e.TotalFiles}");
        };

        // System.CommandLine передаёт токен отмены при Ctrl+C.
        var stats = await processor.ProcessAsync(session, token);
        Console.WriteLine($"Итого: {stats.SucceededFiles} успешно, {stats.FailedFiles} ошибок, {stats.CancelledFiles} отменено.");
        Console.WriteLine($"{stats.OriginalBytes:N0} → {stats.OutputBytes:N0} байт; экономия {stats.SavingsPercent:F2}%; коэффициент {stats.CompressionRatio:F2}; {stats.Elapsed.TotalSeconds:F2} с.");
        // Повторная проверка учитывает фактические выходные имена.
        if (auxiliary.Intersect(stats.Results.Select(file => file.Request.OutputPath), comparer).Any())
            throw new ArgumentException("Путь отчёта или сеанса совпадает с результатом обработки.");
        if (!string.IsNullOrEmpty(save))
            SessionStore.Save(save, session);
        if (!string.IsNullOrEmpty(csv))
            StatisticsExporter.SaveCsv(csv, stats);
        return stats.WasCancelled ? 130 : stats.FailedFiles > 0 ? 1 : 0;
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
});

root.Subcommands.Add(process);
root.SetAction(_ => Console.WriteLine(HelpText.Cli));
return await root.Parse(args).InvokeAsync();
