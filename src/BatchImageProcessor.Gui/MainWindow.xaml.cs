using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;
using Microsoft.Win32;

namespace BatchImageProcessor.Gui;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly BatchProcessor _processor = new();
    private CancellationTokenSource? _cancellation;
    public BatchStatistics? Statistics { get; private set; }
    private static string SettingsPath => Environment.GetEnvironmentVariable("BATCHIMAGE_SETTINGS") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatchImageProcessor", "settings.json");

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string? property = null) => PropertyChanged?.Invoke(this, new(property));
    public ObservableCollection<FileRow> Files { get; } = [];
    public ObservableCollection<string> Logs { get; } = [];
    public BatchSession Settings { get; private set; } = new();
    public IReadOnlyList<string> Formats => BatchFilePlanner.Formats;
    public IReadOnlyDictionary<TiffCompression, string> CompressionLabels { get; } = new Dictionary<TiffCompression, string>
    {
        [TiffCompression.None] = "Без сжатия", [TiffCompression.Lzw] = "LZW · без потерь",
        [TiffCompression.Deflate] = "ZIP (Deflate) · без потерь", [TiffCompression.Jpeg] = "JPEG · с потерями",
        [TiffCompression.Rle] = "RLE · без потерь"
    };
    public string Format { get => Settings.Format; set { Settings.Format = value; Notify(nameof(Format)); } }
    public TiffCompression Compression { get => Settings.Compression; set { Settings.Compression = value; Notify(nameof(Compression)); } }
    public string OutputDirectory { get => Settings.OutputDirectory; set { Settings.OutputDirectory = value; Notify(nameof(OutputDirectory)); } }
    public string Message { get; private set; } = "Добавьте изображения для обработки.";
    public double Progress { get; private set; }
    public bool Busy => _cancellation is not null;
    public bool CanEdit => !Busy;
    public bool HasStatistics => Statistics is not null && CanEdit;
    public string BeforeTotal => SizeText(Statistics?.OriginalBytes ?? Files.Sum(file => file.InputBytes));
    public string AfterTotal => Statistics is { } stats ? SizeText(stats.OutputBytes) : "—";
    private static string SizeText(long bytes) => bytes >= 1_000_000 ? $"{bytes / 1_000_000.0:F2} МБ" : $"{bytes / 1000.0:F1} КБ";

    public MainWindow()
    {
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        InitializeComponent();
        Settings.OutputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Processed");
        TryAction(() => { if (File.Exists(SettingsPath)) Restore(SessionStore.Load(SettingsPath)); });
        DataContext = this;
        _processor.ProgressChanged += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            if (e.File is { } file && Files.FirstOrDefault(row => row.Path.Equals(file.Request.InputPath, StringComparison.OrdinalIgnoreCase)) is { } row)
                Files[Files.IndexOf(row)] = row with { Result = file };
            Progress = e.Percent;
            Notify(nameof(Progress));
            ShowMessage($"Обработано {e.CompletedFiles}/{e.TotalFiles} · ошибок {e.FailedFiles} · отменено {e.CancelledFiles}");
        });
        _processor.LogReceived += (_, text) => Dispatcher.BeginInvoke(() =>
        {
            Logs.Add($"{DateTime.Now:HH:mm:ss} {text}");
            if (Logs.Count > 500) Logs.RemoveAt(0);
            LogList.ScrollIntoView(Logs[^1]);
        });
    }

    private void ShowMessage(string message) { Message = message; Notify(nameof(Message)); }
    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception ex) { ShowMessage(ex.Message); }
    }

    private void Restore(BatchSession session)
    {
        session.DeflateLevel = Math.Clamp(session.DeflateLevel, 1, 9);
        session.JpegQuality = Math.Clamp(session.JpegQuality, 1, 100);
        Settings = session;
        Files.Clear();
        foreach (string path in session.Files.Distinct(StringComparer.OrdinalIgnoreCase)) Files.Add(FileRow.Read(path));
        ResetResults();
    }

    private void ResetResults()
    {
        Statistics = null;
        Progress = 0;
        Logs.Clear();
        for (int i = 0; i < Files.Count; i++) Files[i] = Files[i] with { Result = null };
        ShowMessage(Files.Count == 0 ? "Добавьте изображения для обработки." : "Готово к обработке.");
        Notify();
    }

    private void ChooseTiff(object sender, RoutedEventArgs e) => Format = "tiff";
    private void ResetSettings(object sender, RoutedEventArgs e) { Settings = new BatchSession { OutputDirectory = OutputDirectory }; Notify(); }
    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.webp" };
        if (dialog.ShowDialog(this) == true) AddPaths(dialog.FileNames);
    }
    private void AddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true)
            AddPaths([dialog.FolderName], MessageBox.Show(this, "Включить вложенные папки?", "Поиск файлов", MessageBoxButton.YesNo) == MessageBoxResult.Yes);
    }
    private void AddPaths(IEnumerable<string> paths, bool recursive = false) => TryAction(() =>
    {
        var existing = Files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in BatchFilePlanner.Discover(paths, recursive).Where(existing.Add).ToArray()) Files.Add(FileRow.Read(path));
        ResetResults();
    });
    private void SelectOutput(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true) OutputDirectory = dialog.FolderName;
    }
    private void RemoveFiles(object sender, RoutedEventArgs e)
    {
        foreach (var row in FilesGrid.SelectedItems.OfType<FileRow>().ToArray()) Files.Remove(row);
        ResetResults();
    }
    private void ClearFiles(object sender, RoutedEventArgs e) { Files.Clear(); ResetResults(); }
    private void DropFiles(object sender, DragEventArgs e)
    {
        if (CanEdit && e.Data.GetData(DataFormats.FileDrop) is string[] paths) AddPaths(paths);
    }

    private void WithFile(FileDialog dialog, Action<string> action, string message) => TryAction(() =>
    {
        if (dialog.ShowDialog(this) != true) return;
        action(dialog.FileName);
        ShowMessage(message);
    });
    private void LoadSession(object sender, RoutedEventArgs e) => WithFile(new OpenFileDialog { Filter = "Сеанс JSON|*.json" },
        path => Restore(SessionStore.Load(path)), "Сеанс загружен.");
    private void SaveSession(object sender, RoutedEventArgs e) => WithFile(new SaveFileDialog { Filter = "Сеанс JSON|*.json", FileName = "session.json" },
        path => SessionStore.Save(path, Capture()), "Сеанс сохранён.");
    private void ExportCsv(object sender, RoutedEventArgs e)
    {
        if (Statistics is { } statistics) WithFile(new SaveFileDialog { Filter = "CSV|*.csv", FileName = "report.csv" },
            path => StatisticsExporter.SaveCsv(path, statistics), "Отчёт сохранён.");
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        if (Busy) return;
        try
        {
            var session = Capture();
            ResetResults();
            _cancellation = new CancellationTokenSource();
            Notify();
            var statistics = await _processor.ProcessAsync(session, _cancellation.Token);
            // Сначала отображаем события, уже поставленные в очередь Dispatcher.
            await Dispatcher.InvokeAsync(() =>
            {
                Statistics = statistics;
                Progress = 100;
                ShowMessage($"Готово {statistics.SucceededFiles} · ошибок {statistics.FailedFiles} · отменено {statistics.CancelledFiles}");
                Notify();
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception ex) { ShowMessage(ex.Message); }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            Notify(nameof(Busy));
            Notify(nameof(CanEdit));
            Notify(nameof(HasStatistics));
        }
    }
    private void Cancel(object sender, RoutedEventArgs e) => _cancellation?.Cancel();

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1) { ShowHelp(sender, e); e.Handled = true; return; }
        if (e.Key == Key.Escape) { Cancel(sender, e); e.Handled = true; return; }
        if (!CanEdit) return;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.O: AddFiles(sender, e); break;
                case Key.D: AddFolder(sender, e); break;
                case Key.S: SaveSession(sender, e); break;
                case Key.L: LoadSession(sender, e); break;
                case Key.Enter: Start(sender, e); break;
                default: return;
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && FilesGrid.IsKeyboardFocusWithin) { RemoveFiles(sender, e); e.Handled = true; }
    }
    private void ShowHelp(object sender, RoutedEventArgs e) => MessageBox.Show(this,
        "Ctrl+O — файлы, Ctrl+D — папка, Ctrl+S/Ctrl+L — сохранить/открыть сеанс, Ctrl+Enter — начать, Esc — отменить, Delete — удалить из списка.\n\n" + HelpText.Cli, "Справка");
    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (Busy)
        {
            _cancellation?.Cancel();
            ShowMessage("Дождитесь окончания отмены и закройте окно.");
            e.Cancel = true;
            return;
        }
        try { SessionStore.Save(SettingsPath, Capture()); }
        catch (Exception ex) { MessageBox.Show(this, $"Не удалось сохранить настройки: {ex.Message}"); }
    }
    private BatchSession Capture()
    {
        if (HasInputErrors(this)) throw new ArgumentException("Проверьте выделенные числовые поля.");
        return Settings with { Files = Files.Select(file => file.Path).ToList() };
    }
    private static bool HasInputErrors(DependencyObject element) => Validation.GetHasError(element) ||
        LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>().Any(HasInputErrors);
}

public sealed record FileRow(string Path, long InputBytes, FileResult? Result = null)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Status => Result?.Status switch
    {
        FileStatus.Succeeded => "Готово",
        FileStatus.Failed => "Ошибка",
        FileStatus.Cancelled => "Отменён",
        _ => "Ожидает"
    };
    public string Before => $"{(Result?.Status == FileStatus.Succeeded ? Result.OriginalBytes : InputBytes):N0}";
    public string After => Result?.Status == FileStatus.Succeeded ? $"{Result.OutputBytes:N0}" : "—";
    public string Ratio => Result?.Status == FileStatus.Succeeded ? $"{Result.CompressionRatio:F2}" : "—";
    public string Savings => Result?.Status == FileStatus.Succeeded ? $"{Result.SavingsPercent:F1}%" : "—";
    public string Time => Result is { } result ? $"{result.Elapsed.TotalSeconds:F2} с" : "—";
    public string Detail => Result?.Error ?? Result?.Request.OutputPath ?? "";
    public static FileRow Read(string path)
    {
        try { return new FileRow(path, new FileInfo(path).Length); }
        catch (IOException) { return new FileRow(path, 0); }
        catch (UnauthorizedAccessException) { return new FileRow(path, 0); }
    }
}
