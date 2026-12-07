using System.Diagnostics;
using System.Text.Json;

namespace Kesila.Monitor;

internal static class Diagnostics
{
    private static readonly object Gate = new();
    public static void Write(string code, int? error = null)
    {
        var line = JsonSerializer.Serialize(new { at = DateTimeOffset.UtcNow, @event = code, error });
        Debug.WriteLine(line);
        lock (Gate)
        {
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kesila", "CodexMonitor");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, "monitor.jsonl");
                if (new FileInfo(path) is { Exists: true, Length: > 524288 })
                    File.Move(path, Path.Combine(folder, "monitor.previous.jsonl"), overwrite: true);
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
