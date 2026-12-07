using System.Collections.Concurrent;
using Kesila.Codex;
using Kesila.Providers;

internal static class ProviderChecks
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);

    public static async Task RunAsync()
    {
        await FailureIsolationAsync();
        await GenerationIsolationAsync();
        await ControlLifetimeAsync();
        Console.WriteLine("Provider host checks passed.");
    }

    private static async Task ControlLifetimeAsync()
    {
        using var allowFactory = new ManualResetEventSlim();
        using var allowReconnect = new ManualResetEventSlim();
        var reconnectEntered = NewSignal<bool>();
        var reported = NewSignal<ProviderSnapshot>();
        var refreshes = 0;
        var first = new FakeProvider("controlled", refresh: () => Interlocked.Increment(ref refreshes), reconnect: () =>
        {
            reconnectEntered.TrySetResult(true);
            Check(allowReconnect.Wait(Deadline), "Test did not release the reconnect command.");
        });
        var replacement = new FakeProvider("controlled");
        var created = 0;
        var host = new ProviderHost([Register("controlled", () =>
        {
            if (Interlocked.Increment(ref created) > 1) return replacement;
            Check(allowFactory.Wait(Deadline), "Test did not release the provider factory.");
            return first;
        })], (snapshot, _) =>
        {
            if (snapshot.Source == "owned") reported.TrySetResult(snapshot);
        }, _ => { });

        try
        {
            host.SetEnabled(["controlled"]);
            host.Request("controlled");
            host.Request("controlled", reconnect: true);
            host.Request("controlled");
            allowFactory.Set();
            await reconnectEntered.Task.WaitAsync(Deadline);
            Check(Volatile.Read(ref refreshes) == 0, "An early reconnect supersedes pending refreshes.");

            var limits = new Dictionary<string, Limit?> { ["window"] = new(26, null) };
            string[] coverage = ["window"];
            first.Emit(new("controlled", ConnectionStatus.Connected, DateTimeOffset.UtcNow, limits, coverage, "owned"));
            limits["window"] = new(4, null);
            coverage[0] = "wrong";
            var snapshot = await reported.Task.WaitAsync(Deadline);
            Check(snapshot.Limit("window")?.Remaining == 26 && snapshot.CoveredWindows.SequenceEqual(["window"]),
                "Published snapshots are owned by the host and cannot be changed by an adapter.");

            host.SetEnabled([]);
            await first.Exited.Task.WaitAsync(Deadline);
            host.SetEnabled(["controlled"]);
            await Task.WhenAny(replacement.Started.Task, Task.Delay(150));
            Check(Volatile.Read(ref created) == 1, "A retiring command cannot overlap a replacement worker.");
            allowReconnect.Set();
            await replacement.Started.Task.WaitAsync(Deadline);
        }
        finally
        {
            allowFactory.Set();
            allowReconnect.Set();
            await host.DisposeAsync().AsTask().WaitAsync(Deadline);
        }
    }

    private static async Task FailureIsolationAsync()
    {
        const string sensitive = "private fixture exception";
        var healthy = new FakeProvider("healthy");
        var recovered = new FakeProvider("failing");
        var logs = new ConcurrentQueue<string>();
        var failure = NewSignal<long>();
        var recovery = NewSignal<long>();
        var healthyGeneration = NewSignal<long>();
        var healthyUpdate = NewSignal<long>();
        var failingFactories = 0;
        var disabledFactories = 0;
        ProviderHost? receiver = null;
        await using var host = new ProviderHost(
        [
            Register("healthy", () => healthy),
            Register("failing", () => Interlocked.Increment(ref failingFactories) == 1
                ? throw new InvalidOperationException(sensitive) : recovered),
            Register("disabled", () =>
            {
                Interlocked.Increment(ref disabledFactories);
                throw new InvalidOperationException("Disabled factory ran.");
            })
        ], (snapshot, generation) =>
        {
            if (snapshot is { ProviderId: "healthy", Status: ConnectionStatus.Connected })
            {
                healthyGeneration.TrySetResult(generation);
                if (snapshot.Source == "after-failure") healthyUpdate.TrySetResult(generation);
            }
            if (snapshot is { ProviderId: "failing", Status: ConnectionStatus.Connected })
                recovery.TrySetResult(generation);
            if (snapshot is { ProviderId: "failing", Status: ConnectionStatus.Failed } && failure.TrySetResult(generation))
                receiver!.Request("failing", reconnect: true);
        }, logs.Enqueue);
        receiver = host;

        host.SetEnabled(["healthy", "failing"]);
        var first = await failure.Task.WaitAsync(Deadline);
        var unaffected = await healthyGeneration.Task.WaitAsync(Deadline);
        var replacement = await recovery.Task.WaitAsync(Deadline);
        Check(first != replacement && !host.IsCurrent("failing", first) && host.IsCurrent("failing", replacement),
            "A reconnect from terminal failure starts and publishes a new generation.");
        Check(host.IsCurrent("healthy", unaffected) && !healthy.Stopped.Task.IsCompleted,
            "A failed provider does not interrupt the healthy provider.");
        healthy.Emit("healthy", "after-failure");
        Check(await healthyUpdate.Task.WaitAsync(Deadline) == unaffected,
            "The healthy provider continues publishing on the same generation after a peer fails.");
        Check(Volatile.Read(ref failingFactories) == 2 && Volatile.Read(ref disabledFactories) == 0,
            "Only enabled factories run, and a failed provider is replaced once.");
        Check(!logs.IsEmpty && logs.All(code => !code.Contains(sensitive, StringComparison.Ordinal)),
            "Failure diagnostics do not forward provider exceptions.");
    }

    private static async Task GenerationIsolationAsync()
    {
        var oldWorker = new FakeProvider("rotating", holdExit: true);
        var newWorker = new FakeProvider("rotating", holdExit: true);
        var publications = new ConcurrentQueue<(ProviderSnapshot Snapshot, long Generation)>();
        var starts = 0;
        var host = new ProviderHost([Register("rotating", () =>
        {
            if (Interlocked.Increment(ref starts) == 1) return oldWorker;
            Check(oldWorker.Exited.Task.IsCompleted, "A replacement factory waits until the prior provider exits.");
            return newWorker;
        })], (snapshot, generation) => publications.Enqueue((snapshot, generation)), _ => { });

        try
        {
            host.SetEnabled(["rotating"]);
            await oldWorker.Started.Task.WaitAsync(Deadline);
            var oldGeneration = publications.Last().Generation;
            Check(host.IsCurrent("rotating", oldGeneration), "The original generation is current.");
            oldWorker.Emit("other", "mismatched");
            Check(!publications.Any(item => item.Snapshot.Source == "mismatched"),
                "A running provider cannot publish a snapshot with another provider ID.");

            host.SetEnabled([]);
            await oldWorker.Stopped.Task.WaitAsync(Deadline);
            Check(!host.IsCurrent("rotating", oldGeneration), "Disable immediately retires the generation.");
            host.SetEnabled(["rotating"]);
            var newGeneration = publications.Last().Generation;
            Check(newGeneration != oldGeneration && host.IsCurrent("rotating", newGeneration),
                "Re-enable reserves a distinct generation.");
            oldWorker.Emit("rotating", "retired");
            Check(!publications.Any(item => item.Snapshot.Source == "retired"),
                "An old provider cannot publish into an active replacement generation.");

            await Task.WhenAny(newWorker.Started.Task, Task.Delay(TimeSpan.FromMilliseconds(150)));
            Check(Volatile.Read(ref starts) == 1, "Re-enable does not start a replacement while old work is stopping.");
            oldWorker.Release();
            await newWorker.Started.Task.WaitAsync(Deadline);
            Check(publications.Last() is { Snapshot.Status: ConnectionStatus.Connected } latest && latest.Generation == newGeneration,
                "The replacement reports only through its own generation.");

            var disposal = host.DisposeAsync().AsTask();
            await newWorker.Stopped.Task.WaitAsync(Deadline);
            Check(!disposal.IsCompleted && !host.IsCurrent("rotating", newGeneration),
                "Disposal retires workers immediately and waits for cleanup.");
            newWorker.Emit("rotating", "disposing");
            Check(!publications.Any(item => item.Snapshot.Source == "disposing"),
                "A disposing provider cannot publish queued snapshots.");
            newWorker.Release();
            await disposal.WaitAsync(Deadline);
            Check(newWorker.Exited.Task.IsCompleted, "Dispose completes after the provider exits.");
        }
        finally
        {
            oldWorker.Release();
            newWorker.Release();
            await host.DisposeAsync().AsTask().WaitAsync(Deadline);
        }
    }

    private static ProviderRegistration Register(string id, Func<IQuotaProvider> create) =>
        new(new(id, id, [], ProviderCapabilities.Refresh | ProviderCapabilities.Reconnect), create);

    private static TaskCompletionSource<T> NewSignal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }

    private sealed class FakeProvider(string id, bool holdExit = false, Action? refresh = null, Action? reconnect = null) : IQuotaProvider
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Exited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Action<ProviderSnapshot>? _publish;

        public async Task RunAsync(Action<ProviderSnapshot> publish, CancellationToken stop)
        {
            _publish = publish;
            publish(ProviderSnapshot.Empty(id, ConnectionStatus.Connected));
            Started.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                Stopped.TrySetResult();
                if (holdExit) await _release.Task;
            }
            finally { Exited.TrySetResult(); }
        }

        public void Emit(string id, string marker) =>
            Emit(ProviderSnapshot.Empty(id, ConnectionStatus.Connected) with { Source = marker });

        public void Emit(ProviderSnapshot snapshot) => _publish!(snapshot);

        public void Release() => _release.TrySetResult();
        public void Refresh() => refresh?.Invoke();
        public void Reconnect() => reconnect?.Invoke();
    }
}
