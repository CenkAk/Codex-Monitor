using System.Diagnostics;
using System.Reflection;
using Kesila.Updates;
using Microsoft.UI.Dispatching;

namespace Kesila.Monitor;

internal sealed record UpdateView(string Message, VerifiedUpdate? Release = null, string? StagedPath = null,
    double? Progress = null, bool Busy = false, bool Downloading = false);

internal sealed class UpdateSession : IAsyncDisposable
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _queue;
    private readonly Dictionary<UpdateReleaseChannel, UpdateClient> _clients = [];
    private readonly Dictionary<UpdateReleaseChannel, UpdateFeed> _feeds;
    private readonly bool _demo;
    private DispatcherQueueTimer? _timer;
    private CancellationTokenSource? _cancel;
    private Task? _operation;
    private bool _disposed;

    public UpdateSession(SettingsService settings, DispatcherQueue queue, bool demo)
    {
        _settings = settings;
        _queue = queue;
        _demo = demo;
        _feeds = new() { [UpdateReleaseChannel.Stable] = Feed("Stable"), [UpdateReleaseChannel.Beta] = Feed("Beta") };
        View = new(InitialMessage());
        settings.Changed += OnSettingsChanged;
        Schedule();
    }

    public static string CurrentVersion { get; } = typeof(UpdateSession).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public UpdateView View { get; private set; }
    public bool IsDemo => _demo;
    public Uri? ManualDownload => CurrentFeed.ManualDownloadUri;
    public event Action? Changed;

    public Task CheckAsync(bool manual = true) => Run(async (channel, client, stop) =>
    {
        try
        {
            var result = await client.CheckAsync(CurrentVersion,
                channel == UpdateReleaseChannel.Beta ? UpdateChannel.Beta : UpdateChannel.Stable, stop);
            stop.ThrowIfCancellationRequested();
            var preferences = _settings.Current;
            var skipped = channel == UpdateReleaseChannel.Beta ? preferences.SkippedBetaRelease : preferences.SkippedStableRelease;
            Complete(result.Status switch
            {
                UpdateCheckStatus.ManualOnly => new(InitialMessage()),
                UpdateCheckStatus.UpToDate => new(Loc.T("This channel is up to date.")),
                UpdateCheckStatus.Available when !manual && result.Release?.Version == skipped => new(Loc.Format("Version {0} is skipped.", skipped)),
                UpdateCheckStatus.Available => new(Loc.Format("Version {0} is available.", result.Release!.Version), result.Release),
                _ => new(Loc.T("The update check returned an unexpected response."))
            });
        }
        finally
        {
            if (!_demo && !stop.IsCancellationRequested && _settings.Current.UpdateChannel == channel)
                Save(settings => settings with { LastUpdateCheckUtc = DateTimeOffset.UtcNow });
        }
    }, new(Loc.T("Checking for updates…"), Busy: true));

    public Task DownloadAsync()
    {
        if (View.Release is not { } release || View.Busy) return Task.CompletedTask;
        return Run(async (_, client, stop) =>
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Kesila", "CodexMonitor", "Updates", Guid.NewGuid().ToString("N"));
            var progress = new Progress<UpdateProgress>(value =>
            {
                if (_disposed || stop.IsCancellationRequested || !View.Downloading) return;
                var percent = Math.Floor(100d * value.BytesReceived / value.TotalBytes);
                if (percent != View.Progress) Complete(View with { Progress = percent });
            });
            string path;
            try
            {
                try { await Task.Run(() => LocalStorage.CleanOldUpdates()); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                { Diagnostics.Write("storage_cleanup_skipped", error.HResult); }
                path = await client.StageAsync(release, directory, progress, stop);
            }
            catch
            {
                try { Directory.Delete(directory); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                throw;
            }
            stop.ThrowIfCancellationRequested();
            Complete(new(Loc.T("The signed installer is ready."), release, path, 100));
        }, new(Loc.T("Downloading update…"), release, Progress: 0, Busy: true, Downloading: true));
    }

    public Task InstallAsync()
    {
        if (View is not { Release: { } release, StagedPath: { } path, Busy: false }) return Task.CompletedTask;
        return Run(async (_, client, stop) =>
        {
            using var verified = await client.OpenVerifiedStagedAsync(release, path, stop);
            stop.ThrowIfCancellationRequested();
            using var installer = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(path)!
            }) ?? throw new IOException("Setup did not start.");
            Complete(new(Loc.T("Setup started. Follow the installer to finish updating.")));
        }, View with { Message = Loc.T("Verifying the installer again…"), Busy = true });
    }

    public void Cancel() => _cancel?.Cancel();

    public void Postpone()
    {
        if (View.Busy || View.Release is null) return;
        var until = DateTimeOffset.UtcNow + CheckInterval;
        if (Save(settings => settings with { PostponeUpdatesUntilUtc = until }))
            Complete(new(Loc.Format("Update checks postponed until {0:g}.", until.ToLocalTime())));
    }

    public void Skip()
    {
        if (View.Busy || View.Release is not { } release) return;
        if (Save(settings => settings.UpdateChannel == UpdateReleaseChannel.Stable
            ? settings with { SkippedStableRelease = release.Version }
            : settings with { SkippedBetaRelease = release.Version }))
            Complete(new(Loc.Format("Version {0} is skipped for automatic checks.", release.Version)));
    }

    private Task Run(Func<UpdateReleaseChannel, UpdateClient, CancellationToken, Task> action, UpdateView initial)
    {
        if (_disposed || _demo || _operation is { IsCompleted: false }) return Task.CompletedTask;
        _timer?.Stop();
        var channel = _settings.Current.UpdateChannel;
        var cancel = _cancel = new();
        Complete(initial);
        return _operation = RunAsync();

        async Task RunAsync()
        {
            try
            {
                if (!_clients.TryGetValue(channel, out var client))
                    _clients.Add(channel, client = new(_feeds[channel]));
                await action(channel, client, cancel.Token);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                if (!_disposed && _settings.Current.UpdateChannel == channel)
                    Complete(new(Loc.T("The operation was canceled. You can retry."), initial.Release, initial.StagedPath));
            }
            catch (Exception error) when (error is IOException or HttpRequestException or TimeoutException or
                OperationCanceledException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException)
            {
                Diagnostics.Write("update_failed", error.HResult);
                if (!_disposed && !cancel.IsCancellationRequested)
                    Complete(new(Loc.T(error is UpdateVerificationException
                        ? "Update verification failed. Get a fresh copy from the release source."
                        : "The update operation could not finish. You can retry."), initial.Release,
                        error is UpdateVerificationException ? null : initial.StagedPath));
            }
            finally
            {
                _cancel = null;
                cancel.Dispose();
                Schedule();
            }
        }
    }

    private UpdateFeed CurrentFeed => _feeds[_settings.Current.UpdateChannel];
    private string InitialMessage() => Loc.T(_demo ? "Update checks are unavailable in demo mode."
        : CurrentFeed is not { TrustedPublicKeySpki: not null, ManifestUri: not null, SignatureUri: not null }
            ? "Manual downloads are available from your release source."
            : "Check this release channel for updates.");

    private void OnSettingsChanged(MonitorSettings before, MonitorSettings after)
    {
        if (before.UpdateChannel != after.UpdateChannel)
        {
            _cancel?.Cancel();
            Complete(new(InitialMessage()));
        }
        if (_cancel is null) Schedule();
    }

    private void Schedule()
    {
        _timer?.Stop();
        var preferences = _settings.Current;
        var feed = CurrentFeed;
        if (_disposed || _demo || !preferences.CheckForUpdatesAutomatically || feed.TrustedPublicKeySpki is null ||
            feed.ManifestUri is null || feed.SignatureUri is null) return;

        var due = (preferences.LastUpdateCheckUtc ?? DateTimeOffset.MinValue) + CheckInterval;
        if (preferences.PostponeUpdatesUntilUtc is { } postponed && postponed > due) due = postponed;
        var delay = due - DateTimeOffset.UtcNow;
        _timer ??= MakeTimer();
        _timer.Interval = delay <= TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) :
            delay > CheckInterval ? CheckInterval : delay;
        _timer.Start();
    }

    private DispatcherQueueTimer MakeTimer()
    {
        var timer = _queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += async (_, _) => await CheckAsync(manual: false);
        return timer;
    }

    private bool Save(Func<MonitorSettings, MonitorSettings> edit)
    {
        try { _settings.Update(edit); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.Security.SecurityException)
        {
            Diagnostics.Write("update_settings_write_failed", error.HResult);
            return false;
        }
    }

    private void Complete(UpdateView view)
    {
        View = view;
        Changed?.Invoke();
    }

    private static UpdateFeed Feed(string channel)
    {
        var metadata = typeof(UpdateSession).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(item => item.Key.StartsWith("KesilaUpdates.", StringComparison.Ordinal))
            .ToDictionary(item => item.Key[14..], item => item.Value, StringComparer.Ordinal);
        Uri? Https(string name) => Uri.TryCreate(metadata.GetValueOrDefault(name), UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri : null;
        byte[]? key = null;
        if (metadata.GetValueOrDefault("PublicKey") is { Length: > 0 } encoded)
        {
            try { key = Convert.FromBase64String(encoded); }
            catch (FormatException) { Diagnostics.Write("update_key_invalid"); }
        }
        return new(Https(channel + "Manifest"), Https(channel + "Signature"), Https("ManualDownload"), key);
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        _timer?.Stop();
        if (_cancel is { } cancel) await cancel.CancelAsync();
        if (_operation is not null) await _operation;
        foreach (var client in _clients.Values) client.Dispose();
    }
}
