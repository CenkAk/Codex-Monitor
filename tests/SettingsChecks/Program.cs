using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Kesila.Monitor;

const string CurrentExe = @"C:\Kesila New\KesilaCodexMonitor.exe";
const string CurrentCommand = "\"C:\\Kesila New\\KesilaCodexMonitor.exe\" --startup";
const string PriorCommand = "\"D:\\Kesila Old\\KesilaCodexMonitor.exe\" --startup";

var legacy = new MemoryStorage
{
    LegacyExecutable = @"C:\Codex\codex.exe",
    LegacyHistory = "400:59",
    StartupCommand = PriorCommand
};
var migrated = new SettingsService(legacy, CurrentExe);
Check(migrated.Current.RetentionDays == 365, "Legacy retention clamps to existing limit");
Check(migrated.Current.Thresholds.SequenceEqual(new[] { 25, 10 }), "Legacy mask maps only recognized threshold bits");
Check(migrated.Current.ExhaustedAlert && migrated.Current.ResetAlert, "Legacy alert toggles survive migration");
Check(migrated.Current.Executable == legacy.LegacyExecutable, "Legacy executable survives migration");
Check(migrated.Current.EnabledProviderIds.SequenceEqual(["codex"]) && migrated.Current.TaskbarProviderId == "codex",
    "Unversioned preferences upgrade with Codex enabled and selected");
Check(migrated.Current.StartWithWindows && legacy.StartupCommand == CurrentCommand,
    "Run command follows the new launch path");
Check(legacy.Saves == 1, "Migration persists an authoritative settings document");
legacy.LegacyHistory = "2:4";
Check(new SettingsService(legacy, CurrentExe).Current.RetentionDays == 365 && legacy.Saves == 1,
    "Saved settings win on later launches without another write");

var v1 = new MemoryStorage
{
    Preferences = """
        {"version":1,"settings":{"theme":"light","monitor":"DISPLAY2","retentionDays":14,
        "thresholds":[50,9],"reconcileSeconds":75,"startWithWindows":true,"executable":"codex.exe"}}
        """,
    LegacyHistory = "2:4",
    StartupCommand = PriorCommand
};
var upgraded = new SettingsService(v1, CurrentExe);
using (var document = JsonDocument.Parse(v1.Preferences!))
{
    var envelope = document.RootElement;
    var preferences = envelope.GetProperty("settings");
    Check(envelope.GetProperty("version").GetInt32() == 2
        && preferences.GetProperty("enabledProviderIds")[0].GetString() == "codex"
        && preferences.GetProperty("taskbarProviderId").GetString() == "codex",
        "Schema 1 upgrades to schema 2 and enables Codex for existing users");
}
Check(v1.Saves == 1 && v1.StartupCommand == CurrentCommand
    && upgraded.Current.Theme == AppTheme.Light
    && upgraded.Current.Monitor == "DISPLAY2"
    && upgraded.Current.RetentionDays == 14
    && upgraded.Current.Thresholds.SequenceEqual([50, 9])
    && upgraded.Current.ReconcileSeconds == 75
    && upgraded.Current.StartWithWindows
    && upgraded.Current.Executable == "codex.exe",
    "Schema upgrade retains the existing preferences and refreshes owned startup");
Check(new SettingsService(v1, CurrentExe).Current.RetentionDays == 14 && v1.Saves == 1,
    "Reopening upgraded settings avoids another save");
const string UnwritableV1 = """{"version":1,"settings":{"retentionDays":14}}""";
var readOnlyV1 = new MemoryStorage { Preferences = UnwritableV1, FailSave = true };
Check(new SettingsService(readOnlyV1, CurrentExe).Current.RetentionDays == 14
    && readOnlyV1.Preferences == UnwritableV1,
    "A failed schema upgrade keeps the original document and uses its settings for this launch");

var storage = new MemoryStorage();
var settings = new SettingsService(storage, CurrentExe);
Check(storage.Saves == 0 && settings.Current.Placement == WidgetPlacement.NotificationArea, "New installations start with defaults");
var notifications = 0;
settings.Changed += (before, after) =>
{
    Check(ReferenceEquals(settings.Current, after), "Change sees committed snapshot");
    Check(!ReferenceEquals(before, after), "Change supplies prior snapshot");
    notifications++;
};
var mutable = new[] { 18, 80, 18, -5, 120 };
settings.Update(s => s with { Theme = AppTheme.Dark, Thresholds = mutable, ReconcileSeconds = 900, AcrylicOpacity = 3 });
mutable[0] = 42;
settings.Current.Thresholds[0] = 42;
Check(settings.Current.Thresholds.SequenceEqual(new[] { 80, 18 }), "Thresholds normalize and cannot be mutated through arrays");
Check(settings.Current.ReconcileSeconds == 180 && settings.Current.AcrylicOpacity == 1, "Numeric preferences normalize");
settings.Update(s => s with { Thresholds = [18, 80] });
Check(notifications == 1 && storage.Saves == 1, "Equivalent settings avoid writes and events");
var reloaded = new SettingsService(storage, CurrentExe).Current;
Check(reloaded.Theme == AppTheme.Dark && reloaded.Thresholds.SequenceEqual(new[] { 80, 18 }),
    "Typed appearance and custom thresholds round-trip");

settings.Update(s => s with { StartWithWindows = true });
Check(storage.StartupCommand == CurrentCommand, "Enabling startup writes the owned command");
storage.FailSave = true;
Throws<IOException>(() => settings.Reset(), "Failed Reset propagates the persistence error");
Check(settings.Current.StartWithWindows && storage.StartupCommand == CurrentCommand && notifications == 2,
    "Failed persistence rolls startup back and emits no changes");
storage.FailSave = false;
settings.Reset();
Check(!settings.Current.StartWithWindows && storage.StartupCommand is null && settings.Current.Theme == AppTheme.System,
    "Reset restores defaults and removes the owned command");

var foreign = new MemoryStorage { StartupCommand = "\"C:\\Other\\Other.exe\" --startup" };
var isolated = new SettingsService(foreign, CurrentExe);
Throws<InvalidOperationException>(() => isolated.Update(s => s with { StartWithWindows = true }),
    "Another program's command cannot be overwritten");
Check(foreign.StartupCommand?.Contains("Other.exe") == true && foreign.Saves == 0,
    "Foreign startup values are preserved");

const string FutureJson = """{"version":9001,"settings":{"startWithWindows":true}}""";
var newer = new MemoryStorage { Preferences = FutureJson, StartupCommand = PriorCommand };
var protectedSettings = new SettingsService(newer, CurrentExe);
Throws<InvalidOperationException>(() => protectedSettings.Update(s => s with { Theme = AppTheme.Light }),
    "Older builds reject edits to settings written by newer versions");
Throws<InvalidOperationException>(() => protectedSettings.Reset(), "Reset respects future schemas");
Check(newer.Preferences == FutureJson && newer.Saves == 0 && newer.StartupCommand == PriorCommand,
    "Future schemas leave both preferences and startup data intact");

var mixedCase = new MemoryStorage { Preferences = """{"Version":3,"Settings":{}}""" };
Throws<InvalidOperationException>(() => new SettingsService(mixedCase, CurrentExe).Reset(),
    "Version detection uses the same case-insensitive property rules as deserialization");

var invalid = new MemoryStorage { Preferences = "{ invalid JSON" };
var repaired = new SettingsService(invalid, CurrentExe);
Check(invalid.Saves == 0, "Opening malformed settings retains the original document");
repaired.Reset();
Check(invalid.Saves == 1 && invalid.Preferences?.StartsWith("{\"version\":2") == true,
    "An explicit reset repairs a malformed document even when the in-memory settings are defaults");

var renamed = new MemoryStorage();
var renamedApp = new SettingsService(renamed, @"C:\Kesila\Quota Widget.exe");
renamedApp.Update(s => s with { StartWithWindows = true });
renamedApp.Update(s => s with { StartWithWindows = false });
Check(renamed.StartupCommand is null, "A renamed executable can remove its own startup registration");

var providers = new MemoryStorage();
var providerSettings = new SettingsService(providers, CurrentExe);
Check(providerSettings.Current.EnabledProviderIds.SequenceEqual(["codex"])
    && providerSettings.Current.TaskbarProviderId == "codex", "Fresh provider preferences default to Codex");
var ids = new[] { " CoDex ", "vendor.two", " VENDOR.TWO", "invalid id", "" };
providerSettings.Update(s => s with { EnabledProviderIds = ids, TaskbarProviderId = " VENDOR.TWO " });
ids[1] = "mutated";
providerSettings.Current.EnabledProviderIds[0] = "mutated";
Check(providerSettings.Current.EnabledProviderIds.SequenceEqual(["codex", "vendor.two"])
    && providerSettings.Current.TaskbarProviderId == "vendor.two", "Provider IDs normalize and remain immutable");
providerSettings.Update(s => s with { EnabledProviderIds = ["vendor.two", "CoDex"] });
Check(providers.Saves == 1, "Equivalent provider sets do not rewrite preferences");
var providerReload = new SettingsService(providers, CurrentExe);
Check(providerReload.Current.EnabledProviderIds.SequenceEqual(["codex", "vendor.two"])
    && providerReload.Current.TaskbarProviderId == "vendor.two", "Provider settings round-trip");
providerReload.Update(s => s with { EnabledProviderIds = [] });
var disabled = new SettingsService(providers, CurrentExe).Current;
Check(disabled.EnabledProviderIds.Length == 0 && disabled.TaskbarProviderId == "vendor.two",
    "Disabling all providers keeps that explicit choice and remembers the taskbar provider");
providerReload.Update(s => s with { TaskbarProviderId = "invalid id" });
Check(providerReload.Current.TaskbarProviderId == "codex", "Invalid taskbar provider IDs fall back to Codex");
providerReload.Reset();
Check(providerReload.Current.EnabledProviderIds.SequenceEqual(["codex"])
    && providerReload.Current.TaskbarProviderId == "codex", "Reset restores the provider defaults");

var updateStorage = new MemoryStorage { Preferences = """{"version":2,"settings":{"retentionDays":14}}""" };
var updateSettings = new SettingsService(updateStorage, CurrentExe);
Check(updateSettings.Current.UpdateChannel == UpdateReleaseChannel.Stable
    && !updateSettings.Current.CheckForUpdatesAutomatically
    && updateSettings.Current.RetentionDays == 14, "Existing settings retain history retention and default to manual stable updates");
var checkedAt = DateTimeOffset.Parse("2026-12-05T17:00:00Z");
updateSettings.Update(s => s with
{
    UpdateChannel = UpdateReleaseChannel.Beta,
    CheckForUpdatesAutomatically = true,
    LastUpdateCheckUtc = checkedAt,
    PostponeUpdatesUntilUtc = checkedAt.AddDays(1),
    SkippedBetaRelease = "0.8.0-beta.2",
    SkippedStableRelease = "0.8.0"
});
var updateReload = new SettingsService(updateStorage, CurrentExe);
Check(updateReload.Current == updateSettings.Current && updateStorage.Saves == 1, "Update preferences round-trip without an extra write");
updateReload.Reset();
Check(updateReload.Current.UpdateChannel == UpdateReleaseChannel.Stable
    && !updateReload.Current.CheckForUpdatesAutomatically && updateReload.Current.LastUpdateCheckUtc is null,
    "Reset restores manual updates and clears the previous check");

var freshStorage = new MemoryStorage();
var fresh = new SettingsService(freshStorage, CurrentExe);
Check(fresh.Current is { OnboardingPending: true, Language: "system" } && freshStorage.Saves == 0,
    "A fresh user gets optional onboarding and follows the Windows language");
fresh.Update(s => s with { OnboardingPending = false, Language = "tr" });
var completed = new SettingsService(freshStorage, CurrentExe);
Check(completed.Current is { OnboardingPending: false, Language: "tr" } && freshStorage.Saves == 1,
    "Skipping or finishing onboarding stays recorded together with language across launches");
completed.Update(s => s with { Language = "unsupported" });
Check(new SettingsService(freshStorage, CurrentExe).Current is { OnboardingPending: false, Language: "system" },
    "Unsupported app language falls back without reopening onboarding");
completed.Reset();
Check(!new SettingsService(freshStorage, CurrentExe).Current.OnboardingPending,
    "Resetting preferences leaves onboarding optional from Settings");

const string PreviousReleaseJson = """
    {"version":2,"settings":{"theme":"dark","monitor":"DISPLAY2","allMonitors":true,"thresholds":[25,10],
    "retentionDays":45,"startWithWindows":true,"updateChannel":"beta","checkForUpdatesAutomatically":true}}
    """;
var previousReleaseStorage = new MemoryStorage { Preferences = PreviousReleaseJson, StartupCommand = PriorCommand };
var previousRelease = new SettingsService(previousReleaseStorage, CurrentExe).Current;
Check(previousRelease is { OnboardingPending: false, Language: "system", Theme: AppTheme.Dark,
    Monitor: "DISPLAY2", AllMonitors: true, RetentionDays: 45, StartWithWindows: true,
    UpdateChannel: UpdateReleaseChannel.Beta, CheckForUpdatesAutomatically: true } &&
    previousRelease.Thresholds.SequenceEqual([25, 10]) && previousReleaseStorage.Preferences == PreviousReleaseJson &&
    previousReleaseStorage.StartupCommand == CurrentCommand && previousReleaseStorage.Saves == 0,
    "Upgrading v0.7 preferences preserves existing choices and skips automatic onboarding");
Check(!new SettingsService(new MemoryStorage { HasLocalHistory = true }, CurrentExe).Current.OnboardingPending,
    "Existing SQLite history alone suppresses new-user onboarding");
Check(!migrated.Current.OnboardingPending && !upgraded.Current.OnboardingPending,
    "Legacy preferences also suppress new-user onboarding");

var originalFormatting = CultureInfo.CurrentCulture;
var originalUiCulture = CultureInfo.CurrentUICulture;
Loc.Select("tr");
Check(Loc.IsTurkish && Loc.Culture.Name == "tr-TR" && Loc.T("Settings") == "Ayarlar" &&
    Loc.T("Display language") == "Görüntüleme dili" && Loc.Format("{0:0.#}%", 12.5) == "%12,5" &&
    Loc.Format("Connected to {0}", "Codex") == "Codex bağlı",
    "Explicit Turkish uses the localized catalog and formats visual percentages");
Loc.Select("en");
Check(!Loc.IsTurkish && Loc.Culture.Name == "en-US" && Loc.T("Settings") == "Settings" &&
    Loc.Format("{0:0.#}%", 12.5) == "12.5%" && Loc.T("Kesila Codex Monitor") == "Kesila Codex Monitor",
    "Explicit English retains default copy and falls back for brand names");
Loc.Select("system");
Check(Loc.IsTurkish == (originalUiCulture.TwoLetterISOLanguageName == "tr") &&
    CultureInfo.CurrentCulture == originalFormatting && CultureInfo.CurrentUICulture == originalUiCulture,
    "System follows Windows UI language without affecting protocol and export formatting");

var turkish = (Dictionary<string, string>)typeof(Loc)
    .GetField("Turkish", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
foreach (var (english, translated) in turkish)
    Check(!string.IsNullOrWhiteSpace(translated) &&
        CompositeFormat.Parse(english).MinimumArgumentCount == CompositeFormat.Parse(translated).MinimumArgumentCount,
        $"Translation must preserve format arguments for {english}");
Console.WriteLine($"Localization checks passed with {turkish.Count} Turkish resource keys.");

var storageFixture = Directory.CreateTempSubdirectory("kesila-storage-");
try
{
    string Folder(string category, string name, string file, bool expired = true)
    {
        var path = Directory.CreateDirectory(Path.Combine(storageFixture.FullName, category, name)).FullName;
        var member = Path.Combine(path, file);
        File.WriteAllText(member, "fixture");
        if (expired)
        {
            File.SetLastWriteTimeUtc(member, DateTime.UtcNow.AddDays(-40));
            Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-40));
        }
        return path;
    }
    var oldest = Folder("Upgrade backups", "upgrade-0.9.0-20261001-120000-000-12", "preferences.reg");
    var unknownBackup = Folder("Upgrade backups", "upgrade-0.9.0-20261002-120000-000-12", "unknown.txt");
    var previousBackup = Folder("Upgrade backups", "upgrade-0.9.0-20261003-120000-000-12", "quota-history.sqlite3");
    var newestBackup = Folder("Upgrade backups", "upgrade-0.9.0-20261004-120000-000-12", "quota-history.sqlite3");
    var setup = "Kesila-Codex-Monitor-v0.9.0-win-x64-Setup.exe";
    var expiredUpdate = Folder("Updates", Guid.NewGuid().ToString("N"), setup);
    var recentUpdate = Folder("Updates", Guid.NewGuid().ToString("N"), setup, expired: false);
    var protectedUpdate = Folder("Updates", Guid.NewGuid().ToString("N"), setup);
    var unknownUpdate = Folder("Updates", Guid.NewGuid().ToString("N"), "unknown.txt");
    var active = Path.Combine(storageFixture.FullName, "quota-history.sqlite3");
    File.WriteAllText(active, "active");
    Check(LocalStorage.Inspect(storageFixture.FullName, storageFixture.FullName) is { Backups: 4, Updates: 4, HistoryBytes: 6 },
        "Storage inventory counts recognized layout without changing active history");
    Check(LocalStorage.CleanBackups(storageFixture.FullName) == 1 &&
        !Directory.Exists(oldest) && Directory.Exists(unknownBackup) &&
        Directory.Exists(previousBackup) && Directory.Exists(newestBackup) && File.ReadAllText(active) == "active",
        "Confirmed cleanup keeps active history, two newest backups and unknown entries");
    Check(LocalStorage.CleanOldUpdates(Path.Combine(protectedUpdate, setup), storageFixture.FullName) == 1 &&
        !Directory.Exists(expiredUpdate) && Directory.Exists(recentUpdate) && Directory.Exists(protectedUpdate) &&
        Directory.Exists(unknownUpdate), "Only expired and unused staged updates are eligible");
} finally { storageFixture.Delete(recursive: true); }

Console.WriteLine("Settings checks passed.");

static void Check(bool passed, string failure)
{
    if (!passed) throw new Exception(failure);
}

static void Throws<T>(Action action, string failure) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception(failure);
}

internal sealed class MemoryStorage : ISettingsStorage
{
    public string? Preferences { get; set; }
    public string? LegacyExecutable { get; set; }
    public string? LegacyHistory { get; set; }
    public string? StartupCommand { get; set; }
    public bool HasLocalHistory { get; set; }
    public bool FailSave { get; set; }
    public int Saves { get; private set; }
    public void SavePreferences(string document)
    {
        if (FailSave) throw new IOException("Injected write failure.");
        Preferences = document;
        Saves++;
    }
}
