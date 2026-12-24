using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Services;

public static class BatchFilePlanner
{
    public static readonly IReadOnlyList<string> Formats = Array.AsReadOnly(
        new[] { "original", "tiff", "jpg", "png", "bmp", "webp" });

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static bool IsSupported(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff" or ".webp";

    public static IEnumerable<string> Discover(IEnumerable<string> inputs, bool recursive = false)
    {
        var unique = new HashSet<string>(PathComparer);
        foreach (var input in inputs)
        {
            string path = Path.GetFullPath(input);
            if (Directory.Exists(path))
            {
                foreach (string file in Directory.EnumerateFiles(path, "*",
                    recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Where(IsSupported))
                    if (unique.Add(file))
                        yield return file;
            }
            else if (IsSupported(path))
            {
                if (unique.Add(path))
                    yield return path;
            }
            else
                throw new ArgumentException($"Неподдерживаемый путь: {path}");
        }
    }

    public static IReadOnlyList<BatchFileRequest> Plan(BatchSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Files is null || session.Files.Count == 0)
            throw new ArgumentException("Добавьте хотя бы один файл.");
        if (string.IsNullOrWhiteSpace(session.OutputDirectory))
            throw new ArgumentException("Выберите папку результатов.");
        string format = session.Format.ToLowerInvariant();
        if (!Formats.Contains(format))
            throw new ArgumentException("Неподдерживаемый выходной формат.");
        var inputs = session.Files.Select(Path.GetFullPath).Distinct(PathComparer).ToArray();
        string output = Path.GetFullPath(session.OutputDirectory);
        var reserved = inputs.ToHashSet(PathComparer);
        var requests = new List<BatchFileRequest>();

        foreach (string file in inputs)
        {
            string extension = format == "original" ? Path.GetExtension(file) : "." + format;
            string name = Path.GetFileNameWithoutExtension(file);
            string target = Path.Combine(output, name + extension);
            int suffix = 2;
            while (reserved.Contains(target) || File.Exists(target) || Directory.Exists(target))
                target = Path.Combine(output, $"{name}_{suffix++}{extension}");
            reserved.Add(target);
            requests.Add(new BatchFileRequest(file, target));
        }
        return requests.AsReadOnly();
    }
}
