using System.Text.Json;
using System.Text.Json.Serialization;
using BatchImageProcessor.Core.Models;

namespace BatchImageProcessor.Core.Services;

public static class SessionStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static BatchSession Load(string path)
    {
        var session = JsonSerializer.Deserialize<BatchSession>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("Пустой файл сеанса.");
        return Normalize(session, Path.GetDirectoryName(Path.GetFullPath(path))!);
    }

    public static void Save(string path, BatchSession session)
    {
        string fullPath = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(Normalize(session, Environment.CurrentDirectory), Options));
            File.Move(temporary, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static BatchSession Normalize(BatchSession session, string folder)
    {
        if (session.Files is null || session.OutputDirectory is null || session.Format is null)
            throw new InvalidDataException("Повреждённые параметры сеанса.");
        return session with
        {
            Files = session.Files.Select(file => Path.GetFullPath(file, folder)).ToList(),
            OutputDirectory = string.IsNullOrWhiteSpace(session.OutputDirectory) ? "" : Path.GetFullPath(session.OutputDirectory, folder)
        };
    }
}
