using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace Kesila.Codex;

public sealed class HistoryStore : IDisposable
{
    public static TimeSpan MaxObservationGap => UsageAnalyzer.FreshnessLimit;

    private static readonly (AlertOptions Kind, int Threshold)[] LegacyThresholds =
        [(AlertOptions.At25, 25), (AlertOptions.At10, 10), (AlertOptions.At5, 5)];
    private const int CustomThresholdKeyOffset = 100;
    private const long SchemaVersion = 1;

    private readonly DatabaseHandle _db;
    private readonly Dictionary<(string Provider, string Window), WindowState> _windows = [];
    private DateTimeOffset _nextPrune;
    private int _retentionDays;

    public HistoryStore(string filePath, DateTimeOffset? startedAt = null)
    {
        var fullPath = Path.GetFullPath(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var result = Native.sqlite3_open16(fullPath, out _db);
        try
        {
            Check(result);
            Check(Native.sqlite3_busy_timeout(_db, 500));
            InitializeSchema();
            _nextPrune = startedAt ?? DateTimeOffset.UtcNow;
        }
        catch
        {
            _db.Dispose();
            throw;
        }
    }

    private void InitializeSchema()
    {
        if (ReadSchemaVersion() == SchemaVersion) return;
        Execute("BEGIN IMMEDIATE");
        try
        {
            // Another process can have migrated the file while this connection waited for the write lock.
            var version = ReadSchemaVersion();
            if (version == 0) MigrateLegacySchema();
            else if (version != SchemaVersion) throw new IOException("Unsupported quota history schema version.");
            Execute("COMMIT");
        }
        catch
        {
            RollBack();
            throw;
        }
    }

    private void MigrateLegacySchema()
    {
        var hasObservations = TableExists("observations");
        var hasAlerts = TableExists("alerts");
        if (hasObservations) Execute("ALTER TABLE observations RENAME TO legacy_observations");
        if (hasAlerts) Execute("ALTER TABLE alerts RENAME TO legacy_alerts");
        Execute("""
            CREATE TABLE observations (
                provider_key TEXT NOT NULL,
                window_key TEXT NOT NULL,
                observed_ticks INTEGER NOT NULL,
                window_duration_ticks INTEGER NOT NULL,
                remaining REAL,
                reset_ticks INTEGER,
                is_reset INTEGER NOT NULL,
                PRIMARY KEY (provider_key, window_key, observed_ticks)
            ) WITHOUT ROWID
            """);
        Execute("""
            CREATE TABLE alerts (
                provider_key TEXT NOT NULL,
                window_key TEXT NOT NULL,
                reset_ticks INTEGER NOT NULL,
                kind INTEGER NOT NULL,
                PRIMARY KEY (provider_key, window_key, reset_ticks, kind)
            ) WITHOUT ROWID
            """);

        var fiveHours = HistoryWindow.Codex(QuotaWindow.FiveHours);
        var week = HistoryWindow.Codex(QuotaWindow.Week);
        if (hasObservations)
        {
            Execute(FormattableString.Invariant($"""
                INSERT INTO observations (provider_key, window_key, observed_ticks, window_duration_ticks, remaining, reset_ticks, is_reset)
                SELECT '{HistoryWindow.CodexProviderKey}', CASE quota_window WHEN 0 THEN '{fiveHours.WindowKey}' WHEN 1 THEN '{week.WindowKey}' END,
                       observed_ticks, CASE quota_window WHEN 0 THEN {fiveHours.Duration.Ticks} WHEN 1 THEN {week.Duration.Ticks} END,
                       remaining, reset_ticks, is_reset
                  FROM legacy_observations
                """));
            Execute("DROP TABLE legacy_observations");
        }
        if (hasAlerts)
        {
            Execute($"""
                INSERT INTO alerts (provider_key, window_key, reset_ticks, kind)
                SELECT '{HistoryWindow.CodexProviderKey}', CASE quota_window WHEN 0 THEN '{fiveHours.WindowKey}' WHEN 1 THEN '{week.WindowKey}' END,
                       reset_ticks, kind
                  FROM legacy_alerts
                """);
            Execute("DROP TABLE legacy_alerts");
        }

        Execute("CREATE INDEX observations_by_time ON observations (observed_ticks)");
        Execute("CREATE INDEX alerts_by_reset ON alerts (reset_ticks)");
        Execute(FormattableString.Invariant($"PRAGMA user_version = {SchemaVersion}"));
    }

    private long ReadSchemaVersion()
    {
        using var query = Prepare("PRAGMA user_version");
        if (!query.Step()) throw new IOException("Cannot read quota history schema version.");
        return query.Int64(0);
    }

    private bool TableExists(string table)
    {
        using var query = Prepare("SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = ?1");
        query.Bind(1, table);
        return query.Step();
    }

    // Store operations run on the history worker. Only changes and gap boundaries produce writes.
    public IReadOnlyList<QuotaAlert> Observe(QuotaState state, HistoryOptions options, DateTimeOffset? receivedAt = null)
    {
        if (state.Status == ConnectionStatus.Demo) return [];
        var now = receivedAt ?? DateTimeOffset.UtcNow;
        var live = state.Status == ConnectionStatus.Connected && state.Updated is { } observedAt &&
            observedAt <= now && now - observedAt < MaxObservationGap;
        var at = live ? state.Updated!.Value : now;
        var samples = new List<HistorySample>(2);
        if (!live || (state.Coverage & QuotaCoverage.FiveHours) != 0)
            samples.Add(new(HistoryWindow.Codex(QuotaWindow.FiveHours), live ? state.Quotas.FiveHours : null));
        if (!live || (state.Coverage & QuotaCoverage.Week) != 0)
            samples.Add(new(HistoryWindow.Codex(QuotaWindow.Week), live ? state.Quotas.Week : null));
        return ObserveWindows(samples, options, at, now);
    }

    public IReadOnlyList<QuotaAlert> ObserveWindows(IReadOnlyList<HistorySample> samples, HistoryOptions options, DateTimeOffset observedAt,
        DateTimeOffset? receivedAt = null)
    {
        var seen = new HashSet<(string, string)>();
        foreach (var sample in samples)
        {
            ValidateWindow(sample.Window);
            if (!seen.Add((sample.Window.ProviderKey, sample.Window.WindowKey)))
                throw new ArgumentException("A historical reading can cover each provider window only once.", nameof(samples));
        }

        var now = receivedAt ?? observedAt;
        var fresh = observedAt <= now && now - observedAt < MaxObservationGap;
        var days = Math.Clamp(options.RetentionDays, HistoryOptions.MinRetentionDays, HistoryOptions.MaxRetentionDays);
        if (_retentionDays != days || now >= _nextPrune) Prune(days, now);

        var changes = new List<(HistoryWindow Window, WindowChange Change)>(samples.Count);
        foreach (var sample in samples)
            changes.Add((sample.Window, Track(sample.Window.Duration, GetWindowState(sample.Window),
                fresh ? sample.Limit : null, fresh ? observedAt : now)));
        var alerts = new List<QuotaAlert>();
        if (changes.Any(item => item.Change.HasChanges))
        {
            Execute("BEGIN IMMEDIATE");
            try
            {
                foreach (var (window, change) in changes) Save(window, change, options, alerts);
                Execute("COMMIT");
            }
            catch
            {
                RollBack();
                throw;
            }
        }

        foreach (var (window, change) in changes) _windows[(window.ProviderKey, window.WindowKey)] = change.State;
        return alerts;
    }

    public HistoryView Read(QuotaWindow window, TimeSpan range, DateTimeOffset now, bool stale) =>
        Read(HistoryWindow.Codex(window), range, now, stale);

    public HistoryView Read(HistoryWindow window, TimeSpan range, DateTimeOffset now, bool stale)
    {
        ValidateWindow(window);
        var current = GetWindowState(window);
        var startTicks = now.UtcTicks - Math.Clamp(range.Ticks, 0, now.UtcTicks);
        using var query = Prepare("""
            SELECT observed_ticks, remaining, reset_ticks, is_reset
              FROM observations
             WHERE provider_key = ?1 AND window_key = ?2 AND observed_ticks BETWEEN ?3 AND ?4
             ORDER BY observed_ticks
            """);
        query.Bind(1, window.ProviderKey);
        query.Bind(2, window.WindowKey);
        query.Bind(3, startTicks);
        query.Bind(4, now.UtcTicks);

        var points = new List<QuotaObservation>();
        while (query.Step()) points.Add(ReadObservation(query));

        stale = stale || current.VerifiedAt is not { } verifiedAt || verifiedAt > now || now - verifiedAt >= MaxObservationGap;
        if (!stale && points.Count == 0 && current.Last is { IsGap: false } known &&
            current.VerifiedAt > known.At && current.VerifiedAt.Value.UtcTicks >= startTicks)
            points.Add(known with { At = current.VerifiedAt.Value, IsReset = false });

        var last = points.Count > 0 ? points[^1] : null;
        // An identical live sample verifies the endpoint for the rate calculation without storing another row.
        var appendVerification = !stale && last is { IsGap: false } && current.Last == last &&
            current.VerifiedAt > last.At && current.VerifiedAt <= now;
        if (appendVerification)
            points.Add(last! with { At = current.VerifiedAt!.Value, IsReset = false });
        var insights = UsageAnalyzer.Analyze(window.Duration, points, now, stale);
        if (appendVerification) points.RemoveAt(points.Count - 1);
        return new(window.LegacyWindow, range, now, points, insights, stale)
        {
            ProviderKey = window.ProviderKey, WindowKey = window.WindowKey, WindowDuration = window.Duration
        };
    }

    public IReadOnlyList<HistoryExportRow> Export(string? providerKey = null)
    {
        if (providerKey is not null) ValidateKey(providerKey, nameof(providerKey));
        const string columns = "SELECT observed_ticks, remaining, reset_ticks, is_reset, provider_key, window_key, window_duration_ticks FROM observations";
        const string order = " ORDER BY observed_ticks, provider_key, window_key";
        using var query = Prepare(providerKey is null ? columns + order : columns + " WHERE provider_key = ?1" + order);
        if (providerKey is not null) query.Bind(1, providerKey);
        var rows = new List<HistoryExportRow>();
        while (query.Step())
        {
            var point = ReadObservation(query);
            var window = new HistoryWindow(query.Text(4), query.Text(5), TimeSpan.FromTicks(query.Int64(6)));
            rows.Add(new(window.LegacyWindow, point.At, point.Remaining, point.ResetAt, point.IsReset, point.IsGap)
            {
                ProviderKey = window.ProviderKey, WindowKey = window.WindowKey, WindowDuration = window.Duration
            });
        }
        return rows;
    }

    public void ClearHistory(string? providerKey = null)
    {
        if (providerKey is null)
        {
            Execute("DELETE FROM observations");
            _windows.Clear();
            return;
        }

        ValidateKey(providerKey, nameof(providerKey));
        using var delete = Prepare("DELETE FROM observations WHERE provider_key = ?1");
        delete.Bind(1, providerKey);
        delete.Step();
        foreach (var key in _windows.Keys.Where(key => key.Provider == providerKey).ToArray()) _windows.Remove(key);
    }

    public void Prune(int days, DateTimeOffset now)
    {
        days = Math.Clamp(days, HistoryOptions.MinRetentionDays, HistoryOptions.MaxRetentionDays);
        var cutoff = Math.Max(0, now.UtcTicks - TimeSpan.FromDays(days).Ticks);
        Execute("BEGIN IMMEDIATE");
        try
        {
            using var observations = Prepare("DELETE FROM observations WHERE observed_ticks < ?1");
            observations.Bind(1, cutoff);
            observations.Step();
            // Keep active alert keys even for short history retention.
            using var alerts = Prepare("DELETE FROM alerts WHERE reset_ticks < ?1");
            alerts.Bind(1, cutoff);
            alerts.Step();
            Execute("COMMIT");
        }
        catch
        {
            RollBack();
            throw;
        }

        foreach (var (key, _) in _windows.Where(entry => entry.Value.Last?.At.UtcTicks < cutoff).ToArray())
            _windows.Remove(key);
        _retentionDays = days;
        _nextPrune = now.AddDays(1);
    }

    public void Dispose() => _db.Dispose();

    private static WindowChange Track(TimeSpan duration, WindowState state, Limit? limit, DateTimeOffset at)
    {
        var last = state.Last;
        var verified = state.VerifiedAt;
        if (last is not null && at <= (verified ?? last.At)) return new(state);

        if (limit is null || !double.IsFinite(limit.Remaining) || limit.Remaining is < 0 or > 100)
        {
            if (last is null || last.IsGap) return new(state);
            var gapAt = verified is { } lastVerified && at - lastVerified < MaxObservationGap
                ? at : GapStart(last, verified);
            var gap = new QuotaObservation(gapAt, null, null, IsGap: true);
            return new(new(gap, null), Gap: gap);
        }

        var continuous = last is { IsGap: false } && verified is { } lastSeen && at - lastSeen < MaxObservationGap;
        if (continuous && last!.Remaining == limit.Remaining && last.ResetAt == limit.Reset)
            return new(new(last, at));

        var isReset = continuous && last!.ResetAt is { } oldReset && limit.Reset is { } newReset &&
            last.At < oldReset && oldReset <= at && at - oldReset < MaxObservationGap && newReset > at &&
            newReset - at - MaxObservationGap <= duration && limit.Remaining > last.Remaining;
        var sample = new QuotaObservation(at, limit.Remaining, limit.Reset, IsReset: isReset);
        QuotaObservation? gapBefore = null;
        if (!continuous && last is { IsGap: false })
        {
            var gapAt = GapStart(last, verified);
            if (gapAt < at) gapBefore = new(gapAt, null, null, IsGap: true);
        }
        return new(new(sample, at), gapBefore, sample, continuous ? last : null);
    }

    // After restart the last persisted change is the only known observation boundary.
    private static DateTimeOffset GapStart(QuotaObservation last, DateTimeOffset? verified) =>
        verified is { } seen ? seen.Add(MaxObservationGap).AddTicks(-1) : last.At.AddTicks(1);

    private void Save(HistoryWindow window, WindowChange change, HistoryOptions options, List<QuotaAlert> alerts)
    {
        if (change.Gap is { } gap) SaveObservation(window, gap);
        if (change.Sample is not { } sample) return;
        SaveObservation(window, sample);
        if (sample.ResetAt is not { } reset || reset <= sample.At || sample.Remaining is not { } remaining) return;

        if (sample.IsReset)
        {
            if ((options.Alerts & AlertOptions.Reset) != 0 && RecordAlert(window, reset, (int)AlertOptions.Reset))
                alerts.Add(CreateAlert(window, AlertOptions.Reset, remaining));
            return;
        }

        if (change.Previous is not { Remaining: { } previous } last || last.ResetAt != reset || remaining >= previous)
            return;
        if (options.Thresholds is { } thresholds)
        {
            foreach (var threshold in thresholds.Where(value => value is >= 1 and <= 99).Distinct().OrderDescending())
            {
                if (previous > threshold && remaining <= threshold && RecordAlert(window, reset, ThresholdLedgerKey(threshold)))
                    alerts.Add(CreateAlert(window, AlertOptions.Threshold, remaining, threshold));
            }
        }
        else
        {
            foreach (var (kind, threshold) in LegacyThresholds)
            {
                if ((options.Alerts & kind) != 0 && previous > threshold && remaining <= threshold &&
                    RecordAlert(window, reset, (int)kind))
                    alerts.Add(CreateAlert(window, kind, remaining));
            }
        }

        if ((options.Alerts & AlertOptions.Exhausted) != 0 && previous > 0 && remaining == 0 &&
            RecordAlert(window, reset, (int)AlertOptions.Exhausted))
            alerts.Add(CreateAlert(window, AlertOptions.Exhausted, remaining));
    }

    private static QuotaAlert CreateAlert(HistoryWindow window, AlertOptions kind, double remaining, int? threshold = null) =>
        new(window.LegacyWindow, kind, remaining, threshold) { ProviderKey = window.ProviderKey, WindowKey = window.WindowKey };

    private static int ThresholdLedgerKey(int threshold)
    {
        // Match keys already written by earlier versions for their percentage alerts.
        foreach (var (kind, legacyThreshold) in LegacyThresholds)
            if (threshold == legacyThreshold) return (int)kind;
        return CustomThresholdKeyOffset + threshold;
    }

    private bool RecordAlert(HistoryWindow window, DateTimeOffset reset, int key)
    {
        using var insert = Prepare("INSERT OR IGNORE INTO alerts (provider_key, window_key, reset_ticks, kind) VALUES (?1, ?2, ?3, ?4)");
        insert.Bind(1, window.ProviderKey);
        insert.Bind(2, window.WindowKey);
        insert.Bind(3, reset.UtcTicks);
        insert.Bind(4, (long)key);
        insert.Step();
        return Native.sqlite3_changes(_db) == 1;
    }

    private WindowState GetWindowState(HistoryWindow window)
    {
        var key = (window.ProviderKey, window.WindowKey);
        if (!_windows.TryGetValue(key, out var state))
        {
            state = new(ReadLast(window), null);
            _windows.Add(key, state);
        }
        return state;
    }

    private QuotaObservation? ReadLast(HistoryWindow window)
    {
        using var query = Prepare("""
            SELECT observed_ticks, remaining, reset_ticks, is_reset
              FROM observations WHERE provider_key = ?1 AND window_key = ?2 ORDER BY observed_ticks DESC LIMIT 1
            """);
        query.Bind(1, window.ProviderKey);
        query.Bind(2, window.WindowKey);
        return query.Step() ? ReadObservation(query) : null;
    }

    private static QuotaObservation ReadObservation(Statement row)
    {
        var at = new DateTimeOffset(row.Int64(0), TimeSpan.Zero);
        var remaining = row.IsNull(1) ? (double?)null : row.Double(1);
        var reset = row.IsNull(2) ? (DateTimeOffset?)null : new DateTimeOffset(row.Int64(2), TimeSpan.Zero);
        return new(at, remaining, reset, IsReset: row.Int64(3) == 1, IsGap: remaining is null);
    }

    private void SaveObservation(HistoryWindow window, QuotaObservation observation)
    {
        using var insert = Prepare("""
            INSERT INTO observations (provider_key, window_key, observed_ticks, window_duration_ticks, remaining, reset_ticks, is_reset)
            VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)
            """);
        insert.Bind(1, window.ProviderKey);
        insert.Bind(2, window.WindowKey);
        insert.Bind(3, observation.At.UtcTicks);
        insert.Bind(4, window.Duration.Ticks);
        // Unbound parameters are SQL NULL.
        if (observation.Remaining is { } remaining) insert.Bind(5, remaining);
        if (observation.ResetAt is { } reset) insert.Bind(6, reset.UtcTicks);
        insert.Bind(7, observation.IsReset ? 1L : 0L);
        insert.Step();
    }

    private static void ValidateWindow(HistoryWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        ValidateKey(window.ProviderKey, nameof(window.ProviderKey));
        ValidateKey(window.WindowKey, nameof(window.WindowKey));
        if (window.Duration <= TimeSpan.Zero)
            throw new ArgumentException("Quota window duration must be positive.", nameof(window));
    }

    private static void ValidateKey(string key, string parameterName)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new ArgumentException("Quota history keys must be short identifiers.", parameterName);
    }

    private void Execute(string sql)
    {
        using var statement = Prepare(sql);
        statement.Step();
    }

    private void RollBack()
    {
        try { Execute("ROLLBACK"); }
        catch (IOException) { /* Keep the original database error. */ }
    }

    private Statement Prepare(string sql)
    {
        Check(Native.sqlite3_prepare_v2(_db, sql, -1, out var handle, IntPtr.Zero));
        return new(handle);
    }

    private static void Check(int result)
    {
        if (result != 0) throw new IOException($"Quota history SQLite operation failed ({result}).");
    }

    private readonly record struct WindowState(QuotaObservation? Last, DateTimeOffset? VerifiedAt);

    private readonly record struct WindowChange(WindowState State, QuotaObservation? Gap = null,
        QuotaObservation? Sample = null, QuotaObservation? Previous = null)
    {
        public bool HasChanges => Gap is not null || Sample is not null;
    }

    private sealed class Statement(StatementHandle handle) : IDisposable
    {
        public void Bind(int index, long value) => Check(Native.sqlite3_bind_int64(handle, index, value));
        public void Bind(int index, double value) => Check(Native.sqlite3_bind_double(handle, index, value));
        public void Bind(int index, string value) => Check(Native.sqlite3_bind_text(handle, index, value, -1, new IntPtr(-1)));
        public bool IsNull(int index) => Native.sqlite3_column_type(handle, index) == 5; // SQLITE_NULL
        public long Int64(int index) => Native.sqlite3_column_int64(handle, index);
        public double Double(int index) => Native.sqlite3_column_double(handle, index);
        public string Text(int index) => Marshal.PtrToStringUTF8(Native.sqlite3_column_text(handle, index))
            ?? throw new IOException("Quota history text value is missing.");

        public bool Step() => Native.sqlite3_step(handle) switch
        {
            100 => true, // SQLITE_ROW
            101 => false, // SQLITE_DONE
            var result => throw new IOException($"Quota history SQLite operation failed ({result}).")
        };

        public void Dispose() => handle.Dispose();
    }

    private sealed class DatabaseHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public DatabaseHandle() : base(ownsHandle: true) { }
        protected override bool ReleaseHandle() => Native.sqlite3_close_v2(handle) == 0;
    }

    private sealed class StatementHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public StatementHandle() : base(ownsHandle: true) { }
        protected override bool ReleaseHandle()
        {
            Native.sqlite3_finalize(handle);
            return true; // SQLite releases the statement even when it reports the previous step error.
        }
    }

    private static class Native
    {
        private const string Library = "winsqlite3.dll";
        private const CallingConvention Convention = CallingConvention.Cdecl;
        private const DllImportSearchPath SearchPath = DllImportSearchPath.System32;

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string fileName, out DatabaseHandle db);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_close_v2(IntPtr db);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_busy_timeout(DatabaseHandle db, int milliseconds);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_prepare_v2(DatabaseHandle db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql,
            int bytes, out StatementHandle statement, IntPtr tail);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_finalize(IntPtr statement);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_step(StatementHandle statement);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_bind_int64(StatementHandle statement, int index, long value);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_bind_double(StatementHandle statement, int index, double value);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_bind_text(StatementHandle statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value,
            int bytes, IntPtr destroy);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_column_type(StatementHandle statement, int index);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern long sqlite3_column_int64(StatementHandle statement, int index);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern double sqlite3_column_double(StatementHandle statement, int index);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern IntPtr sqlite3_column_text(StatementHandle statement, int index);

        [DllImport(Library, CallingConvention = Convention, ExactSpelling = true), DefaultDllImportSearchPaths(SearchPath)]
        public static extern int sqlite3_changes(DatabaseHandle db);
    }
}
