using System.Text.Json;

namespace Kesila.Codex;

[Flags]
public enum QuotaCoverage { None = 0, FiveHours = 1, Week = 2, Both = FiveHours | Week }

public sealed record Limit(double Remaining, DateTimeOffset? Reset);

public sealed record Quotas(Limit? FiveHours, Limit? Week)
{
    public static Quotas Empty { get; } = new(null, null);

    public static Quotas Read(JsonElement result)
    {
        var bucket = result.Field("rateLimitsByLimitId").Field("codex");
        if (bucket.ValueKind != JsonValueKind.Object) bucket = result.Field("rateLimits");
        return Empty.Apply(bucket, sparse: false, out _, out _);
    }

    public Quotas Merge(JsonElement bucket) => Merge(bucket, out _, out _);
    
    internal Quotas Merge(JsonElement bucket, out QuotaCoverage observed, out bool needsRead) =>
        Apply(bucket, sparse: true, out observed, out needsRead);

    private Quotas Apply(JsonElement bucket, bool sparse, out QuotaCoverage observed, out bool needsRead)
    {
        observed = QuotaCoverage.None;
        needsRead = false;
        var id = bucket.Field("limitId");
        if (id.ValueKind == JsonValueKind.String && !id.HasStringValue("codex")) return this;

        var fiveHours = FiveHours;
        var week = Week;
        foreach (var name in new[] { "primary", "secondary" })
        {
            var window = bucket.Field(name);
            var duration = window.Field("windowDurationMins");
            var used = window.Field("usedPercent");
            if (sparse && window.ValueKind == JsonValueKind.Object &&
                duration.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) needsRead = true;
            if (duration.ValueKind != JsonValueKind.Number || !duration.TryGetInt32(out var minutes) ||
                minutes is not (300 or 10080) || used.ValueKind != JsonValueKind.Number ||
                !used.TryGetDouble(out var percent) || percent is < 0 or > 100) continue;

            var previous = minutes == 300 ? fiveHours : week;
            var resetField = window.Field("resetsAt");
            DateTimeOffset? reset = sparse ? previous?.Reset : null;
            if (resetField.ValueKind == JsonValueKind.Number && resetField.TryGetInt64(out var unix) &&
                unix is > 0 and <= 253402300799)
                reset = DateTimeOffset.FromUnixTimeSeconds(unix);

            var limit = new Limit(100 - percent, reset);
            observed |= minutes == 300 ? QuotaCoverage.FiveHours : QuotaCoverage.Week;
            if (minutes == 300) fiveHours = limit;
            else week = limit;
        }

        return new(fiveHours, week);
    }
}

internal static class JsonFields
{
    public static JsonElement Field(this JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var field) ? field : default;

    // JsonDocument validates an escaped string's Unicode when the string is accessed.
    public static bool HasStringValue(this JsonElement value, string expected)
    {
        if (value.ValueKind != JsonValueKind.String) return false;
        try { return value.ValueEquals(expected); }
        catch (InvalidOperationException) { return false; }
    }
}
