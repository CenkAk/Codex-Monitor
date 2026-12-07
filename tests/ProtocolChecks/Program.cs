using System.Text.Json;
using Kesila.Codex;

static JsonElement Json(string input)
{
    using var doc = JsonDocument.Parse(input);
    return doc.RootElement.Clone();
}

static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}

if (args is ["app-server"])
{
    await FakeServerAsync();
    return;
}

var first = Quotas.Read(Json("""
    {"rateLimits":{"limitId":"other","primary":{"windowDurationMins":300,"usedPercent":100}},
     "rateLimitsByLimitId":{"codex":{"primary":{"windowDurationMins":10080,"usedPercent":52,"resetsAt":1800000000},
     "secondary":{"windowDurationMins":300,"usedPercent":14.5,"resetsAt":1790000000}}}}
    """));
Check(first.FiveHours?.Remaining == 85.5 && first.Week?.Remaining == 48, "Duration and bucket selection");
Check(first.Week?.Reset?.ToUnixTimeSeconds() == 1800000000, "Unix seconds");
var update = first.Merge(Json("""
    {"limitId":"codex","primary":{"windowDurationMins":300,"usedPercent":20,"resetsAt":null},"secondary":null}
    """));
Check(update.FiveHours?.Remaining == 80 && update.FiveHours.Reset == first.FiveHours!.Reset && update.Week == first.Week,
    "Sparse notification preserves other windows and reset");
Check(update.Merge(Json("""{"limitId":"other","primary":{"windowDurationMins":300,"usedPercent":1}}""")) == update,
    "Unrelated bucket update");
Check(update.Merge(Json("""{"limitId":"\uDEAD","primary":{"windowDurationMins":300,"usedPercent":1}}""")) == update,
    "A malformed quota bucket identifier does not replace a valid state");
Check(Quotas.Read(Json("""{"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":101},"secondary":{"windowDurationMins":60,"usedPercent":5}}}""")) == Quotas.Empty, "Invalid or unsupported window");
Check(Quotas.Read(Json("""{"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":0,"resetsAt":9999999999999}}}"""))
    .FiveHours is { Remaining: 100, Reset: null }, "Out-of-range reset");
CheckUsageEstimates();
await CheckSessionAsync();
await CheckConnectionIssuesAsync();
await CheckReconnectAsync();
await CheckSourceChangeAsync();
await ProviderChecks.RunAsync();
if (args.Contains("--live"))
{
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
    var received = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new QuotaService(s => { if (s.Status == ConnectionStatus.Connected) received.TrySetResult(s); }, (_) => { });
    var running = service.RunAsync(stop.Token);
    try
    {
        var state = await received.Task.WaitAsync(stop.Token);
        Check(state.Quotas.FiveHours?.Reset != null && state.Quotas.Week?.Reset != null, "Both live windows and reset times");
        Console.WriteLine($"Live read: 5H {state.Quotas.FiveHours!.Remaining:0.#}%, 7D {state.Quotas.Week!.Remaining:0.#}%.");
    }
    finally
    {
        await stop.CancelAsync();
        await running;
    }
}
Console.WriteLine("Quota parsing and App Server session checks passed.");

static async Task CheckSessionAsync()
{
    var original = Environment.GetEnvironmentVariable("CODEX_MONITOR_CLI");
    Environment.SetEnvironmentVariable("CODEX_MONITOR_CLI", Environment.ProcessPath);
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var initial = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var pushed = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var reconciled = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var failed = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var intervalRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var newIntervalRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    long intervalTicks = 0;
    var service = new QuotaService(state =>
    {
        if (state.Status == ConnectionStatus.Connected && state.Quotas.FiveHours?.Remaining == 70) initial.TrySetResult(state);
        if (state.Status == ConnectionStatus.Connected && state.Quotas.FiveHours?.Remaining == 61)
        {
            if (state.Coverage == QuotaCoverage.Both) reconciled.TrySetResult(state);
            else pushed.TrySetResult(state);
        }
        if (state.Status == ConnectionStatus.Unavailable) failed.TrySetResult(state);
    }, _ => { }, reconcileInterval: () =>
    {
        var ticks = Volatile.Read(ref intervalTicks);
        if (ticks == 0) intervalRead.TrySetResult();
        else newIntervalRead.TrySetResult();
        return TimeSpan.FromTicks(ticks);
    });
    var running = service.RunAsync(stop.Token);
    try
    {
        var baseline = await initial.Task.WaitAsync(stop.Token);
        var update = await pushed.Task.WaitAsync(stop.Token);
        Check(baseline.Source == "environment" && update.Source == baseline.Source &&
            update.Coverage == QuotaCoverage.FiveHours && update.Quotas.Week == baseline.Quotas.Week &&
            update.Quotas.FiveHours?.Reset == baseline.Quotas.FiveHours?.Reset,
            "Live notification merge");
        await intervalRead.Task.WaitAsync(stop.Token);
        await Task.Delay(250, stop.Token);
        Check(!reconciled.Task.IsCompleted, "a too-short interval cannot trigger an immediate reconciliation");
        Volatile.Write(ref intervalTicks, TimeSpan.FromSeconds(95).Ticks);
        service.Refresh();
        var latest = await reconciled.Task.WaitAsync(stop.Token);
        await newIntervalRead.Task.WaitAsync(stop.Token);
        service.Refresh();
        var stale = await failed.Task.WaitAsync(stop.Token);
        Check(stale.Quotas == latest.Quotas && stale.Updated == latest.Updated && stale.Source == latest.Source &&
            CodexProvider.Map(stale).Issue == ConnectionIssue.QuotaRequestRejected && latest.Issue == ConnectionIssue.None,
            "Rejected read retains stale snapshot and safe source");
    }
    finally
    {
        await stop.CancelAsync();
        await running;
        Environment.SetEnvironmentVariable("CODEX_MONITOR_CLI", original);
    }
}

static async Task FakeServerAsync()
{
    async Task<JsonElement> Request(string method)
    {
        var request = Json(await Console.In.ReadLineAsync() ?? "{}");
        Check(request.GetProperty("method").GetString() == method, $"Expected {method}");
        return request;
    }

    var initialize = await Request("initialize");
    var client = initialize.GetProperty("params").GetProperty("clientInfo");
    var fixtureVersion = typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().Single().InformationalVersion.Split('+')[0];
    Check(client.GetProperty("name").GetString() == "kesila_codex_monitor" && client.GetProperty("version").GetString() == fixtureVersion,
        "Monitor client identity and version");
    var fixture = Environment.GetEnvironmentVariable("KESILA_PROTOCOL_FIXTURE_MODE");
    if (fixture == "handshake-rejected")
    {
        Console.WriteLine(JsonSerializer.Serialize(new { id = initialize.GetProperty("id"), error = new { code = -32000 } }));
        return;
    }
    if (fixture == "oversized-frame")
    {
        await Console.Out.WriteLineAsync(new string(' ', 1024 * 1024 + 1));
    }
    if (fixture == "invalid-encoding")
    {
        using var output = Console.OpenStandardOutput();
        await output.WriteAsync(new byte[] { 0xff, 0x0a });
    }
    var id = initialize.GetProperty("id").GetInt32();
    Console.WriteLine("not-json");
    Console.WriteLine("""{"\uDEAD":null}""");
    Console.WriteLine(JsonSerializer.Serialize(new { id, result = new { }, error = new { } }));
    Console.WriteLine($$"""{"id":{{id}},"id":{{id}},"error":{ } }""");
    Console.WriteLine(JsonSerializer.Serialize(new { id = initialize.GetProperty("id"), result = new { } }));
    await Request("initialized");
    var read = await Request("account/rateLimits/read");
    if (fixture == "no-quotas")
    {
        Console.WriteLine(JsonSerializer.Serialize(new { id = read.GetProperty("id"), result = new { } }));
        return;
    }
    var result = Json("""
        {"rateLimits":{"limitId":"codex","primary":{"windowDurationMins":300,"usedPercent":30,"resetsAt":1790000000},
        "secondary":{"windowDurationMins":10080,"usedPercent":60,"resetsAt":1800000000}}}
        """);
    Console.WriteLine(JsonSerializer.Serialize(new { id = read.GetProperty("id"), result }));
    Console.WriteLine("""{"method":"\uDEAD"}""");
    Console.WriteLine("""{"method":"account/rateLimits/updated","params":{"rateLimits":{"limitId":"\uDEAD","primary":{"windowDurationMins":300,"usedPercent":1}}}}""");
    Console.WriteLine("""{"method":"account/rateLimits/updated","params":{"rateLimits":{"limitId":"codex","primary":{"windowDurationMins":300,"usedPercent":39}}}}""");
    var refresh = await Request("account/rateLimits/read");
    var updated = Json("""
        {"rateLimits":{"limitId":"codex","primary":{"windowDurationMins":300,"usedPercent":39,"resetsAt":1790000000},
        "secondary":{"windowDurationMins":10080,"usedPercent":60,"resetsAt":1800000000}}}
        """);
    Console.WriteLine(JsonSerializer.Serialize(new { id = refresh.GetProperty("id"), result = updated }));
    var rejected = await Request("account/rateLimits/read");
    Console.WriteLine(JsonSerializer.Serialize(new { id = rejected.GetProperty("id"), error = new { code = -32000, message = "test error" } }));
    await Console.In.ReadLineAsync();
}

static async Task CheckConnectionIssuesAsync()
{
    const string variable = "KESILA_PROTOCOL_FIXTURE_MODE";
    var original = Environment.GetEnvironmentVariable(variable);
    try
    {
        foreach (var (fixture, expected) in new[]
        {
            ("handshake-rejected", ConnectionIssue.HandshakeRejected),
            ("no-quotas", ConnectionIssue.QuotaUnavailable),
            ("oversized-frame", ConnectionIssue.Disconnected),
            ("invalid-encoding", ConnectionIssue.Disconnected)
        })
        {
            Environment.SetEnvironmentVariable(variable, fixture);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var unavailable = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
            var service = new QuotaService(state => unavailable.TrySetResult(state), _ => { },
                () => [new(Environment.ProcessPath!, "environment")]);
            var running = service.RunAsync(stop.Token);
            try
            {
                var state = await unavailable.Task.WaitAsync(stop.Token);
                Check(state.Status == ConnectionStatus.Unavailable && state.Issue == expected && state.Quotas == Quotas.Empty,
                    $"Protocol fixture {fixture} reports only its sanitized state");
            }
            finally
            {
                await stop.CancelAsync();
                await running;
            }
        }
    }
    finally { Environment.SetEnvironmentVariable(variable, original); }
}

static async Task CheckReconnectAsync()
{
    var available = 0;
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
    var missing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var connected = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new QuotaService(state =>
    {
        if (state.Status == ConnectionStatus.MissingCli) missing.TrySetResult();
        if (state.Status == ConnectionStatus.Connected) connected.TrySetResult(state);
    }, code => Check(!code.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase), "Source logs exclude paths"),
        () => Volatile.Read(ref available) == 0 ? [] : [new(Environment.ProcessPath!, Environment.ProcessPath!)]);
    var running = service.RunAsync(stop.Token);
    try
    {
        await missing.Task.WaitAsync(stop.Token);
        Volatile.Write(ref available, 1);
        var state = await connected.Task.WaitAsync(stop.Token);
        Check(state.Source is null, "A custom discovery source cannot expose an executable path");
    }
    finally
    {
        await stop.CancelAsync();
        await running;
    }
}
static async Task CheckSourceChangeAsync()
{
    var source = "path";
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var switched = new TaskCompletionSource<QuotaState>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new QuotaService(state =>
    {
        if (state is { Status: ConnectionStatus.Connected, Source: "path" }) first.TrySetResult();
        if (state is { Status: ConnectionStatus.Connected, Source: "selected" }) switched.TrySetResult(state);
    }, _ => { }, () => [new(Environment.ProcessPath!, Volatile.Read(ref source))]);
    var running = service.RunAsync(stop.Token);
    try
    {
        await first.Task.WaitAsync(stop.Token);
        Volatile.Write(ref source, "selected");
        service.Reconnect();
        await switched.Task.WaitAsync(stop.Token);
    }
    finally
    {
        await stop.CancelAsync();
        await running;
    }
}
static void CheckUsageEstimates()
{
    var now = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    var reset = now.AddHours(3);
    var history = new[]
    {
        new QuotaObservation(now.AddMinutes(-40), 53, reset),
        new QuotaObservation(now.AddMinutes(-20), 39, reset),
        new QuotaObservation(now, 25, reset)
    };
    var estimate = UsageAnalyzer.Analyze(QuotaWindow.FiveHours, history, now, stale: false);
    Check(estimate.Change == -28 && estimate.RecentRate == 42 &&
        estimate.Exhaustion is { TotalMinutes: > 35 and < 37 }, "Forecast from continuous, known-window observations");
    Check(UsageAnalyzer.Analyze(QuotaWindow.FiveHours, history, now, stale: true).Exhaustion is null,
        "Stale snapshots suppress forecasts");
    Check(UsageAnalyzer.Analyze(QuotaWindow.FiveHours, history[..2], now, stale: false).RecentRate is null,
        "An old or sparse recent series cannot produce a rate");

    var split = new[] { history[0], new QuotaObservation(now.AddMinutes(-30), null, null, IsGap: true), history[1], history[2] };
    Check(UsageAnalyzer.Analyze(QuotaWindow.FiveHours, split, now, false).Exhaustion is null,
        "Forecast cannot bridge a missing interval");
    var rollover = new[] { history[0], history[1], new QuotaObservation(now, 95, reset.AddHours(4), IsReset: true) };
    Check(UsageAnalyzer.Analyze(QuotaWindow.FiveHours, rollover, now, false).Change is null,
        "Quota change does not cross a reset");
    var late = history.Select(point => point with { ResetAt = now.AddMinutes(10) }).ToArray();
    Check(UsageAnalyzer.Analyze(QuotaWindow.FiveHours, late, now, false).Exhaustion is null,
        "Projected exhaustion after the official reset is not displayed");

    var earlier = Enumerable.Range(0, 7).Select(i => new QuotaObservation(now.AddMinutes(-160 + 15 * i), 90 - i, reset));
    var unusual = UsageAnalyzer.Analyze(QuotaWindow.FiveHours, [.. earlier, .. history], now, false);
    Check(unusual.HighRate, "A much faster sustained rate is identified against earlier valid observations");
    Check(!estimate.HighRate, "Recent consumption alone is insufficient to classify a rate as unusual");
}
