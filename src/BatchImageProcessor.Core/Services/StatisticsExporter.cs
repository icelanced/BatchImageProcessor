using System.Globalization;
using System.Text;
using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Services;

public static class StatisticsExporter
{
    public static void SaveCsv(string path, BatchStatistics statistics)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine("Входной файл;Выходной файл;Статус;Байт до;Байт после;Экономия %;Коэффициент;Страниц;Миллисекунды;Ошибка");
        foreach (var file in statistics.Results)
        {
            var result = file.Status == FileStatus.Succeeded ? file : null;
            writer.WriteLine(string.Join(';', Escape(file.Request.InputPath), Escape(file.Request.OutputPath),
                file.Status.ToString(), Number(result?.OriginalBytes), Number(result?.OutputBytes),
                Number(result?.SavingsPercent), Number(result?.CompressionRatio), Number(result?.PageCount),
                Number(file.Elapsed.TotalMilliseconds), Escape(file.Error ?? "")));
        }
        writer.WriteLine(string.Join(';', "ИТОГО", "", "",
            Number(statistics.OriginalBytes), Number(statistics.OutputBytes), Number(statistics.SavingsPercent),
            Number(statistics.CompressionRatio), Number(statistics.PageCount), Number(statistics.Elapsed.TotalMilliseconds),
            Escape($"Успешно: {statistics.SucceededFiles}, ошибок: {statistics.FailedFiles}, отменено: {statistics.CancelledFiles}")));
    }

    private static string Number(IFormattable? value) => value?.ToString("G", CultureInfo.InvariantCulture) ?? "";
    private static string Escape(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
