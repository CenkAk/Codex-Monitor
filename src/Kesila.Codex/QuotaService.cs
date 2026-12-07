using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Kesila.Codex;

public enum ConnectionStatus { Connecting, Connected, MissingCli, Unavailable, Demo, Disabled, Failed }

public enum ConnectionIssue
{
    None, ExecutableMissing, StartFailed, TimedOut, HandshakeRejected, QuotaRequestRejected, QuotaUnavailable, Disconnected
}

public sealed record QuotaState(Quotas Quotas, ConnectionStatus Status, DateTimeOffset? Updated,
    QuotaCoverage Coverage = QuotaCoverage.Both, string? Source = null)
{
    public ConnectionIssue Issue { get; init; }
}

public sealed class QuotaService(Action<QuotaState> publish, Action<string> log, Func<IEnumerable<CodexCandidate>>? discovery = null,
    bool traceReconciliation = false, Func<TimeSpan>? reconcileInterval = null)
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ChildExitTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DefaultReconcileInterval = TimeSpan.FromMinutes(2);
    private static readonly string ClientVersion = Assembly.GetEntryAssembly()
        ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";
    private readonly Channel<bool> _refresh = Channel.CreateBounded<bool>(1);
    private QuotaState _state = new(Quotas.Empty, ConnectionStatus.Connecting, null);

    private int _sourceRevision;

    private TimeSpan ReconcileInterval() => TimeSpan.FromTicks(Math.Clamp(
        (reconcileInterval?.Invoke() ?? DefaultReconcileInterval).Ticks,
        TimeSpan.TicksPerMinute, 3 * TimeSpan.TicksPerMinute));

    public void Refresh() => _refresh.Writer.TryWrite(true);

    public void Reconnect()
    {
        Interlocked.Increment(ref _sourceRevision);
        Refresh();
    }

    public async Task RunAsync(CancellationToken stop)
    {
        var delay = TimeSpan.FromSeconds(5);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var revision = Volatile.Read(ref _sourceRevision);
                await ConnectAsync(revision, () => delay = TimeSpan.FromSeconds(5), stop).ConfigureAwait(false);
                if (revision != Volatile.Read(ref _sourceRevision)) continue;

                using var retry = CancellationTokenSource.CreateLinkedTokenSource(stop);
                retry.CancelAfter(delay);
                try { await _refresh.Reader.ReadAsync(retry.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
                delay = TimeSpan.FromSeconds(Math.Min(120, delay.TotalSeconds * 2));
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e) when (stop.IsCancellationRequested && e is IOException or InvalidOperationException) { }
    }

    private async Task ConnectAsync(int revision, Action connected, CancellationToken stop)
    {
        var found = false;
        foreach (var candidate in discovery?.Invoke() ?? CodexExecutable.Find())
        {
            stop.ThrowIfCancellationRequested();
            found = true;
            try
            {
                await RunSessionAsync(candidate, revision, connected, stop).ConfigureAwait(false);
                return;
            }
            catch (Win32Exception) when (!stop.IsCancellationRequested)
            {
                log("codex_candidate_start_failed");
            }
            catch (Exception e) when (!stop.IsCancellationRequested &&
                e is IOException or TimeoutException or InvalidOperationException)
            {
                var (code, issue) = e switch
                {
                    TimeoutException => ("codex_timeout", ConnectionIssue.TimedOut),
                    RpcRejectedException rejected => ("codex_request_rejected", rejected.Issue),
                    NoQuotaException => ("codex_windows_unavailable", ConnectionIssue.QuotaUnavailable),
                    _ => ("codex_disconnected", ConnectionIssue.Disconnected)
                };
                Report(ConnectionStatus.Unavailable, code, issue);
                return;
            }
        }

        if (found) Report(ConnectionStatus.Unavailable, "codex_start_failed", ConnectionIssue.StartFailed);
        else Report(ConnectionStatus.MissingCli, "codex_cli_missing", ConnectionIssue.ExecutableMissing);
    }

    private async Task RunSessionAsync(CodexCandidate candidate, int revision, Action connected, CancellationToken stop)
    {
        var info = new ProcessStartInfo(candidate.Path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        info.ArgumentList.Add("app-server");
        using var process = Process.Start(info) ?? throw new InvalidOperationException();
        var source = candidate.Source is "selected" or "environment" or "desktop_package" or "desktop_install" or
            "app_paths" or "running_desktop" or "path" or "npm" ? candidate.Source : null;
        log("codex_source_" + (source ?? "unknown"));
        using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);
        // Cancel this drain at session teardown even if another process still holds the pipe.
        var drain = process.StandardError.BaseStream.CopyToAsync(Stream.Null, session.Token);
        try
        {
            await RunProtocolAsync(process, source, revision, connected, session.Token).ConfigureAwait(false);
        }
        finally
        {
            await session.CancelAsync().ConfigureAwait(false);
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(ChildExitTimeout).ConfigureAwait(false);
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or
                TimeoutException or OperationCanceledException) { }
            try { await drain.WaitAsync(ChildExitTimeout).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException) { }
        }
    }

    private async Task RunProtocolAsync(Process process, string? source, int revision, Action connected, CancellationToken stop)
    {
        var input = process.StandardInput;
        using var output = new StreamReader(process.StandardOutput.BaseStream, new UTF8Encoding(false, true),
            detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var lines = new ProtocolLineReader(output);
        var nextLine = lines.ReadAsync(stop);
        var nextId = 0;
        var hasBaseline = false;
        var reconcileSoon = false;
        var lastRead = DateTimeOffset.MinValue;

        async Task SendAsync(object message)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(RequestTimeout);
            try { await input.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new TimeoutException(); }
        }

        async Task<JsonElement> ReceiveAsync()
        {
            var line = await nextLine.ConfigureAwait(false) ?? throw new EndOfStreamException();
            nextLine = lines.ReadAsync(stop);
            try
            {
                using var document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 32 });
                return HasUniqueEnvelope(document.RootElement) ? document.RootElement.Clone() : default;
            }
            // Reading an escaped property name may fail after the JSON document was parsed.
            catch (Exception error) when (error is JsonException or InvalidOperationException) { return default; }
        }

        void Notification(JsonElement message)
        {
            var method = message.Field("method");
            if (message.Field("id").ValueKind != JsonValueKind.Undefined ||
                !method.HasStringValue("account/rateLimits/updated")) return;
            var bucket = message.Field("params").Field("rateLimits");
            if (!hasBaseline || bucket.ValueKind != JsonValueKind.Object) return;

            var merged = _state.Quotas.Merge(bucket, out var observed, out var needsRead);
            if (observed != QuotaCoverage.None)
            {
                if (merged != _state.Quotas) log("codex_notification_changed");
                Publish(merged, observed, source);
            }
            if (needsRead && DateTimeOffset.UtcNow - lastRead >= TimeSpan.FromSeconds(15)) reconcileSoon = true;
        }

        async Task<JsonElement> RequestAsync(string method, object? parameters = null)
        {
            var id = ++nextId;
            if (parameters is null) await SendAsync(new { id, method }).ConfigureAwait(false);
            else await SendAsync(new { id, method, @params = parameters }).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(RequestTimeout);
            try
            {
                while (true)
                {
                    var message = await ReceiveAsync().WaitAsync(timeout.Token).ConfigureAwait(false);
                    var responseId = message.Field("id");
                    if (message.Field("method").ValueKind == JsonValueKind.Undefined &&
                        responseId.ValueKind == JsonValueKind.Number && responseId.TryGetInt32(out var current) && current == id)
                    {
                        var result = message.Field("result");
                        var error = message.Field("error");
                        if (error.ValueKind != JsonValueKind.Undefined && result.ValueKind != JsonValueKind.Undefined)
                            continue;
                        if (error.ValueKind != JsonValueKind.Undefined)
                            throw new RpcRejectedException(method == "account/rateLimits/read"
                                ? ConnectionIssue.QuotaRequestRejected : ConnectionIssue.HandshakeRejected);
                        if (result.ValueKind != JsonValueKind.Undefined) return result;
                    }
                    Notification(message);
                }
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new TimeoutException(); }
        }

        async Task ReadSnapshotAsync()
        {
            lastRead = DateTimeOffset.UtcNow;
            reconcileSoon = false;
            var quotas = Quotas.Read(await RequestAsync("account/rateLimits/read").ConfigureAwait(false));
            if (quotas == Quotas.Empty) throw new NoQuotaException();
            if (!hasBaseline) log("codex_connected");
            else if (quotas != _state.Quotas) log("codex_reconciliation_changed");
            if (traceReconciliation) log("codex_reconciliation_completed");
            hasBaseline = true;
            connected();
            Publish(quotas, QuotaCoverage.Both, source);
        }

        await RequestAsync("initialize", new
        {
            clientInfo = new { name = "kesila_codex_monitor", title = "Kesila Codex Monitor", version = ClientVersion }
        }).ConfigureAwait(false);
        await SendAsync(new { method = "initialized" }).ConfigureAwait(false);
        await ReadSnapshotAsync().ConfigureAwait(false);

        var refresh = _refresh.Reader.ReadAsync(stop).AsTask();
        while (!stop.IsCancellationRequested)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
            try
            {
                var tick = Task.Delay(ReconcileInterval(), wait.Token);
                do
                {
                    await Task.WhenAny(nextLine, tick, refresh).ConfigureAwait(false);
                    stop.ThrowIfCancellationRequested();
                    if (revision != Volatile.Read(ref _sourceRevision)) return;
                    if (nextLine.IsCompleted) Notification(await ReceiveAsync().ConfigureAwait(false));
                } while (!refresh.IsCompletedSuccessfully && !tick.IsCompletedSuccessfully && !reconcileSoon);
            }
            finally
            {
                wait.Cancel();
            }

            if (refresh.IsCompletedSuccessfully) refresh = _refresh.Reader.ReadAsync(stop).AsTask();
            await ReadSnapshotAsync().ConfigureAwait(false);
        }
    }

    private static bool HasUniqueEnvelope(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object) return false;
        var seen = 0;
        foreach (var property in message.EnumerateObject())
        {
            var field = property.Name switch
            {
                "id" => 1, "method" => 2, "params" => 4, "result" => 8, "error" => 16, _ => 0
            };
            if ((seen & field) != 0) return false;
            seen |= field;
        }
        return true;
    }

    private void Publish(Quotas quotas, QuotaCoverage observed, string? source)
    {
        _state = new(quotas, ConnectionStatus.Connected, DateTimeOffset.UtcNow, observed, source);
        publish(_state);
    }

    private void Report(ConnectionStatus status, string code, ConnectionIssue issue)
    {
        log(code);
        _state = _state with { Status = status, Coverage = QuotaCoverage.None, Issue = issue };
        publish(_state);
    }

    private sealed class RpcRejectedException(ConnectionIssue issue) : IOException
    {
        public ConnectionIssue Issue { get; } = issue;
    }
    private sealed class NoQuotaException : IOException;
}
