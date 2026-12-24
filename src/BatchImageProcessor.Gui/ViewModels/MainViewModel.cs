using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;

namespace BatchImageProcessor.Gui.ViewModels;

public sealed class FileRow : Bindable
{
    public FileRow(string path) => Path = path;
    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    private string _status = "Ожидает";
    private string _before = "—", _after = "—", _ratio = "—", _savings = "—", _time = "—", _detail = "";
    public string Status { get => _status; set => Set(ref _status, value); }
    public string Before { get => _before; set => Set(ref _before, value); }
    public string After { get => _after; set => Set(ref _after, value); }
    public string Ratio { get => _ratio; set => Set(ref _ratio, value); }
    public string Savings { get => _savings; set => Set(ref _savings, value); }
    public string Time { get => _time; set => Set(ref _time, value); }
    public string Detail { get => _detail; set => Set(ref _detail, value); }

    public void Apply(BatchFileResult file)
    {
        Status = file.Status switch
        {
            BatchFileStatus.Succeeded => "Готово", BatchFileStatus.Failed => "Ошибка", _ => "Отменён"
        };
        Time = $"{file.Elapsed.TotalSeconds:F2} с";
        Detail = file.ErrorMessage ?? file.Request.OutputPath;
        if (file.Result is { } result)
        {
            Before = $"{result.OriginalBytes:N0}";
            After = $"{result.OutputBytes:N0}";
            Ratio = $"{result.CompressionRatio:F2}";
            Savings = $"{result.SavingsPercent:F1}%";
        }
    }

    public void Reset()
    {
        Status = "Ожидает";
        Before = After = Ratio = Savings = Time = "—";
        Detail = "";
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
    public TiffCompression[] CompressionMethods => Enum.GetValues<TiffCompression>();
    private string _outputDirectory = "", _format = "tiff", _message = "Добавьте изображения для обработки.";
    private TiffCompression _compression = TiffCompression.Lzw;
    private double _progress;
    private bool _busy;
    public string OutputDirectory { get => _outputDirectory; set => Set(ref _outputDirectory, value); }
    public string Format { get => _format; set => Set(ref _format, value); }
    public TiffCompression Compression { get => _compression; set => Set(ref _compression, value); }
    public string Message { get => _message; set => Set(ref _message, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
    public bool Busy { get => _busy; set { Set(ref _busy, value); Notify(nameof(CanEdit)); } }
    public bool CanEdit => !Busy;
    private string _threads = "4", _level = "6", _quality = "85", _width = "0", _height = "0",
        _rotation = "0", _cropX = "0", _cropY = "0", _cropWidth = "0", _cropHeight = "0";
    private bool _dates = true, _aspect = true, _horizontal, _vertical, _gray;
    public string Threads { get => _threads; set => Set(ref _threads, value); }
    public string Level { get => _level; set => Set(ref _level, value); }
    public string Quality { get => _quality; set => Set(ref _quality, value); }
    public string Width { get => _width; set => Set(ref _width, value); }
    public string Height { get => _height; set => Set(ref _height, value); }
    public string Rotation { get => _rotation; set => Set(ref _rotation, value); }
    public string CropX { get => _cropX; set => Set(ref _cropX, value); }
    public string CropY { get => _cropY; set => Set(ref _cropY, value); }
    public string CropWidth { get => _cropWidth; set => Set(ref _cropWidth, value); }
    public string CropHeight { get => _cropHeight; set => Set(ref _cropHeight, value); }
    public bool PreserveDates { get => _dates; set => Set(ref _dates, value); }
    public bool Aspect { get => _aspect; set => Set(ref _aspect, value); }
    public bool Horizontal { get => _horizontal; set => Set(ref _horizontal, value); }
    public bool Vertical { get => _vertical; set => Set(ref _vertical, value); }
    public bool Gray { get => _gray; set => Set(ref _gray, value); }

    public BatchSession Capture() => new()
    {
        Files = Files.Select(file => file.Path).ToList(), OutputDirectory = OutputDirectory,
        Format = Format, Compression = Compression, DeflateLevel = int.Parse(Level),
        JpegQuality = int.Parse(Quality), Threads = int.Parse(Threads), PreserveDates = PreserveDates,
        Width = uint.Parse(Width), Height = uint.Parse(Height), PreserveAspectRatio = Aspect,
        Rotation = double.Parse(Rotation), FlipHorizontal = Horizontal, FlipVertical = Vertical, Grayscale = Gray,
        CropX = int.Parse(CropX), CropY = int.Parse(CropY),
        CropWidth = uint.Parse(CropWidth), CropHeight = uint.Parse(CropHeight)
    };

    public void Restore(BatchSession session)
    {
        Files.Clear();
        foreach (string file in session.Files)
            Files.Add(new FileRow(file));
        OutputDirectory = session.OutputDirectory;
        Format = session.Format;
        Compression = session.Compression;
        Level = session.DeflateLevel.ToString();
        Quality = session.JpegQuality.ToString();
        Threads = session.Threads.ToString();
        PreserveDates = session.PreserveDates;
        Width = session.Width.ToString();
        Height = session.Height.ToString();
        Aspect = session.PreserveAspectRatio;
        Rotation = session.Rotation.ToString();
        Horizontal = session.FlipHorizontal;
        Vertical = session.FlipVertical;
        Gray = session.Grayscale;
        CropX = session.CropX.ToString();
        CropY = session.CropY.ToString();
        CropWidth = session.CropWidth.ToString();
        CropHeight = session.CropHeight.ToString();
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        var existing = Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
            if (existing.Add(path))
                Files.Add(new FileRow(path));
    }
}
