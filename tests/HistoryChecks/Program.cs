using Kesila.Codex;
using System.Runtime.InteropServices;

var origin = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
var reset = origin.AddMinutes(10);
var nextReset = reset.AddHours(5);
var options = new HistoryOptions(30, AlertOptions.At25 | AlertOptions.At10 | AlertOptions.At5 |
    AlertOptions.Exhausted | AlertOptions.Reset);
var path = Path.Combine(Path.GetTempPath(), $"kesila-history-test-{Guid.NewGuid():N}.db");
try
{
    using (var store = new HistoryStore(path, origin))
    {
        Check(Observe(store, origin, 48.125, reset).Count == 0, "first observation is a baseline");
        Check(Observe(store, origin.AddMinutes(1), 48.125, reset).Count == 0, "repeats are silent");
        var observations = Query(store, origin.AddMinutes(1));
        Check(observations.Count == 1 && observations[0].Remaining == 48.125 && observations[0].ResetAt == reset,
            "repeated values are deduplicated and observations retain precision");
        Check(KindsAt(Observe(store, origin.AddMinutes(2), 24.875, reset), AlertOptions.At25), "first crossing alerts");
    }

    using (var store = new HistoryStore(path, origin.AddMinutes(2.5)))
    {
        Check(Observe(store, origin.AddMinutes(3), 40, reset).Count == 0, "restart gets a new baseline");
        Check(Observe(store, origin.AddMinutes(4), 24, reset).Count == 0, "stored alert survives restart");
        Check(KindsAt(Observe(store, origin.AddMinutes(5), 9, reset), AlertOptions.At10), "lower crossing alerts");
        Check(KindsAt(Observe(store, origin.AddMinutes(6), 5, reset), AlertOptions.At5), "exact threshold alerts");
        Check(KindsAt(Observe(store, origin.AddMinutes(7), 0, reset), AlertOptions.Exhausted), "zero alerts");
        Check(Observe(store, origin.AddMinutes(9), 40, reset).Count == 0, "same deadline recovery is silent");
        Check(!Query(store, origin.AddMinutes(9)).Last().IsReset, "same deadline upward correction is not a rollover");
        Check(KindsAt(Observe(store, origin.AddMinutes(10), 100, nextReset), AlertOptions.Reset),
            "fresh observed rollover alerts");
        Check(Query(store, origin.AddMinutes(10)).Last() is { IsReset: true }, "observed rollover is marked");
        Check(KindsAt(Observe(store, origin.AddMinutes(11), 20, nextReset), AlertOptions.At25),
            "threshold re-arms in the next observed window");

        var disconnected = new QuotaState(new Quotas(new Limit(20, nextReset), null), ConnectionStatus.Unavailable,
            origin.AddMinutes(11));
        Check(store.Observe(disconnected, options, origin.AddMinutes(12)).Count == 0, "stale cached data is silent");
        store.Observe(disconnected, options, origin.AddMinutes(13));
        Check(Observe(store, origin.AddMinutes(14), 4, nextReset).Count == 0, "no crossing inferred through outage");
        Check(Query(store, origin.AddMinutes(14)).Count(point => point.IsGap && point.At >= origin.AddMinutes(12)) == 1,
            "one explicit gap per uninterrupted outage");

        var demo = new QuotaState(new Quotas(new Limit(100, nextReset), null), ConnectionStatus.Demo, origin.AddMinutes(15));
        var count = Query(store, origin.AddMinutes(14)).Count;
        store.Observe(demo, options, origin.AddMinutes(15));
        Check(Query(store, origin.AddMinutes(15)).Count == count, "demo data stays out of history");
        Check(Observe(store, origin.AddMinutes(25), 80, nextReset.AddHours(5)).Count == 0, "late deadline changes are silent");
        var last = Query(store, origin.AddMinutes(25));
        Check(last[^2].IsGap && !last[^1].IsReset, "large sampling intervals interrupt the chart");

        var weeklyReset = origin.AddDays(7);
        var weekly = new Limit(40, weeklyReset);
        var weekObserved = origin.AddMinutes(30);
        store.Observe(new(new(null, weekly), ConnectionStatus.Connected, weekObserved), options, weekObserved);
        var crossingTime = weekObserved.AddMinutes(1);
        var crossedWeek = store.Observe(new(new(null, weekly with { Remaining = 24 }), ConnectionStatus.Connected,
            crossingTime, QuotaCoverage.Week), options, crossingTime);
        Check(crossedWeek is [{ Window: QuotaWindow.Week, Kind: AlertOptions.At25 }], "weekly alert is independent");
        var onlyShortTime = weekObserved.AddMinutes(5);
        store.Observe(new(new(new(85, nextReset), weekly with { Remaining = 24 }), ConnectionStatus.Connected,
            onlyShortTime, QuotaCoverage.FiveHours), options, onlyShortTime);
        var weekStaleTime = weekObserved.AddMinutes(8);
        Check(store.Read(QuotaWindow.Week, TimeSpan.FromDays(1), weekStaleTime, false).Stale,
            "a five-hour-only notification cannot keep the weekly history fresh");
        store.Observe(new(new(new(86, nextReset), null), ConnectionStatus.Connected, weekStaleTime), options, weekStaleTime);
        Check(store.Read(QuotaWindow.Week, TimeSpan.FromDays(1), weekStaleTime, false).Observations.Last().IsGap,
            "a complete snapshot missing a weekly window leaves a gap");

        store.Prune(1, origin.AddDays(2));
        Check(store.Read(QuotaWindow.FiveHours, TimeSpan.FromDays(3), origin.AddDays(2), true).Observations.Count == 0,
            "retention removes older observations");
    }

    using (var store = new HistoryStore(path, origin.AddDays(2)))
    {
        var at = origin.AddDays(2);
        var due = origin.AddDays(7);
        var shortRetention = options with { RetentionDays = 1 };
        store.Observe(new(new(null, new(40, due)), ConnectionStatus.Connected, at), shortRetention, at);
        var next = at.AddMinutes(1);
        Check(store.Observe(new(new(null, new(20, due)), ConnectionStatus.Connected, next), shortRetention, next).Count == 0,
            "weekly dedup survives observation pruning and restart");
    }

    CheckCustomThresholds(origin);
    CheckProviderHistory(origin);
    CheckProviderMigrationRollback(origin);
    Console.WriteLine("History checks passed.");
}
finally
{
    File.Delete(path);
}

IReadOnlyList<QuotaAlert> Observe(HistoryStore store, DateTimeOffset at, double remaining, DateTimeOffset due) =>
    store.Observe(new QuotaState(new Quotas(new Limit(remaining, due), null), ConnectionStatus.Connected, at), options, at);

static IReadOnlyList<QuotaObservation> Query(HistoryStore store, DateTimeOffset at) =>
    store.Read(QuotaWindow.FiveHours, TimeSpan.FromHours(5), at, false).Observations;

static bool KindsAt(IReadOnlyList<QuotaAlert> alerts, AlertOptions expected) =>
    alerts is [{ Window: QuotaWindow.FiveHours } alert] && alert.Kind == expected;

static void CheckCustomThresholds(DateTimeOffset start)
{
    var file = Path.Combine(Path.GetTempPath(), $"kesila-history-test-{Guid.NewGuid():N}.db");
    var due = start.AddHours(2);
    var legacy = new HistoryOptions(30, AlertOptions.At25);
    var custom = new HistoryOptions(30, AlertOptions.At5, [25, 35, 35, 0, 100]);
    IReadOnlyList<QuotaAlert> Sample(HistoryStore store, int minute, double remaining, HistoryOptions options)
    {
        var at = start.AddMinutes(minute);
        return store.Observe(new(new(new(remaining, due), null), ConnectionStatus.Connected, at), options, at);
    }

    try
    {
        using (var store = new HistoryStore(file, start))
        {
            Sample(store, 0, 50, legacy);
            Check(KindsAt(Sample(store, 1, 20, legacy), AlertOptions.At25), "legacy setting alerts at 25%");
            Sample(store, 2, 51, custom);
            Check(Sample(store, 3, 0, custom) is [{ Kind: AlertOptions.Threshold, Threshold: 35 }],
                "configured thresholds are unique and share legacy deduplication");
            Sample(store, 4, 50, custom);

            var at = start.AddMinutes(5);
            store.Observe(new(Quotas.Empty, ConnectionStatus.Unavailable, at), custom, at);
            var rows = store.Export();
            Check(rows.Count == 6 && rows[0] == new HistoryExportRow(QuotaWindow.FiveHours, start, 50, due, false, false) &&
                rows[^1] is { IsGap: true, IsReset: false, Remaining: null, ResetAt: null },
                "export returns exact samples and explicit gap markers");
            store.ClearHistory();
            Check(store.Export().Count == 0 && Query(store, at).Count == 0, "clear removes raw and chart history");
        }

        using (var store = new HistoryStore(file, start.AddMinutes(6)))
        {
            Check(Sample(store, 6, 65, custom).Count == 0 && store.Export().Count == 1,
                "clear persists and the next live reading establishes a new baseline");
            var changed = custom with { Thresholds = [35, 40, 99] };
            Check(Sample(store, 7, 30, changed) is [{ Kind: AlertOptions.Threshold, Threshold: 40 }],
                "notification identity survives clear/reopen and changing the threshold list");

            var off = legacy with { Thresholds = [] };
            Check(Sample(store, 8, 10, off).Count == 0, "an empty custom list disables percentage alerts");
            Sample(store, 9, 80, changed);
            store.ClearHistory();
            var previouslyUncrossed = changed with { Thresholds = [60] };
            Check(Sample(store, 10, 50, previouslyUncrossed).Count == 0 && store.Export().Count == 1,
                "clearing also resets the active in-memory baseline");
            var limits = new HistoryOptions(30, AlertOptions.Exhausted, [1, 99]);
            Sample(store, 11, 100, limits);
            Check(Sample(store, 12, 0, limits) is
                [{ Threshold: 99 }, { Threshold: 1 }, { Kind: AlertOptions.Exhausted, Threshold: null }],
                "1% and 99% are valid and exhaustion remains independent");
        }
    }
    finally
    {
        File.Delete(file);
    }
}

static void Check(bool condition, string scenario)
{
    if (!condition) throw new InvalidOperationException(scenario);
}

static void CheckProviderHistory(DateTimeOffset start)
{
    var file = Path.Combine(Path.GetTempPath(), $"kesila-legacy-history-{Guid.NewGuid():N}.db");
    try
    {
        var due = start.AddMinutes(5);
        LegacyHistoryFixture.Create(file, start, due);
        var codex = HistoryWindow.Codex(QuotaWindow.FiveHours);
        var other = new HistoryWindow("claude", "5h", TimeSpan.FromHours(5));
        var model = new HistoryWindow("claude", "model", TimeSpan.FromHours(36));
        var options = new HistoryOptions(Thresholds: [25], Alerts: AlertOptions.Reset);
        using (var store = new HistoryStore(file, start))
        {
            var migrated = store.Export("codex");
            Check(migrated is [{ WindowKey: "5h", ProviderKey: "codex", Remaining: 53.125 },
                { WindowKey: "7d", ProviderKey: "codex", Remaining: null, IsGap: true }],
                "migration preserves exact legacy samples and explicit gaps under Codex windows");
            Check(migrated[0].At == start && migrated[0].ResetAt == due && store.Export("claude").Count == 0,
                "migration retains timestamps and does not mix providers");

            var begin = start.AddMinutes(1);
            store.ObserveWindows([new(codex, new(51, due)), new(other, new(58, due)), new(model, new(54, due))], options, begin);
            var crossed = start.AddMinutes(2);
            var alerts = store.ObserveWindows([new(codex, new(20, due)), new(other, new(21, due)), new(model, new(22, due))], options, crossed);
            Check(alerts is [{ ProviderKey: "claude", WindowKey: "5h", Threshold: 25 },
                { ProviderKey: "claude", WindowKey: "model", Threshold: 25 }],
                "alert keys isolate provider and custom window while reusing the migrated Codex ledger");
            Check(store.Read(codex, TimeSpan.FromHours(1), crossed, false).Observations.Last().Remaining == 20 &&
                store.Read(other, TimeSpan.FromHours(1), crossed, false).Observations.Last().Remaining == 21 &&
                store.Read(model, TimeSpan.FromHours(1), crossed, false) is { ProviderKey: "claude", WindowKey: "model", Window: QuotaWindow.Custom },
                "provider and custom window history reads are independent");

            var modelReset = store.ObserveWindows([new(model, new(99, due.AddHours(36)))], options, due);
            Check(modelReset is [{ Kind: AlertOptions.Reset, ProviderKey: "claude", WindowKey: "model" }],
                "rollover uses the custom window duration");
        }

        using (var store = new HistoryStore(file, due))
        {
            var claude = store.Export("claude");
            Check(claude.Count == 5 && claude.All(row => row.ProviderKey == "claude") && store.Export().Count > claude.Count,
                "reopening keeps migrated and new history and supports provider-filtered export");
            Check(claude.Last() is { WindowDuration.TotalHours: 36, IsReset: true },
                "export retains the exact custom duration and observed rollover");

            var modelDue = due.AddHours(36);
            store.ObserveWindows([new(model, new(51, modelDue))], options, due.AddMinutes(1));
            Check(store.ObserveWindows([new(model, new(20, modelDue))], options, due.AddMinutes(2)).Count == 1,
                "each new custom rolling deadline re-arms its threshold");
            store.ClearHistory("claude");
            Check(store.Export("claude").Count == 0 && store.Export("codex").Count > 0,
                "provider-specific clearing leaves other providers' history intact");
        }

        using (var store = new HistoryStore(file, due.AddMinutes(3)))
        {
            var modelDue = due.AddHours(36);
            store.ObserveWindows([new(model, new(51, modelDue))], options, due.AddMinutes(3));
            Check(store.ObserveWindows([new(model, new(20, modelDue))], options, due.AddMinutes(4)).Count == 0,
                "custom provider alert ledger survives clearing samples and reopening");
        }
    }
    finally
    {
        File.Delete(file);
    }
}

static void CheckProviderMigrationRollback(DateTimeOffset start)
{
    var file = Path.Combine(Path.GetTempPath(), $"kesila-legacy-history-{Guid.NewGuid():N}.db");
    try
    {
        var due = start.AddMinutes(5);
        LegacyHistoryFixture.Create(file, start, due);
        LegacyHistoryFixture.Run(file, FormattableString.Invariant($"INSERT INTO observations VALUES (2, {start.UtcTicks}, 50, NULL, 0)"));
        var failed = false;
        try { using var store = new HistoryStore(file, start); }
        catch (IOException) { failed = true; }
        Check(failed, "unmapped legacy windows cannot be silently deleted by a failed migration");

        LegacyHistoryFixture.Run(file, "DELETE FROM observations WHERE quota_window = 2");
        using var reopened = new HistoryStore(file, start);
        Check(reopened.Export("codex").Count == 2, "a rolled-back migration leaves the legacy database intact for retry");
    }
    finally { File.Delete(file); }
}

internal static class LegacyHistoryFixture
{
    public static void Create(string file, DateTimeOffset start, DateTimeOffset due) =>
        Run(file, FormattableString.Invariant($"""
                CREATE TABLE observations (
                    quota_window INTEGER NOT NULL, observed_ticks INTEGER NOT NULL, remaining REAL,
                    reset_ticks INTEGER, is_reset INTEGER NOT NULL,
                    PRIMARY KEY (quota_window, observed_ticks)
                ) WITHOUT ROWID;
                CREATE TABLE alerts (
                    quota_window INTEGER NOT NULL, reset_ticks INTEGER NOT NULL, kind INTEGER NOT NULL,
                    PRIMARY KEY (quota_window, reset_ticks, kind)
                ) WITHOUT ROWID;
                INSERT INTO observations VALUES (0, {start.UtcTicks}, 53.125, {due.UtcTicks}, 0),
                    (1, {start.UtcTicks}, NULL, NULL, 0);
                INSERT INTO alerts VALUES (0, {due.UtcTicks}, 1);
                """));

    public static void Run(string file, string sql)
    {
        CheckResult(Open(file, out var db));
        try { CheckResult(Execute(db, sql, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)); }
        finally { CheckResult(Close(db)); }
    }

    private static void CheckResult(int result)
    {
        if (result != 0) throw new InvalidOperationException($"Legacy fixture SQLite error {result}");
    }

    [DllImport("winsqlite3.dll", EntryPoint = "sqlite3_open16", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int Open(string file, out IntPtr db);

    [DllImport("winsqlite3.dll", EntryPoint = "sqlite3_exec", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int Execute(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql,
        IntPtr callback, IntPtr context, IntPtr error);

    [DllImport("winsqlite3.dll", EntryPoint = "sqlite3_close_v2", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int Close(IntPtr db);
}
