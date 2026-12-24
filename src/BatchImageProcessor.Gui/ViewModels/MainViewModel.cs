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
    public string Status => _file?.Status switch
    {
        BatchFileStatus.Succeeded => "Готово",
        BatchFileStatus.Failed => "Ошибка",
        BatchFileStatus.Cancelled => "Отменён",
        _ => "Ожидает"
    };

    public string Before => _file?.Result is { } result ? $"{result.OriginalBytes:N0}" : "—";
    public string After => _file?.Result is { } result ? $"{result.OutputBytes:N0}" : "—";
    public string Ratio => _file?.Result is { } result ? $"{result.CompressionRatio:F2}" : "—";
    public string Savings => _file?.Result is { } result ? $"{result.SavingsPercent:F1}%" : "—";
    public string Time => _file is { } file ? $"{file.Elapsed.TotalSeconds:F2} с" : "—";
    public string Detail => _file?.ErrorMessage ?? _file?.Request.OutputPath ?? "";

    public void Apply(BatchFileResult file)
    {
        _file = file;
        Notify(null);
    }

    public void Reset()
    {
        _file = null;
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
    public TiffCompression[] CompressionMethods { get; } = Enum.GetValues<TiffCompression>();

    public BatchSession Settings { get; private set; } = new();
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
    public bool Busy { get => _busy; set { Set(ref _busy, value); Notify(nameof(CanEdit)); } }
    public bool CanEdit => !Busy;

    public BatchSession Capture() => Settings with { Files = Files.Select(file => file.Path).ToList() };

    public void Restore(BatchSession session)
    {
        Files.Clear();
        foreach (string file in session.Files)
            Files.Add(new FileRow(file));

        Settings = session;
        Notify(nameof(Settings));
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
