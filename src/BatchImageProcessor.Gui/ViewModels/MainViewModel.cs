using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;

namespace BatchImageProcessor.Gui.ViewModels;

public sealed class FileRow(string path) : Bindable
{
    private BatchFileResult? _file;
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path);
    public long InputBytes { get; } = ReadSize(path);
    public string Status => _file?.Status switch
    {
        BatchFileStatus.Succeeded => "Готово",
        BatchFileStatus.Failed => "Ошибка",
        BatchFileStatus.Cancelled => "Отменён",
        _ => "Ожидает"
    };

    public string Before => $"{_file?.Result?.OriginalBytes ?? InputBytes:N0}";
    public string After => _file?.Result is { } result ? $"{result.OutputBytes:N0}" : "—";
    public string Ratio => _file?.Result is { } result ? $"{result.CompressionRatio:F2}" : "—";
    public string Savings => _file?.Result is { } result ? $"{result.SavingsPercent:F1}%" : "—";
    public string Time => _file is { } file ? $"{file.Elapsed.TotalSeconds:F2} с" : "—";
    public string Detail => _file?.ErrorMessage ?? _file?.Request.OutputPath ?? "";

    private static long ReadSize(string path)
    {
        try { return new System.IO.FileInfo(path).Length; }
        catch (System.IO.IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    public void Apply(BatchFileResult? file)
    {
        _file = file;
        Notify(null);
    }

}

public abstract class Bindable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        Notify(property);
    }
    protected void Notify(string? property) => PropertyChanged?.Invoke(this, new(property));
}

public sealed class MainViewModel : Bindable
{
    public ObservableCollection<FileRow> Files { get; } = [];
    public ObservableCollection<string> Logs { get; } = [];
    public IReadOnlyList<string> Formats => BatchFilePlanner.Formats;

    public BatchSession Settings { get; private set; } = new();
    public IReadOnlyDictionary<TiffCompression, string> CompressionLabels { get; } =
        new Dictionary<TiffCompression, string>
        {
            [TiffCompression.None] = "Без сжатия",
            [TiffCompression.Lzw] = "LZW · без потерь",
            [TiffCompression.Deflate] = "Deflate · без потерь",
            [TiffCompression.Jpeg] = "JPEG · с потерями",
            [TiffCompression.Rle] = "RLE · без потерь"
        };

    public MainViewModel() => Files.CollectionChanged += (_, _) =>
    {
        Statistics = null;
        Notify(nameof(FileCount));
    };

    public string FileCount => $"Файлов: {Files.Count}";
    private BatchStatistics? _statistics;
    public BatchStatistics? Statistics
    {
        get => _statistics;
        set
        {
            _statistics = value;
            Notify(nameof(BeforeTotal));
            Notify(nameof(AfterTotal));
            Notify(nameof(SavingsTotal));
            Notify(nameof(RatioTotal));
            Notify(nameof(TimeTotal));
            Notify(nameof(HasStatistics));
        }
    }
    public bool HasStatistics => Statistics is not null && CanEdit;
    public string BeforeTotal => SizeText(Statistics?.OriginalBytes ?? Files.Sum(file => file.InputBytes));
    public string AfterTotal => Statistics is { } stats ? SizeText(stats.OutputBytes) : "—";
    public string SavingsTotal => Statistics is { } stats ? $"{stats.SavingsPercent:F1}%" : "—";
    public string RatioTotal => Statistics is { } stats ? $"Коэффициент {stats.CompressionRatio:F2}×" : "Коэффициент —";
    public string TimeTotal => Statistics is { } stats ? $"Время {stats.Elapsed.TotalSeconds:F2} с" : "Время —";

    private static string SizeText(long bytes) => bytes >= 1_000_000
        ? $"{bytes / 1_000_000.0:F2} МБ" : $"{bytes / 1000.0:F1} КБ";

    public string Format
    {
        get => Settings.Format;
        set { Settings.Format = value; Notify(nameof(Format)); }
    }

    public TiffCompression Compression
    {
        get => Settings.Compression;
        set { Settings.Compression = value; Notify(nameof(Compression)); }
    }
    public string OutputDirectory
    {
        get => Settings.OutputDirectory;
        set
        {
            Settings.OutputDirectory = value;
            Notify(nameof(OutputDirectory));
        }
    }

    private string _message = "Добавьте изображения для обработки.";
    private double _progress;
    private bool _busy;
    public string Message { get => _message; set => Set(ref _message, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
    public bool Busy { get => _busy; set { Set(ref _busy, value); Notify(nameof(CanEdit)); Notify(nameof(HasStatistics)); } }
    public bool CanEdit => !Busy;

    public BatchSession Capture() => Settings with { Files = Files.Select(file => file.Path).ToList() };

    public void Restore(BatchSession session)
    {
        Files.Clear();
        foreach (string file in session.Files)
            Files.Add(new FileRow(file));

        SetSettings(session);
    }

    public void ResetResults()
    {
        Statistics = null;
        Logs.Clear();
        Progress = 0;
        foreach (var file in Files)
            file.Apply(null);
    }

    public void ResetSettings() => SetSettings(new BatchSession { OutputDirectory = OutputDirectory });

    private void SetSettings(BatchSession session)
    {
        // Ранее сохранённые значения могли выходить за диапазон ползунков.
        session.DeflateLevel = Math.Clamp(session.DeflateLevel, 1, 9);
        session.JpegQuality = Math.Clamp(session.JpegQuality, 1, 100);
        Settings = session;
        Notify(nameof(Settings));
        Notify(nameof(Format));
        Notify(nameof(Compression));
        Notify(nameof(OutputDirectory));
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        var existing = Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
            if (existing.Add(path))
                Files.Add(new FileRow(path));
    }
}
