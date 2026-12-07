using System.Threading.Channels;
using Kesila.Codex;
using Kesila.Providers;

namespace Kesila.Monitor;

internal sealed class UsageSession : IAsyncDisposable
{
    private readonly Channel<Action> _work = Channel.CreateUnbounded<Action>(new()
    {
        SingleReader = true, AllowSynchronousContinuations = false
    });
    private readonly Task _worker;
    private readonly string _path;
    private HistoryStore? _store;
    private bool _reportedFailure;
    private int _retentionDays;

    public UsageSession(string path, int retentionDays)
    {
        _path = path;
        _retentionDays = retentionDays;
        _worker = DrainAsync();
    }

    private HistoryStore Store => _store ??= new HistoryStore(_path);

    public void Record(ProviderDescriptor provider, ProviderSnapshot state, HistoryOptions options, Action<IReadOnlyList<QuotaAlert>> notify)
    {
        _work.Writer.TryWrite(() =>
        {
            var now = DateTimeOffset.UtcNow;
            var live = state.Status == ConnectionStatus.Connected && state.Updated is { } observedAt &&
                observedAt <= now && now - observedAt < HistoryStore.MaxObservationGap;
            var samples = provider.Windows.Where(window => !live || state.CoveredWindows.Contains(window.Id))
                .Select(window => new HistorySample(new(provider.Id, window.Id, window.Duration),
                    live ? state.Limit(window.Id) : null)).ToArray();
            var alerts = Store.ObserveWindows(samples, options with { RetentionDays = _retentionDays },
                live ? state.Updated!.Value : now, now);
            if (alerts.Count != 0) notify(alerts);
        });
    }

    public void SetRetention(int days) => _work.Writer.TryWrite(() =>
    {
        _retentionDays = days;
        Store.Prune(days, DateTimeOffset.UtcNow);
    });

    public Task<HistoryView?> ReadAsync(HistoryWindow window, TimeSpan range, bool stale) =>
        RunAsync(store => store.Read(window, range, DateTimeOffset.UtcNow, stale));

    public Task<IReadOnlyList<HistoryExportRow>?> ExportAsync(string? providerId) => RunAsync(store => store.Export(providerId));

    public async Task<bool> ClearAsync() => await RunAsync<object>(store =>
    {
        store.ClearHistory();
        return new object();
    }).ConfigureAwait(false) is not null;

    private Task<T?> RunAsync<T>(Func<HistoryStore, T> action) where T : class
    {
        var result = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_work.Writer.TryWrite(() =>
        {
            try
            {
                result.TrySetResult(action(Store));
            }
            catch (Exception e) when (Recoverable(e))
            {
                result.TrySetResult(null);
                throw;
            }
        })) result.TrySetResult(null);
        return result.Task;
    }

    private async Task DrainAsync()
    {
        await foreach (var action in _work.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                action();
                _reportedFailure = false;
            }
            catch (Exception e) when (Recoverable(e))
            {
                if (!_reportedFailure) Diagnostics.Write("history_unavailable", e.HResult);
                _reportedFailure = true;
            }
        }
        _store?.Dispose();
    }

    private static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException
        or System.Security.SecurityException or DllNotFoundException or EntryPointNotFoundException;

    public async ValueTask DisposeAsync()
    {
        _work.Writer.TryComplete();
        await _worker.ConfigureAwait(false);
    }

    public static HistoryView Demo(HistoryWindow window, TimeSpan range, DateTimeOffset now, Limit? limit)
    {
        var length = window.Duration;
        var points = new List<QuotaObservation>();
        if (limit?.Reset is { } reset)
        {
            var through = reset;
            while (through > now - range)
            {
                var start = through - length;
                var last = through == reset ? now : through - TimeSpan.FromMinutes(1);
                var lastValue = through == reset ? limit.Remaining : 19;
                for (var index = 0; index <= 5; index++)
                {
                    var elapsed = last - start;
                    var at = start + elapsed * (index / 5d);
                    if (at >= now - range)
                        points.Add(new(at, 100 - (100 - lastValue) * index / 5, through, IsReset: index == 0));
                }
                through = start;
            }
        }
        points.Sort((left, right) => left.At.CompareTo(right.At));
        return new(QuotaWindow.Custom, range, now, points, UsageAnalyzer.Analyze(length, points, now, false), false)
            { ProviderKey = window.ProviderKey, WindowKey = window.WindowKey, WindowDuration = length };
    }
}
