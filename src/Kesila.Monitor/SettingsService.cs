using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kesila.Codex;
using Microsoft.Win32;

namespace Kesila.Monitor;

internal enum AppTheme { System, Light, Dark }
internal enum WidgetSize { Compact, Standard, Expanded }
internal enum WidgetMode { Combined, Bars, Percentages }
internal enum WidgetPlacement { NotificationArea, Automatic, LeftEdge, BeforeStart }
internal enum UpdateReleaseChannel { Stable, Beta }

internal sealed record MonitorSettings
{
    public const string DefaultProviderId = "codex";
    private static readonly string[] DefaultEnabledProviderIds = [DefaultProviderId];

    private int[] _thresholds = [];
    private string[] _enabledProviderIds = DefaultEnabledProviderIds;
    private string _taskbarProviderId = DefaultProviderId;

    public AppTheme Theme { get; init; } = AppTheme.System;
    public bool UseWindowsAccent { get; init; }
    public uint AccentArgb { get; init; } = 0xff86c0ff;
    public uint AcrylicTintArgb { get; init; } = 0xff202836;
    public double AcrylicOpacity { get; init; } = .30;
    public bool CustomizeAcrylic { get; init; }
    public bool Animations { get; init; } = true;
    public WidgetSize Size { get; init; } = WidgetSize.Standard;
    public WidgetMode Mode { get; init; } = WidgetMode.Combined;
    public bool ShowIcon { get; init; } = true;
    public WidgetPlacement Placement { get; init; } = WidgetPlacement.NotificationArea;
    public string? Monitor { get; init; }
    public bool AllMonitors { get; init; }
    public bool StartWithWindows { get; init; }
    public string? Executable { get; init; }
    public int RetentionDays { get; init; } = HistoryOptions.DefaultRetentionDays;
    public int[] Thresholds
    {
        get => (int[])_thresholds.Clone();
        init => _thresholds = value?.Where(percent => percent is > 0 and < 100)
            .Distinct().OrderDescending().ToArray() ?? [];
    }
    public bool ExhaustedAlert { get; init; }
    public bool ResetAlert { get; init; }
    public int ReconcileSeconds { get; init; } = 120;
    public string Language { get; init; } = "system";
    public bool OnboardingPending { get; init; }
    public UpdateReleaseChannel UpdateChannel { get; init; } = UpdateReleaseChannel.Stable;
    public bool CheckForUpdatesAutomatically { get; init; }
    public DateTimeOffset? LastUpdateCheckUtc { get; init; }
    public DateTimeOffset? PostponeUpdatesUntilUtc { get; init; }
    public string? SkippedStableRelease { get; init; }
    public string? SkippedBetaRelease { get; init; }
    public string[] EnabledProviderIds
    {
        get => (string[])_enabledProviderIds.Clone();
        init => _enabledProviderIds = value is null ? DefaultEnabledProviderIds
            : value.Select(NormalizeProviderId).OfType<string>()
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
    public string TaskbarProviderId
    {
        get => _taskbarProviderId;
        init => _taskbarProviderId = NormalizeProviderId(value) ?? DefaultProviderId;
    }

    private static string? NormalizeProviderId(string? value)
    {
        var id = value?.Trim().ToLowerInvariant();
        return id is { Length: > 0 and <= 64 }
            && char.IsAsciiLetterOrDigit(id[0])
            && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            ? id : null;
    }

    public bool Equals(MonitorSettings? other) => other is not null
        && Theme == other.Theme
        && UseWindowsAccent == other.UseWindowsAccent
        && AccentArgb == other.AccentArgb
        && AcrylicTintArgb == other.AcrylicTintArgb
        && AcrylicOpacity.Equals(other.AcrylicOpacity)
        && CustomizeAcrylic == other.CustomizeAcrylic
        && Animations == other.Animations
        && Size == other.Size
        && Mode == other.Mode
        && ShowIcon == other.ShowIcon
        && Placement == other.Placement
        && Monitor == other.Monitor
        && AllMonitors == other.AllMonitors
        && StartWithWindows == other.StartWithWindows
        && Executable == other.Executable
        && RetentionDays == other.RetentionDays
        && _thresholds.AsSpan().SequenceEqual(other._thresholds)
        && ExhaustedAlert == other.ExhaustedAlert
        && ResetAlert == other.ResetAlert
        && ReconcileSeconds == other.ReconcileSeconds
        && Language == other.Language
        && OnboardingPending == other.OnboardingPending
        && UpdateChannel == other.UpdateChannel
        && CheckForUpdatesAutomatically == other.CheckForUpdatesAutomatically
        && LastUpdateCheckUtc == other.LastUpdateCheckUtc
        && PostponeUpdatesUntilUtc == other.PostponeUpdatesUntilUtc
        && SkippedStableRelease == other.SkippedStableRelease
        && SkippedBetaRelease == other.SkippedBetaRelease
        && _enabledProviderIds.AsSpan().SequenceEqual(other._enabledProviderIds)
        && TaskbarProviderId == other.TaskbarProviderId;

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Theme);
        hash.Add(UseWindowsAccent);
        hash.Add(AccentArgb);
        hash.Add(AcrylicTintArgb);
        hash.Add(AcrylicOpacity);
        hash.Add(CustomizeAcrylic);
        hash.Add(Animations);
        hash.Add(Size);
        hash.Add(Mode);
        hash.Add(ShowIcon);
        hash.Add(Placement);
        hash.Add(Monitor);
        hash.Add(AllMonitors);
        hash.Add(StartWithWindows);
        hash.Add(Executable);
        hash.Add(RetentionDays);
        foreach (var threshold in _thresholds) hash.Add(threshold);
        hash.Add(ExhaustedAlert);
        hash.Add(ResetAlert);
        hash.Add(ReconcileSeconds);
        hash.Add(Language);
        hash.Add(OnboardingPending);
        hash.Add(UpdateChannel);
        hash.Add(CheckForUpdatesAutomatically);
        hash.Add(LastUpdateCheckUtc);
        hash.Add(PostponeUpdatesUntilUtc);
        hash.Add(SkippedStableRelease);
        hash.Add(SkippedBetaRelease);
        foreach (var providerId in _enabledProviderIds) hash.Add(providerId);
        hash.Add(TaskbarProviderId);
        return hash.ToHashCode();
    }
}

internal sealed class SettingsService
{
    private const int SchemaVersion = 2;
    private const string StartupArgument = "--startup";
    private static readonly MonitorSettings Defaults = new();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: JsonNamingPolicy.CamelCase) }
    };

    private readonly object _gate = new();
    private readonly ISettingsStorage _storage;
    private readonly string? _executablePath;
    private MonitorSettings _current = Defaults;
    private bool _futureSchema;
    private bool _repairRequired;

    public SettingsService() : this(new RegistrySettingsStorage(), Environment.ProcessPath) { }

    internal SettingsService(ISettingsStorage storage, string? executablePath)
    {
        _storage = storage;
        _executablePath = executablePath;
        Load();
    }

    public MonitorSettings Current => Volatile.Read(ref _current);
    public event Action<MonitorSettings, MonitorSettings>? Changed;

    public void Update(Func<MonitorSettings, MonitorSettings> edit) => Update(edit, reset: false);

    public void Reset() => Update(_ => Defaults, reset: true);

    public void ConfigureStartup(bool enabled) => Update(settings => settings with { StartWithWindows = enabled },
        reset: false, reconcileStartup: true);

    private void Update(Func<MonitorSettings, MonitorSettings> edit, bool reset, bool reconcileStartup = false)
    {
        MonitorSettings before;
        MonitorSettings after;
        lock (_gate)
        {
            if (_futureSchema)
                throw new InvalidOperationException("Preferences were saved by a newer version of Kesila Codex Monitor.");

            before = _current;
            after = Normalize(edit(before));
            var changed = before != after;
            if (!changed && !reconcileStartup && (!reset || !_repairRequired)) return;

            var startupChanged = reconcileStartup || before.StartWithWindows != after.StartWithWindows;
            var previousCommand = startupChanged ? _storage.StartupCommand : null;
            var changedCommand = startupChanged && ApplyStartup(after.StartWithWindows, previousCommand);
            try
            {
                Save(after);
            }
            catch (Exception error) when (changedCommand && IsStorageFailure(error))
            {
                try { _storage.StartupCommand = previousCommand; }
                catch (Exception rollbackError) when (IsStorageFailure(rollbackError))
                {
                    throw new IOException("Saving preferences failed and Windows startup could not be restored.",
                        new AggregateException(error, rollbackError));
                }
                throw;
            }

            _repairRequired = false;
            if (!changed) return;
            Volatile.Write(ref _current, after);
        }
        Changed?.Invoke(before, after);
    }

    private void Load()
    {
        string? raw;
        try { raw = _storage.Preferences; }
        catch (Exception error) when (IsStorageFailure(error))
        {
            Report("preferences_read_failed", error);
            return;
        }

        if (raw is not null)
        {
            try
            {
                using var json = JsonDocument.Parse(raw);
                if (HasFutureVersion(json.RootElement))
                {
                    _futureSchema = true;
                    return;
                }

                if (json.RootElement.Deserialize<PreferencesDocument>(JsonOptions)
                    is { Version: 1 or SchemaVersion, Settings: { } settings } document)
                {
                    _current = Normalize(settings);
                    if (document.Version == 1) TrySaveMigration();
                    RestoreStartup();
                    return;
                }

                throw new JsonException("Unrecognized preferences schema.");
            }
            catch (JsonException error)
            {
                _repairRequired = true;
                Report("preferences_invalid", error);
            }
        }

        try
        {
            var executable = _storage.LegacyExecutable;
            var history = _storage.LegacyHistory;
            var startup = IsOwnedStartupCommand(_storage.StartupCommand);
            _current = ReadLegacySettings(executable, history, startup) with
            {
                OnboardingPending = raw is null && executable is null && history is null && !startup &&
                    !_storage.HasLocalHistory
            };

            // Retain an invalid document until the user explicitly changes a preference.
            if (raw is null && (executable is not null || history is not null || startup))
                TrySaveMigration();
        }
        catch (Exception error) when (IsStorageFailure(error))
        {
            Report("preferences_migration_failed", error);
        }
        RestoreStartup();
    }

    private void TrySaveMigration()
    {
        try { Save(_current); }
        catch (Exception error) when (IsStorageFailure(error))
        {
            Report("preferences_migration_failed", error);
        }
    }

    private static bool HasFutureVersion(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.EnumerateObject().Any(property =>
            property.Name.Equals("version", StringComparison.OrdinalIgnoreCase)
            && property.Value.ValueKind is JsonValueKind.Number or JsonValueKind.String
            && double.TryParse(property.Value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var version)
            && version > SchemaVersion);

    private void RestoreStartup()
    {
        if (!_current.StartWithWindows) return;
        try { ApplyStartup(true, _storage.StartupCommand); }
        catch (Exception error) when (IsStorageFailure(error) || error is InvalidOperationException)
        {
            Report("startup_restore_failed", error);
        }
    }

    private bool ApplyStartup(bool enabled, string? previous)
    {
        if (!enabled)
        {
            if (!IsOwnedStartupCommand(previous)) return false;
            _storage.StartupCommand = null;
            return true;
        }

        if (previous is not null && !IsOwnedStartupCommand(previous))
            throw new InvalidOperationException("The Windows startup entry is in use by another application.");
        if (string.IsNullOrEmpty(_executablePath) || _executablePath.Contains('"'))
            throw new InvalidOperationException("Kesila Codex Monitor could not determine its executable path.");

        var command = $"\"{_executablePath}\" {StartupArgument}";
        if (string.Equals(previous, command, StringComparison.OrdinalIgnoreCase)) return false;
        _storage.StartupCommand = command;
        return true;
    }

    private bool IsOwnedStartupCommand(string? command)
    {
        if (command is null) return false;
        var text = command.Trim();
        var quoted = text.StartsWith('"');
        var split = quoted ? text.IndexOf('"', 1) : text.IndexOfAny([' ', '\t']);
        if (split < 1 || split == text.Length - 1 || (quoted && !char.IsWhiteSpace(text[split + 1]))
            || !text[(split + 1)..].Trim().Equals(StartupArgument, StringComparison.OrdinalIgnoreCase))
            return false;
        var path = quoted ? text[1..split] : text[..split];
        return Path.IsPathFullyQualified(path)
            && (path.Equals(_executablePath, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(path).Equals("KesilaCodexMonitor.exe", StringComparison.OrdinalIgnoreCase));
    }

    private void Save(MonitorSettings settings) =>
        _storage.SavePreferences(JsonSerializer.Serialize(new PreferencesDocument(SchemaVersion, settings), JsonOptions));

    private static MonitorSettings ReadLegacySettings(string? executable, string? history, bool startup)
    {
        var options = Defaults with { Executable = executable, StartWithWindows = startup };
        if (history?.Split(':') is not [var daysText, var alertsText]
            || !int.TryParse(daysText, NumberStyles.None, CultureInfo.InvariantCulture, out var days)
            || !int.TryParse(alertsText, NumberStyles.None, CultureInfo.InvariantCulture, out var mask))
            return Normalize(options);

        var alerts = (AlertOptions)mask;
        var thresholds = new List<int>();
        if (alerts.HasFlag(AlertOptions.At25)) thresholds.Add(25);
        if (alerts.HasFlag(AlertOptions.At10)) thresholds.Add(10);
        if (alerts.HasFlag(AlertOptions.At5)) thresholds.Add(5);
        return Normalize(options with
        {
            RetentionDays = days,
            Thresholds = thresholds.ToArray(),
            ExhaustedAlert = alerts.HasFlag(AlertOptions.Exhausted),
            ResetAlert = alerts.HasFlag(AlertOptions.Reset)
        });
    }

    private static MonitorSettings Normalize(MonitorSettings settings) => settings with
    {
        Theme = Enum.IsDefined(settings.Theme) ? settings.Theme : Defaults.Theme,
        AcrylicOpacity = double.IsFinite(settings.AcrylicOpacity) ? Math.Clamp(settings.AcrylicOpacity, 0, 1) : Defaults.AcrylicOpacity,
        Size = Enum.IsDefined(settings.Size) ? settings.Size : Defaults.Size,
        Mode = Enum.IsDefined(settings.Mode) ? settings.Mode : Defaults.Mode,
        Placement = Enum.IsDefined(settings.Placement) ? settings.Placement : Defaults.Placement,
        Monitor = string.IsNullOrWhiteSpace(settings.Monitor) ? null : settings.Monitor.Trim(),
        Executable = string.IsNullOrWhiteSpace(settings.Executable) ? null : settings.Executable.Trim(),
        RetentionDays = Math.Clamp(settings.RetentionDays, HistoryOptions.MinRetentionDays, HistoryOptions.MaxRetentionDays),
        ReconcileSeconds = Math.Clamp(settings.ReconcileSeconds, 60, 180),
        UpdateChannel = Enum.IsDefined(settings.UpdateChannel) ? settings.UpdateChannel : UpdateReleaseChannel.Stable,
        Language = settings.Language is "en" or "tr" ? settings.Language : "system",
        SkippedStableRelease = settings.SkippedStableRelease is { Length: > 0 and <= 128 } stable ? stable : null,
        SkippedBetaRelease = settings.SkippedBetaRelease is { Length: > 0 and <= 128 } beta ? beta : null
    };

    private static bool IsStorageFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException;

    private static void Report(string code, Exception error) =>
        Trace.TraceWarning("{0} ({1})", code, error.HResult);

    private sealed record PreferencesDocument(int Version, MonitorSettings Settings);
}

internal interface ISettingsStorage
{
    string? Preferences { get; }
    string? LegacyExecutable { get; }
    string? LegacyHistory { get; }
    string? StartupCommand { get; set; }
    bool HasLocalHistory => false;
    void SavePreferences(string document);
}

internal sealed class RegistrySettingsStorage : ISettingsStorage
{
    private const string PreferencesKey = @"Software\Kesila\CodexMonitor";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "KesilaCodexMonitor";

    public string? Preferences => ReadPreference("Preferences");
    public string? LegacyExecutable => ReadPreference("CodexExecutable");
    public string? LegacyHistory => ReadPreference("UsageHistory");
    public bool HasLocalHistory => File.Exists(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kesila", "CodexMonitor", "quota-history.sqlite3"));

    public string? StartupCommand
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            var value = key?.GetValue(StartupName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            // A value of another registry type still occupies this name.
            return value is null ? null : value as string ?? string.Empty;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value is null) key.DeleteValue(StartupName, throwOnMissingValue: false);
            else key.SetValue(StartupName, value, RegistryValueKind.String);
        }
    }

    public void SavePreferences(string document)
    {
        using var key = Registry.CurrentUser.CreateSubKey(PreferencesKey);
        key.SetValue("Preferences", document, RegistryValueKind.String);
    }

    private static string? ReadPreference(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PreferencesKey);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }
}
