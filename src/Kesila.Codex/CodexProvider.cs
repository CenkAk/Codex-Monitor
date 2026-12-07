using Kesila.Providers;

namespace Kesila.Codex;

public sealed class CodexProvider(Action<string> log, Func<IEnumerable<CodexCandidate>>? discovery = null,
    bool traceReconciliation = false, Func<TimeSpan>? reconcileInterval = null) : IQuotaProvider
{
    public const string Id = "codex";
    public static readonly ProviderDescriptor Descriptor = new(Id, "Codex", Array.AsReadOnly<ProviderWindow>(
        [new("5h", "5-hour limit", "5H", TimeSpan.FromHours(5)), new("7d", "Weekly limit", "7D", TimeSpan.FromDays(7))]),
        ProviderCapabilities.Refresh | ProviderCapabilities.Reconnect | ProviderCapabilities.PushUpdates |
        ProviderCapabilities.ExecutableSelection);

    private QuotaService? _service;

    public async Task RunAsync(Action<ProviderSnapshot> publish, CancellationToken stop)
    {
        var service = new QuotaService(state => publish(Map(state)), log, discovery, traceReconciliation, reconcileInterval);
        Volatile.Write(ref _service, service);
        try { await service.RunAsync(stop).ConfigureAwait(false); }
        finally { Volatile.Write(ref _service, null); }
    }

    public void Refresh() => Volatile.Read(ref _service)?.Refresh();
    public void Reconnect() => Volatile.Read(ref _service)?.Reconnect();

    public static ProviderSnapshot Map(QuotaState state) => new(Id, state.Status, state.Updated,
        new Dictionary<string, Limit?> { ["5h"] = state.Quotas.FiveHours, ["7d"] = state.Quotas.Week },
        state.Coverage switch
        {
            QuotaCoverage.FiveHours => ["5h"], QuotaCoverage.Week => ["7d"],
            QuotaCoverage.Both => ["5h", "7d"], _ => []
        }, state.Source) { Issue = state.Issue };
}
