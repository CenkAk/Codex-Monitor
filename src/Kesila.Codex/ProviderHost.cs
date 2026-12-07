using System.Collections.ObjectModel;
using System.Threading.Channels;
using Kesila.Codex;

namespace Kesila.Providers;

public sealed class ProviderHost(IEnumerable<ProviderRegistration> registrations,
    Action<ProviderSnapshot, long> publish, Action<string> log) : IAsyncDisposable
{
    private readonly Dictionary<string, ProviderRegistration> _registrations =
        registrations.ToDictionary(registration => registration.Descriptor.Id, StringComparer.Ordinal);
    private readonly Dictionary<string, Run> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task> _stopping = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private long _generation;
    private bool _disposed;

    public void SetEnabled(IEnumerable<string> ids)
    {
        lock (_gate)
        {
            if (_disposed) return;
            var enabled = ids.ToHashSet(StringComparer.Ordinal);
            foreach (var id in _active.Keys.Where(id => !enabled.Contains(id)).ToArray()) Retire(id);
            foreach (var id in enabled)
                if (!_active.ContainsKey(id) && _registrations.TryGetValue(id, out var definition)) Start(definition);
        }
    }

    public bool IsCurrent(string id, long generation)
    {
        lock (_gate) return _active.TryGetValue(id, out var run) && run.Generation == generation;
    }

    public void Request(string id, bool reconnect = false)
    {
        lock (_gate)
        {
            if (!_active.TryGetValue(id, out var run)) return;
            var capability = reconnect ? ProviderCapabilities.Reconnect : ProviderCapabilities.Refresh;
            var registration = _registrations[id];
            if (!registration.Descriptor.Capabilities.HasFlag(capability)) return;
            if (reconnect && (run.Failed || run.Work.IsCompleted))
            {
                Retire(id);
                Start(registration);
                return;
            }

            if (reconnect) Interlocked.Exchange(ref run.PendingRequest, (int)RequestKind.Reconnect);
            else Interlocked.CompareExchange(ref run.PendingRequest, (int)RequestKind.Refresh, (int)RequestKind.None);
            run.Requests.Writer.TryWrite(true);
        }
    }

    private void Start(ProviderRegistration registration)
    {
        var id = registration.Descriptor.Id;
        var run = new Run(++_generation, ProviderSnapshot.Empty(id, ConnectionStatus.Connecting));
        _active.Add(id, run);
        var previous = _stopping.GetValueOrDefault(id, Task.CompletedTask);
        run.Work = Task.Run(async () =>
        {
            try
            {
                await previous.ConfigureAwait(false);
                run.Stop.Token.ThrowIfCancellationRequested();
                var provider = registration.Create();
                run.Stop.Token.ThrowIfCancellationRequested();
                using var requestStop = CancellationTokenSource.CreateLinkedTokenSource(run.Stop.Token);
                var providerTask = provider.RunAsync(snapshot => Report(id, run, snapshot), run.Stop.Token);
                var requests = HandleRequestsAsync(id, run, provider, requestStop.Token);
                try { await providerTask.ConfigureAwait(false); }
                finally
                {
                    await requestStop.CancelAsync().ConfigureAwait(false);
                    await requests.ConfigureAwait(false);
                }
                if (!run.Stop.IsCancellationRequested) ReportFailure(id, run);
            }
            catch (OperationCanceledException) when (run.Stop.IsCancellationRequested) { }
            catch (Exception) { ReportFailure(id, run); }
        });
        Report(id, run, run.Last);
    }

    private async Task HandleRequestsAsync(string id, Run run, IQuotaProvider provider, CancellationToken stop)
    {
        try
        {
            await foreach (var _ in run.Requests.Reader.ReadAllAsync(stop).ConfigureAwait(false))
            {
                if (!IsCurrent(id, run.Generation)) return;
                var pending = (RequestKind)Interlocked.Exchange(ref run.PendingRequest, (int)RequestKind.None);
                try
                {
                    if (pending == RequestKind.Reconnect) provider.Reconnect();
                    else if (pending == RequestKind.Refresh) provider.Refresh();
                }
                catch (Exception) { ReportFailure(id, run); }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    private void Report(string id, Run run, ProviderSnapshot state)
    {
        lock (_gate)
        {
            if (!_active.TryGetValue(id, out var active) || !ReferenceEquals(active, run) || state.ProviderId != id) return;
            run.Last = state with
            {
                Windows = new ReadOnlyDictionary<string, Limit?>(new Dictionary<string, Limit?>(state.Windows, StringComparer.Ordinal)),
                CoveredWindows = Array.AsReadOnly(state.CoveredWindows.ToArray())
            };
            if (state.Status == ConnectionStatus.Connected) run.Failed = false;
            publish(run.Last, run.Generation);
        }
    }

    private void ReportFailure(string id, Run run)
    {
        lock (_gate)
        {
            if (!_active.TryGetValue(id, out var active) || !ReferenceEquals(active, run)) return;
            run.Failed = true;
            log("provider_failed");
            Report(id, run, run.Last with { Status = ConnectionStatus.Failed, CoveredWindows = [] });
        }
    }

    private void Retire(string id)
    {
        var run = _active[id];
        _active.Remove(id);
        _stopping[id] = StopAsync(run);
    }

    private static async Task StopAsync(Run run)
    {
        try { await run.Stop.CancelAsync().ConfigureAwait(false); }
        catch (AggregateException) { }
        try { await run.Work.ConfigureAwait(false); }
        finally { run.Stop.Dispose(); }
    }

    public async ValueTask DisposeAsync()
    {
        Task[] stopping;
        lock (_gate)
        {
            _disposed = true;
            foreach (var id in _active.Keys.ToArray()) Retire(id);
            stopping = _stopping.Values.ToArray();
        }
        await Task.WhenAll(stopping).ConfigureAwait(false);
    }

    private sealed class Run(long generation, ProviderSnapshot snapshot)
    {
        public long Generation { get; } = generation;
        public CancellationTokenSource Stop { get; } = new();
        public Task Work { get; set; } = Task.CompletedTask;
        public Channel<bool> Requests { get; } = Channel.CreateBounded<bool>(1);
        public int PendingRequest;
        public ProviderSnapshot Last { get; set; } = snapshot;
        public bool Failed { get; set; }
    }

    private enum RequestKind { None, Refresh, Reconnect }
}
