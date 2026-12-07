namespace Kesila.Codex;

public enum QuotaWindow { FiveHours, Week, Custom }

public sealed record HistoryWindow(string ProviderKey, string WindowKey, TimeSpan Duration)
{
    public const string CodexProviderKey = "codex";
    public const string FiveHoursKey = "5h";
    public const string WeekKey = "7d";

    private static readonly HistoryWindow CodexFiveHours = new(CodexProviderKey, FiveHoursKey, TimeSpan.FromHours(5));
    private static readonly HistoryWindow CodexWeek = new(CodexProviderKey, WeekKey, TimeSpan.FromDays(7));

    public static HistoryWindow Codex(QuotaWindow window) => window switch
    {
        QuotaWindow.FiveHours => CodexFiveHours,
        QuotaWindow.Week => CodexWeek,
        _ => throw new ArgumentOutOfRangeException(nameof(window))
    };

    internal static string DefaultKey(QuotaWindow window) => window == QuotaWindow.Custom ? "custom" : Codex(window).WindowKey;
    internal static TimeSpan DefaultDuration(QuotaWindow window) => window == QuotaWindow.Custom ? TimeSpan.Zero : Codex(window).Duration;

    internal QuotaWindow LegacyWindow => Duration == CodexFiveHours.Duration ? QuotaWindow.FiveHours
        : Duration == CodexWeek.Duration ? QuotaWindow.Week : QuotaWindow.Custom;
}

public sealed record HistorySample(HistoryWindow Window, Limit? Limit);

public sealed record QuotaObservation(DateTimeOffset At, double? Remaining, DateTimeOffset? ResetAt,
    bool IsReset = false, bool IsGap = false);

public sealed record UsageInsights(double? RecentRate, double? Change, TimeSpan? Exhaustion, bool HighRate)
{
    public static UsageInsights Empty { get; } = new(null, null, null, false);
}

public sealed record HistoryView(QuotaWindow Window, TimeSpan Range, DateTimeOffset Now,
    IReadOnlyList<QuotaObservation> Observations, UsageInsights Insights, bool Stale)
{
    public string ProviderKey { get; init; } = HistoryWindow.CodexProviderKey;
    public string WindowKey { get; init; } = HistoryWindow.DefaultKey(Window);
    public TimeSpan WindowDuration { get; init; } = HistoryWindow.DefaultDuration(Window);
}

public sealed record HistoryExportRow(QuotaWindow Window, DateTimeOffset At, double? Remaining, DateTimeOffset? ResetAt,
    bool IsReset, bool IsGap)
{
    public string ProviderKey { get; init; } = HistoryWindow.CodexProviderKey;
    public string WindowKey { get; init; } = HistoryWindow.DefaultKey(Window);
    public TimeSpan WindowDuration { get; init; } = HistoryWindow.DefaultDuration(Window);
}

[Flags]
public enum AlertOptions { None = 0, At25 = 1, At10 = 2, At5 = 4, Exhausted = 8, Reset = 16, Threshold = 32 }

public sealed record HistoryOptions(int RetentionDays = HistoryOptions.DefaultRetentionDays, AlertOptions Alerts = AlertOptions.None,
    IReadOnlyList<int>? Thresholds = null)
{
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 365;
    public const int DefaultRetentionDays = 30;
    public const AlertOptions AllAlerts = AlertOptions.At25 | AlertOptions.At10 | AlertOptions.At5 |
        AlertOptions.Exhausted | AlertOptions.Reset;
}

public sealed record QuotaAlert(QuotaWindow Window, AlertOptions Kind, double Remaining, int? Threshold = null)
{
    public string ProviderKey { get; init; } = HistoryWindow.CodexProviderKey;
    public string WindowKey { get; init; } = HistoryWindow.DefaultKey(Window);
}

public static class UsageAnalyzer
{
    public static readonly TimeSpan FreshnessLimit = TimeSpan.FromMinutes(6);

    public static UsageInsights Analyze(QuotaWindow window, IReadOnlyList<QuotaObservation> observations,
        DateTimeOffset now, bool stale) => Analyze(HistoryWindow.Codex(window).Duration, observations, now, stale);

    public static UsageInsights Analyze(TimeSpan duration, IReadOnlyList<QuotaObservation> observations,
        DateTimeOffset now, bool stale)
    {
        if (stale || observations.Count < 2) return UsageInsights.Empty;
        var latest = observations[^1];
        if (!Usable(latest) || latest.At > now || now - latest.At > FreshnessLimit) return UsageInsights.Empty;

        var firstIndex = observations.Count - 1;
        while (firstIndex > 0 && Continuous(observations[firstIndex - 1], observations[firstIndex]))
            firstIndex--;

        var first = observations[firstIndex];
        double? change = firstIndex == observations.Count - 1 ? null : latest.Remaining!.Value - first.Remaining!.Value;

        var recentDuration = TimeSpan.FromTicks(Math.Min(duration.Ticks / 5, TimeSpan.FromHours(12).Ticks));
        var minimumDuration = TimeSpan.FromTicks(Math.Min(recentDuration.Ticks / 6, TimeSpan.FromMinutes(30).Ticks));
        var start = observations.Count - 1;
        while (start > firstIndex && latest.At - observations[start - 1].At <= recentDuration &&
            observations[start - 1].Remaining >= observations[start].Remaining)
            start--;

        var elapsed = latest.At - observations[start].At;
        if (observations.Count - start < 3 || elapsed < minimumDuration)
            return new(null, change, null, false);

        var remaining = latest.Remaining!.Value;
        var rate = (observations[start].Remaining!.Value - remaining) / elapsed.TotalHours;
        TimeSpan? exhaustion = null;
        if (rate > 0 && remaining > 0 && latest.ResetAt is { } reset && reset > now &&
            remaining / rate < (reset - now).TotalHours)
            exhaustion = TimeSpan.FromHours(remaining / rate);

        return new(rate, change, exhaustion, IsHighRate(observations, start, rate, minimumDuration));
    }

    private static bool IsHighRate(IReadOnlyList<QuotaObservation> observations, int recentStart, double rate,
        TimeSpan minimumDuration)
    {
        if (rate <= 0 || recentStart < 4) return false;

        var baseline = new List<double>();
        for (var i = 1; i < recentStart; i++)
        {
            var older = observations[i - 1];
            var newer = observations[i];
            var interval = newer.At - older.At;
            if (!Continuous(older, newer) || interval < minimumDuration ||
                older.Remaining <= newer.Remaining) continue;

            baseline.Add((older.Remaining!.Value - newer.Remaining!.Value) / interval.TotalHours);
        }

        if (baseline.Count < 3) return false;
        baseline.Sort();
        var middle = baseline.Count / 2;
        var median = baseline.Count % 2 == 0 ? (baseline[middle - 1] + baseline[middle]) / 2 : baseline[middle];
        return rate >= median * 2 && rate >= median + 1;
    }

    private static bool Usable(QuotaObservation point) => !point.IsGap && point.Remaining is >= 0 and <= 100;

    private static bool Continuous(QuotaObservation older, QuotaObservation newer) => Usable(older) && Usable(newer) &&
        !newer.IsReset && newer.At > older.At && newer.ResetAt == older.ResetAt;
}
