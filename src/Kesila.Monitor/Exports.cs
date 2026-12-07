using System.Text;
using System.Text.Json;
using Kesila.Codex;

namespace Kesila.Monitor;

internal sealed record DiagnosticTaskbars(int Available, int Hosted, bool TrayRegistered, bool TrayOnly);

internal static class Exports
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static readonly HashSet<string> AllowedEvents = new(StringComparer.Ordinal)
    {
        "application_started", "application_exited", "application_start_failed", "explorer_taskbar_created",
        "widget_attached", "widget_unavailable", "widget_recreation_requested", "history_unavailable", "provider_failed",
        "tray_version_unavailable", "quota_notification_dispatched", "preferences_read_failed",
        "preferences_write_failed", "preferences_migration_failed", "acrylic_active", "acrylic_fallback",
        "acrylic_highcontrast", "acrylic_unsupported", "acrylic_target_unavailable", "acrylic_unavailable",
        "codex_cli_missing", "codex_candidate_start_failed", "codex_start_failed", "codex_connected",
        "codex_disconnected", "codex_timeout", "codex_request_rejected", "codex_windows_unavailable",
        "codex_notification_changed", "codex_reconciliation_changed", "codex_reconciliation_completed",
        "codex_source_selected", "codex_source_environment", "codex_source_desktop_package",
        "codex_source_desktop_install", "codex_source_app_paths", "codex_source_running_desktop",
        "codex_source_path", "codex_source_npm"
    };

    public static string History(IReadOnlyList<HistoryExportRow> rows, bool csv)
    {
        var data = rows.Select(row => new
        {
            provider = row.ProviderKey,
            window = row.WindowKey,
            observedAtUtc = row.At.ToUniversalTime(),
            remainingPercent = row.Remaining,
            resetAtUtc = row.ResetAt?.ToUniversalTime(),
            observedReset = row.IsReset,
            gap = row.IsGap
        });
        if (!csv) return JsonSerializer.Serialize(data, JsonOptions);

        var output = new StringBuilder("provider,window,observed_at_utc,remaining_percent,reset_at_utc,observed_reset,gap\r\n");
        foreach (var row in data)
        {
            output.Append(FormattableString.Invariant(
                $"{row.provider},{row.window},{row.observedAtUtc:O},{row.remainingPercent},{row.resetAtUtc:O},{(row.observedReset ? "true" : "false")},{(row.gap ? "true" : "false")}\r\n"));
        }
        return output.ToString();
    }

    public static string DiagnosticsReport(IReadOnlyList<ProviderDisplay> providers, Func<ProviderDisplay, string> connectionSource,
        int reconcileSeconds, DiagnosticTaskbars taskbars)
    {
        var events = new List<object>();
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kesila", "CodexMonitor");
        foreach (var name in new[] { "monitor.previous.jsonl", "monitor.jsonl" })
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path)) continue;
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 1024 * 1024) continue;
            using var reader = new StreamReader(file);
            while (reader.ReadLine() is { } line)
            {
                try
                {
                    using var parsed = JsonDocument.Parse(line);
                    var item = parsed.RootElement;
                    if (item.ValueKind != JsonValueKind.Object ||
                        !item.TryGetProperty("event", out var code) || code.ValueKind != JsonValueKind.String ||
                        code.GetString() is not { } key || !AllowedEvents.Contains(key) ||
                        !item.TryGetProperty("at", out var time) || time.ValueKind != JsonValueKind.String ||
                        !time.TryGetDateTimeOffset(out var at)) continue;
                    int? error = item.TryGetProperty("error", out var number) && number.ValueKind == JsonValueKind.Number &&
                        number.TryGetInt32(out var value) ? value : null;
                    events.Add(new { at = at.ToUniversalTime(), @event = key, error });
                }
                catch (JsonException) { }
            }
        }
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 3, version = UpdateSession.CurrentVersion, osBuild = Environment.OSVersion.Version.ToString(),
            providers = providers.Select(state => new { id = state.Provider.Id, status = state.Status.ToString(),
                source = connectionSource(state), issue = state.Snapshot.Issue.ToString(), lastUpdateUtc = state.Updated?.ToUniversalTime() }),
            reconcileSeconds, taskbars, events = events.TakeLast(150)
        }, JsonOptions);
    }

    public static async Task WriteAsync(string path, string content)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".kesila-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporary, content).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
