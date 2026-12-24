using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using BatchImageProcessor.Core.Models;
using BatchImageProcessor.Core.Services;
using BatchImageProcessor.Gui.ViewModels;
using Microsoft.Win32;

namespace BatchImageProcessor.Gui;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly BatchProcessor _processor = new();
    private CancellationTokenSource? _cancellation;
    private static string SettingsPath => Environment.GetEnvironmentVariable("BATCHIMAGE_SETTINGS") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BatchImageProcessor", "settings.json");

    public MainWindow()
    {
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        InitializeComponent();
        DataContext = _vm;
        _vm.OutputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Processed");
        try
        {
            if (File.Exists(SettingsPath))
                _vm.Restore(SessionStore.Load(SettingsPath));
        }
        catch (Exception ex) { _vm.Message = $"Настройки: {ex.Message}"; }

        _processor.ProgressChanged += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            _vm.Progress = e.Percent;
            _vm.Message = $"Обработано {e.CompletedFiles}/{e.TotalFiles} · ошибок {e.FailedFiles} · отменено {e.CancelledFiles}";
        });
        _processor.FileProcessed += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            _vm.Files.FirstOrDefault(row => string.Equals(row.Path, e.File.Request.InputPath, StringComparison.OrdinalIgnoreCase))?.Apply(e.File);
        });
        _processor.LogReceived += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            _vm.Logs.Add($"{e.Timestamp.ToLocalTime():HH:mm:ss} [{e.Level}] {Path.GetFileName(e.InputPath)} {e.Message}");
            if (_vm.Logs.Count > 500)
                _vm.Logs.RemoveAt(0);
            LogList.ScrollIntoView(_vm.Logs[^1]);
        });
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        int dark = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private void ChooseTiff(object sender, RoutedEventArgs e) => _vm.Format = "tiff";
    private void ResetSettings(object sender, RoutedEventArgs e) => _vm.ResetSettings();

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.webp" };
        if (dialog.ShowDialog() == true)
            AddPaths(dialog.FileNames);
    }

    private void AddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() == true)
        {
            bool recursive = MessageBox.Show(this, "Включить вложенные папки?", "Поиск файлов", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
            AddPaths([dialog.FolderName], recursive);
        }
    }

    private void AddPaths(IEnumerable<string> paths, bool recursive = false)
    {
        try
        {
            _vm.AddFiles(BatchFilePlanner.Discover(paths, recursive));
            _vm.Message = _vm.Files.Count == 0 ? "Добавьте изображения для обработки." : "Готово к обработке.";
        }
        catch (Exception ex) { _vm.Message = ex.Message; }
    }

    private void SelectOutput(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() == true)
            _vm.OutputDirectory = dialog.FolderName;
    }

    private void RemoveFiles(object sender, RoutedEventArgs e)
    {
        foreach (var row in FilesGrid.SelectedItems.OfType<FileRow>().ToArray())
            _vm.Files.Remove(row);
    }

    private void ClearFiles(object sender, RoutedEventArgs e)
    {
        _vm.Files.Clear();
        _vm.Logs.Clear();
        _vm.Progress = 0;
        _vm.Statistics = null;
        _vm.Message = "Добавьте изображения для обработки.";
    }

    private void LoadSession(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Сеанс JSON|*.json" };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                _vm.Restore(SessionStore.Load(dialog.FileName));
                _vm.Statistics = null;
                _vm.Logs.Clear();
                _vm.Progress = 0;
                _vm.Message = "Сеанс загружен.";
            }
            catch (Exception ex) { _vm.Message = ex.Message; }
        }
    }

    private void SaveSession(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Сеанс JSON|*.json", FileName = "session.json" };
        if (dialog.ShowDialog() == true)
        {
            try { SessionStore.Save(dialog.FileName, CaptureSession()); _vm.Message = "Сеанс сохранён."; }
            catch (Exception ex) { _vm.Message = ex.Message; }
        }
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        if (_vm.Busy)
            return;
        try
        {
            var session = CaptureSession();
            var options = session.ToProcessingOptions();
            var request = BatchFilePlanner.Plan(session);
            _vm.Statistics = null;
            foreach (var row in _vm.Files)
                row.Reset();
            _vm.Logs.Clear();
            _vm.Progress = 0;
            _vm.Busy = true;
            _cancellation = new CancellationTokenSource();
            var s = await _processor.ProcessAsync(request, options, session.Threads, _cancellation.Token);
            // Сначала отображаем все поставленные в очередь события прогресса и результатов.
            await Dispatcher.InvokeAsync(() =>
            {
                _vm.Statistics = s;
                _vm.Progress = 100;
                _vm.Message = $"Готово {s.SucceededFiles} · ошибок {s.FailedFiles} · отменено {s.CancelledFiles} · {s.OriginalBytes:N0} → {s.OutputBytes:N0} байт · {s.SavingsPercent:F1}% · {s.Elapsed.TotalSeconds:F2} с";
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception ex) { _vm.Message = ex.Message; }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            _vm.Busy = false;
        }
    }

    private void Cancel(object sender, RoutedEventArgs e) => _cancellation?.Cancel();

    private void ExportCsv(object sender, RoutedEventArgs e)
    {
        if (_vm.Statistics is not { } statistics) { _vm.Message = "Сначала выполните обработку."; return; }
        var dialog = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "report.csv" };
        if (dialog.ShowDialog() == true)
        {
            try { StatisticsExporter.SaveCsv(dialog.FileName, statistics); _vm.Message = "Отчёт сохранён."; }
            catch (Exception ex) { _vm.Message = ex.Message; }
        }
    }

    private void DropFiles(object sender, DragEventArgs e)
    {
        if (_vm.CanEdit && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            AddPaths(paths);
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1) { ShowHelp(sender, e); e.Handled = true; return; }
        if (e.Key == Key.Escape) { Cancel(sender, e); e.Handled = true; return; }
        if (!_vm.CanEdit) return;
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
        else if (e.Key == Key.Delete && FilesGrid.IsKeyboardFocusWithin)
        { RemoveFiles(sender, e); e.Handled = true; }
    }

    private void ShowHelp(object sender, RoutedEventArgs e) => MessageBox.Show(this,
        "Ctrl+O — файлы, Ctrl+D — папка, Ctrl+S/Ctrl+L — сохранить/открыть сеанс, Ctrl+Enter — начать, Esc — отменить, Delete — удалить из списка.\n\n" + HelpText.Cli,
        "Справка");

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_vm.Busy)
        {
            _cancellation?.Cancel();
            _vm.Message = "Дождитесь окончания отмены и закройте окно.";
            e.Cancel = true;
            return;
        }
        try { SessionStore.Save(SettingsPath, CaptureSession()); }
        catch (Exception ex) { MessageBox.Show(this, $"Не удалось сохранить настройки: {ex.Message}"); }
    }

    private BatchSession CaptureSession()
    {
        if (HasInputErrors(this))
            throw new ArgumentException("Проверьте выделенные числовые поля.");
        return _vm.Capture();
    }

    private static bool HasInputErrors(DependencyObject element) =>
        Validation.GetHasError(element) || LogicalTreeHelper.GetChildren(element)
            .OfType<DependencyObject>().Any(HasInputErrors);
}
