using System.Globalization;
using System.Text.RegularExpressions;

namespace Kesila.Monitor;

internal sealed record StorageSummary(long HistoryBytes, int Backups, long BackupBytes, int Updates, long UpdateBytes,
    long LogBytes, int InstalledPayloads);

internal static partial class LocalStorage
{
    private static readonly string[] HistoryFiles =
        ["quota-history.sqlite3", "quota-history.sqlite3-wal", "quota-history.sqlite3-shm", "quota-history.sqlite3-journal"];
    private static readonly string[] BackupFiles = [.. HistoryFiles, "preferences.reg"];
    private static readonly string[] LogFiles = ["monitor.jsonl", "monitor.previous.jsonl"];
    private static readonly TimeSpan UpdateAge = TimeSpan.FromDays(30);
    private static string Data => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kesila", "CodexMonitor");

    public static StorageSummary Inspect(string? dataRoot = null, string? payloadRoot = null)
    {
        var data = dataRoot ?? Data;
        var backups = Backups(data).ToArray();
        var updates = Stages(data).ToArray();
        var installed = payloadRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Kesila Codex Monitor", "Versions");
        return new(Bytes(data, HistoryFiles), backups.Length, backups.Sum(folder => Bytes(folder.FullName, BackupFiles)),
            updates.Length, updates.Sum(folder => Files(folder).Where(IsStageFile).Sum(file => file.Length)),
            Bytes(data, LogFiles), Directories(installed).Count(folder => SlotPattern().IsMatch(folder.Name)));
    }

    public static int CleanBackups(string? dataRoot = null) => Remove(
        Backups(dataRoot ?? Data).OrderByDescending(folder => SlotPattern().Match(folder.Name[8..]).Groups["stamp"].Value, StringComparer.Ordinal)
            .Skip(2).Where(folder => folder.LastWriteTimeUtc < DateTime.UtcNow - UpdateAge),
        file => BackupFiles.Contains(file.Name, StringComparer.OrdinalIgnoreCase));

    public static int CleanOldUpdates(string? protectedFile = null, string? dataRoot = null)
    {
        var cutoff = DateTime.UtcNow - UpdateAge;
        return Remove(Stages(dataRoot ?? Data).Where(folder => folder.LastWriteTimeUtc < cutoff &&
            !string.Equals(folder.FullName, Path.GetDirectoryName(protectedFile), StringComparison.OrdinalIgnoreCase) &&
            Files(folder).All(file => file.LastWriteTimeUtc < cutoff)), IsStageFile);
    }

    private static int Remove(IEnumerable<DirectoryInfo> folders, Func<FileInfo, bool> allowed)
    {
        var removed = 0;
        foreach (var folder in folders.ToArray())
        {
            try
            {
                if (!SafeDirectory(folder.FullName)) continue;
                var entries = folder.EnumerateFileSystemInfos().ToArray();
                if (entries.Any(entry => entry is not FileInfo file || (file.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    !allowed(file))) continue;
                foreach (var entry in entries) entry.Delete();
                folder.Delete();
                removed++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Diagnostics.Write("storage_cleanup_skipped", error.HResult); }
        }
        return removed;
    }

    private static IEnumerable<DirectoryInfo> Backups(string data) => Directories(Path.Combine(data, "Upgrade backups"))
        .Where(folder => folder.Name.StartsWith("upgrade-", StringComparison.Ordinal) &&
            DateTime.TryParseExact(SlotPattern().Match(folder.Name[8..]).Groups["stamp"].Value,
                "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));

    private static IEnumerable<DirectoryInfo> Stages(string data) => Directories(Path.Combine(data, "Updates"))
        .Where(folder => Guid.TryParseExact(folder.Name, "N", out _));

    private static bool IsStageFile(FileInfo file) => StagePattern().IsMatch(file.Name);

    private static IEnumerable<DirectoryInfo> Directories(string folder) => SafeDirectory(folder)
        ? new DirectoryInfo(folder).EnumerateDirectories().Where(entry => (entry.Attributes & FileAttributes.ReparsePoint) == 0)
        : [];

    private static IEnumerable<FileInfo> Files(DirectoryInfo folder) => SafeDirectory(folder.FullName)
        ? folder.EnumerateFiles().Where(entry => (entry.Attributes & FileAttributes.ReparsePoint) == 0) : [];

    private static long Bytes(string folder, string[] names) => Files(new DirectoryInfo(folder))
        .Where(file => names.Contains(file.Name, StringComparer.OrdinalIgnoreCase)).Sum(file => file.Length);

    private static bool SafeDirectory(string path)
    {
        for (DirectoryInfo? current = new(path); current is not null; current = current.Parent)
            if (!current.Exists || (current.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    [GeneratedRegex(@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?-(?<stamp>[0-9]{8}-[0-9]{6}-[0-9]{3})-[0-9]+\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SlotPattern();

    [GeneratedRegex(@"\A(?:Kesila-Codex-Monitor-v[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?-win-x64-Setup\.exe|\.kesila-update-[0-9a-f]{32}\.partial)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex StagePattern();
}
