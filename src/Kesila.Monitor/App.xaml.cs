using System.Diagnostics;
using System.Runtime.InteropServices;
using Kesila.Codex;
using Kesila.Providers;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using Windows.Graphics;
using WinRT.Interop;

namespace Kesila.Monitor;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private CancellationTokenSource? _maintenanceStop;
    private Task? _maintenanceLoop;
    private UpdateSession? _updates;
    private Window? _detailsWindow;
    private DetailsView? _details;
    private TrayIcon? _tray;
    private DispatcherQueueTimer? _countdown;
    private DispatcherQueueTimer? _retry;
    private DispatcherQueueTimer? _trayOpen;
    private DispatcherQueueTimer? _resize;
    private WindowGeometry.Rect _trayAnchor;
    private WindowGeometry.Rect _detailsAnchor;
    private ProviderDescriptor[] Catalog { get; set; } = [CodexProvider.Descriptor];
    private readonly Dictionary<string, ProviderSnapshot> _snapshots = new(StringComparer.Ordinal);
    private ProviderHost? _providers;
    private string? _flyoutProviderId;
    private bool _overview;
    private bool _demo;
    private UsageSession? _history;
    private int? _monitor;
    private SettingsService _settings = null!;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboarding;
    private FlyoutAcrylic? _onboardingAcrylic;
    private TaskbarWidgets? _widgets;
    private FlyoutAcrylic? _detailsAcrylic, _settingsAcrylic;
    private readonly Windows.UI.ViewManagement.UISettings _systemAppearance = new();
    private readonly Windows.UI.ViewManagement.AccessibilitySettings _accessibility = new();
    private bool _watchingColors, _watchingContrast;
    private bool _trayOnly;
    private bool _quitting;
    private bool _detailsOpen;
    private bool _analyticsExpanded;
    private int _analyticsRequest;
    private bool _opening;
    private bool _picking;
    private int _flyoutRevision;
    private bool _rebuilding;
    private ProviderDisplay _taskbarState = new(CodexProvider.Descriptor,
        ProviderSnapshot.Empty(CodexProvider.Id, ConnectionStatus.Connecting));

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstance = new Mutex(true, Maintenance.InstanceMutex, out var first);
        if (!first) { _singleInstance.Dispose(); Exit(); return; }

        var options = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var monitor = options.FirstOrDefault(option => option.StartsWith("--monitor=", StringComparison.Ordinal));
        if (monitor is not null && int.TryParse(monitor.AsSpan(10), out var ordinal)) _monitor = Math.Max(0, ordinal);
        _trayOnly = options.Contains("--tray-only");
        _demo = options.Contains("--demo");

        try
        {
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "Satoshi-Variable.ttf")))
            {
                var font = new FontFamily("ms-appx:///Assets/Fonts/Satoshi-Variable.ttf#Satoshi Variable");
                Resources["ContentControlThemeFontFamily"] = font;
                var textStyle = new Style(typeof(TextBlock));
                textStyle.Setters.Add(new Setter(TextBlock.FontFamilyProperty, font));
                Resources[typeof(TextBlock)] = textStyle;
            }

            _settings = _demo ? new SettingsService(new DemoSettingsStorage(), Environment.ProcessPath) : new SettingsService();
            Loc.Select(_settings.Current.Language);
            if (_demo && options.Contains("--turkish")) Loc.Select("tr");
#if PROVIDER_UI_TEST
            if (_demo)
            {
                Catalog = [CodexProvider.Descriptor, ProviderUiFixture.Descriptor];
                _settings.Update(settings => settings with { EnabledProviderIds = Catalog.Select(provider => provider.Id).ToArray() });
                _snapshots.Add(ProviderUiFixture.Descriptor.Id, ProviderUiFixture.Snapshot());
            }
#endif
            _settings.Changed += SettingsChanged;
            CreateDetails();
            var dispatcher = _detailsWindow!.DispatcherQueue;
            _updates = new(_settings, dispatcher, _demo);
            _widgets = new TaskbarWidgets(dispatcher, ToggleDetails, () => ScheduleRetry(TimeSpan.FromSeconds(1)));
            try { _systemAppearance.ColorValuesChanged += SystemColorsChanged; _watchingColors = true; }
            catch (COMException e) { Diagnostics.Write("system_color_events_unavailable", e.HResult); }
            catch (Exception e) when (e.HResult == unchecked((int)0x80070490))
            { Diagnostics.Write("system_color_events_unavailable", e.HResult); }
            try { _accessibility.HighContrastChanged += HighContrastChanged; _watchingContrast = true; }
            catch (COMException e) { Diagnostics.Write("contrast_events_unavailable", e.HResult); }
            catch (Exception e) when (e.HResult == unchecked((int)0x80070490))
            { Diagnostics.Write("contrast_events_unavailable", e.HResult); }
            _countdown = dispatcher.CreateTimer();
            _countdown.Interval = TimeSpan.FromSeconds(1);
            _countdown.Tick += (_, _) => _details?.UpdateCountdown();
            _retry = dispatcher.CreateTimer();
            _retry.IsRepeating = false;
            _retry.Tick += (_, _) => RebuildWidget();

            // Explorer dismisses its icon overflow menu after sending the activation callback.
            _trayOpen = dispatcher.CreateTimer();
            _trayOpen.Interval = TimeSpan.FromMilliseconds(120);
            _trayOpen.IsRepeating = false;
            _trayOpen.Tick += (_, _) => { if (!_detailsOpen) ToggleDetails(_trayAnchor); };
            var hwnd = WindowNative.GetWindowHandle(_detailsWindow);
            _tray = new(hwnd, RequestTrayDetails, OnShellRestarted, OnDisplaysChanged, QueueAppearanceUpdate);
            if (!_tray.IsRegistered) ScheduleRetry(TimeSpan.FromSeconds(5));
            Diagnostics.Write(_demo ? "demo_started" : "application_started");

            if (_demo)
            {
                var now = DateTimeOffset.UtcNow;
                _snapshots[CodexProvider.Id] = CodexProvider.Map(new(new(new(74, now.AddHours(2).AddMinutes(14)),
                    new(38, now.AddDays(3).AddHours(8))), ConnectionStatus.Demo, now));
            }
            else
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _history = new UsageSession(Path.Combine(local, "Kesila", "CodexMonitor", "quota-history.sqlite3"),
                    _settings.Current.RetentionDays);
                _providers = new((ProviderRegistration[])[new(CodexProvider.Descriptor, () => new CodexProvider(code => Diagnostics.Write(code),
                        () => CodexExecutable.Find(_settings.Current.Executable), options.Contains("--profile"),
                        () => TimeSpan.FromSeconds(_settings.Current.ReconcileSeconds)))],
                    (snapshot, generation) =>
                    {
                        if (snapshot.Status != ConnectionStatus.Connecting && _settings.Current.EnabledProviderIds.Contains(snapshot.ProviderId))
                        {
                            var descriptor = Catalog.First(item => item.Id == snapshot.ProviderId);
                            _history.Record(descriptor, snapshot, GetHistoryOptions(_settings.Current),
                                alerts => dispatcher.TryEnqueue(() =>
                                {
                                    if (_providers?.IsCurrent(snapshot.ProviderId, generation) == true) ShowAlerts(alerts);
                                }));
                        }
                        dispatcher.TryEnqueue(() => Receive(snapshot, generation));
                    },
                    code => Diagnostics.Write(code));
                _providers.SetEnabled(_settings.Current.EnabledProviderIds);
            }

            UpdateProviderViews();
            if (!_trayOnly) RebuildWidget();
            _maintenanceStop = new();
            _maintenanceLoop = Maintenance.ListenAsync(RequestMaintenance,
                () => dispatcher.TryEnqueue(Quit), _maintenanceStop.Token);

            if (options.Contains("--settings")) OpenSettings();
            else if (options.Contains("--details") || !_tray.IsRegistered && _widgets.Count == 0)
                ToggleDetails(WindowGeometry.CursorAnchor());
            else if (options.Contains("--onboarding") || (!_demo && _settings.Current.OnboardingPending))
                OpenOnboarding();
        }
        catch (Exception e)
        {
            Diagnostics.Write("application_start_failed", e.HResult);
            Exit();
        }
    }

    private Task<bool> RequestMaintenance()
    {
        var reply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_detailsWindow?.DispatcherQueue.TryEnqueue(() =>
            reply.TrySetResult(!_picking && !_quitting && _settingsWindow?.DialogOpen != true && _onboarding is null)) != true)
            reply.TrySetResult(false);
        return reply.Task;
    }

    private void CreateDetails()
    {
        _detailsWindow = new() { Title = "Kesila Codex Monitor" };
        _detailsWindow.AppWindow.IsShownInSwitchers = false;
        WindowGeometry.SetFlyoutChrome(WindowNative.GetWindowHandle(_detailsWindow));
        if (_detailsWindow.AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }
        _detailsWindow.Activated += OnDetailsActivated;
        _detailsWindow.AppWindow.Closing += OnDetailsClosing;
    }

    private void EnsureDetailsView(Window window)
    {
        if (_details is not null) return;
        _details = new();
        _details.Dismiss += HideDetails;
        _details.Refresh += () => _providers?.Request(FlyoutDisplay().Provider.Id);
        _details.Quit += Quit;
        _details.OpenSettings += OpenSettings;
        _details.AnalyticsToggled += SetAnalyticsExpanded;
        _details.AnalyticsRequested += RequestAnalytics;
        _details.ProviderSelected += SelectFlyoutProvider;
        ConfigureProviderMenu();
        RenderDetails();
        _details.ApplySettings(_settings.Current);
        window.Content = _details;
        try { window.SystemBackdrop = _detailsAcrylic = new FlyoutAcrylic(_settings.Current); }
        catch (COMException e) { _details.UseSolidSurface(); Diagnostics.Write("acrylic_unavailable", e.HResult); }
    }

    private async void ChooseExecutable()
    {
        if (_picking || _settingsWindow is null || _quitting) return;
        _picking = true;
        try
        {
            var picker = new FileOpenPicker(_settingsWindow.AppWindow.Id) { Title = "Choose the Codex executable" };
            picker.FileTypeFilter.Add(".exe");
            var result = await picker.PickSingleFileAsync();
            if (result is null || _quitting) return;
            if (!string.Equals(Path.GetFileName(result.Path), "codex.exe", StringComparison.OrdinalIgnoreCase) ||
                !CodexExecutable.CanUse(result.Path))
            {
                _settingsWindow?.ShowMessage("Select the codex.exe command-line executable");
                return;
            }
            SaveExecutable(result.Path);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            _settingsWindow?.ShowMessage("The executable picker could not open");
            Diagnostics.Write("codex_picker_failed", e.HResult);
        }
        finally { _picking = false; }
    }

    private void SaveExecutable(string? path)
    {
        try
        {
            var previous = _settings.Current.Executable;
            _settings.Update(value => value with { Executable = path });
            if (previous == path) _providers?.Request(CodexProvider.Id, reconnect: true);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException)
        {
            _settingsWindow?.ShowMessage("The executable preference could not be saved");
            Diagnostics.Write("codex_preference_write_failed", e.HResult);
        }
    }

    private static HistoryOptions GetHistoryOptions(MonitorSettings value) => new(value.RetentionDays,
        (value.ExhaustedAlert ? AlertOptions.Exhausted : AlertOptions.None) |
        (value.ResetAlert ? AlertOptions.Reset : AlertOptions.None), value.Thresholds);

    private void SettingsChanged(MonitorSettings previous, MonitorSettings current)
    {
        if (_quitting) return;
        var appearance = previous.Theme != current.Theme || previous.UseWindowsAccent != current.UseWindowsAccent ||
            previous.AccentArgb != current.AccentArgb || previous.AcrylicTintArgb != current.AcrylicTintArgb ||
            previous.AcrylicOpacity != current.AcrylicOpacity || previous.CustomizeAcrylic != current.CustomizeAcrylic ||
            previous.Animations != current.Animations;
        if (appearance) ApplyAppearance();
        if (previous.Mode != current.Mode || previous.ShowIcon != current.ShowIcon) _widgets?.ApplySettings(current);
        if (previous.Size != current.Size || previous.Placement != current.Placement)
        {
            DismissDetails(animate: false);
            _widgets?.Reset();
        }
        if (previous.Monitor != current.Monitor || previous.AllMonitors != current.AllMonitors) _monitor = null;
        if (previous.Size != current.Size || previous.Placement != current.Placement ||
            previous.Monitor != current.Monitor || previous.AllMonitors != current.AllMonitors) RebuildWidget();

        if (previous.RetentionDays != current.RetentionDays)
        {
            _history?.SetRetention(current.RetentionDays);
            if (_analyticsExpanded) _details?.RequestAnalytics();
        }
        if (!previous.EnabledProviderIds.SequenceEqual(current.EnabledProviderIds) ||
            previous.TaskbarProviderId != current.TaskbarProviderId)
        {
            _providers?.SetEnabled(current.EnabledProviderIds);
            foreach (var provider in Catalog.Where(provider => previous.EnabledProviderIds.Contains(provider.Id) &&
                         !current.EnabledProviderIds.Contains(provider.Id)))
            {
                if (!_demo) _snapshots.Remove(provider.Id);
                _history?.Record(provider, ProviderSnapshot.Empty(provider.Id, ConnectionStatus.Disabled),
                    GetHistoryOptions(current), _ => { });
            }
            if (_flyoutProviderId is { } id && !current.EnabledProviderIds.Contains(id)) _flyoutProviderId = null;
            if (EnabledProviders().Length < 2) _overview = false;
            UpdateProviderViews();
            ConfigureProviderMenu();
        }
        if (previous.Executable != current.Executable) _providers?.Request(CodexProvider.Id, reconnect: true);
        else if (previous.ReconcileSeconds != current.ReconcileSeconds) _providers?.Request(CodexProvider.Id);
    }

    private void ApplyAppearance()
    {
        if (_quitting) return;
        var options = _settings.Current;
        _details?.ApplySettings(options);
        _detailsAcrylic?.ApplySettings(options);
        _settingsWindow?.ApplyAppearance(options);
        _settingsAcrylic?.ApplySettings(options);
        _onboarding?.ApplyAppearance();
        _onboardingAcrylic?.ApplySettings(options);
        _widgets?.ApplySettings(options);
    }

    private void SystemColorsChanged(Windows.UI.ViewManagement.UISettings sender, object args) =>
        QueueAppearanceUpdate();

    private void HighContrastChanged(Windows.UI.ViewManagement.AccessibilitySettings sender, object args) =>
        QueueAppearanceUpdate();

    private void QueueAppearanceUpdate() =>
        _detailsWindow?.DispatcherQueue.TryEnqueue(ApplyAppearance);

    private void OpenSettings()
    {
        if (_quitting) return;
        DismissDetails(animate: false);
        if (_settingsWindow is not null) { _settingsWindow.Activate(); return; }

        var window = new SettingsWindow(_settings, Catalog, _updates!);
        _settingsWindow = window;
        window.PickExecutable += ChooseExecutable;
        window.AutomaticDiscovery += () => SaveExecutable(null);
        window.ReconnectRequested += id => _providers?.Request(id, reconnect: true);
        window.ExportRequested += ExportSettingsData;
        window.ClearHistory += ClearHistory;
        window.OnboardingRequested += OpenOnboarding;
        window.DiagnosticsRequested += CheckDiagnostics;
        window.SetDisplays(DisplayTaskbars.FindDisplays());
        foreach (var descriptor in Catalog) UpdateConnection(Display(descriptor));
        window.Closed += (_, _) =>
        {
            _settingsWindow = null;
            _settingsAcrylic = null;
        };
        window.Surface.RequestedTheme = AppearancePalette.Theme(_settings.Current);
        try { window.SystemBackdrop = _settingsAcrylic = new FlyoutAcrylic(_settings.Current); }
        catch (COMException e) { Diagnostics.Write("acrylic_unavailable", e.HResult); }

        var anchor = WindowGeometry.CursorAnchor();
        window.AppWindow.MoveAndResize(WindowGeometry.CenterOnWorkArea(anchor, 860, 660));
        window.Activate();
        WindowGeometry.SetForegroundWindow(WindowNative.GetWindowHandle(window));
    }

    private void OpenOnboarding()
    {
        if (_quitting) return;
        if (_onboarding is not null) { _onboarding.Activate(); return; }
        DismissDetails(animate: false);
        var window = new OnboardingWindow(_settings, () => Display(CodexProvider.Descriptor),
            () => DisplayTaskbars.FindTaskbars().Count, () => _providers?.Request(CodexProvider.Id));
        _onboarding = window;
        try { window.SystemBackdrop = _onboardingAcrylic = new FlyoutAcrylic(_settings.Current); }
        catch (COMException error) { Diagnostics.Write("acrylic_unavailable", error.HResult); }
        window.Closed += (_, _) =>
        {
            _onboarding = null;
            _onboardingAcrylic = null;
            if (_quitting || !_settings.Current.OnboardingPending) return;
            try { _settings.Update(s => s with { OnboardingPending = false }); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
                or System.Security.SecurityException) { Diagnostics.Write("preferences_write_failed", error.HResult); }
        };
        window.AppWindow.MoveAndResize(WindowGeometry.CenterOnWorkArea(WindowGeometry.CursorAnchor(), 700, 570));
        window.Activate();
        WindowGeometry.SetForegroundWindow(WindowNative.GetWindowHandle(window));
    }

    private DiagnosticTaskbars CheckTaskbars() => new(DisplayTaskbars.FindTaskbars().Count, _widgets?.ValidatedCount ?? 0,
        _tray?.IsRegistered == true, _trayOnly);

    private void CheckDiagnostics()
    {
        if (_settingsWindow is not { } window || _quitting) return;
        RebuildWidget();
        var state = Display(CodexProvider.Descriptor);
        _providers?.Request(CodexProvider.Id);
        var taskbars = CheckTaskbars();
        var placement = taskbars.TrayOnly ? Loc.T("Tray-only mode is enabled.")
            : taskbars.Hosted != 0 ? Loc.Format("Native widgets: {0}. Windows taskbars: {1}.", taskbars.Hosted, taskbars.Available)
            : taskbars.Available == 0 ? Loc.T("Windows taskbars are unavailable. Wait for Explorer to finish starting.")
            : Loc.T("The widget could not find room on a taskbar. Try Compact size or open the tray icon.");
        window.ShowMessage($"{QuotaText.Status(state)} {ConnectionAdvice(state)} {placement} " +
            Loc.T(taskbars.TrayRegistered ? "Notification area icon is available." : "Notification area icon is unavailable."));
    }

    private async void ExportSettingsData(string kind, string? providerId)
    {
        var window = _settingsWindow;
        if (window is null || _picking || _quitting) return;
        _picking = true;
        try
        {
            var diagnostics = kind == "diagnostics";
            if (!diagnostics && _history is null) { window.ShowMessage("History export is unavailable in demo mode"); return; }
            var csv = kind == "csv";
            var picker = new FileSavePicker(window.AppWindow.Id)
            {
                SuggestedFileName = diagnostics ? "kesila-diagnostics" : "kesila-quota-history"
            };
            picker.FileTypeChoices.Add(csv ? "CSV document" : "JSON document", [csv ? ".csv" : ".json"]);
            var picked = await picker.PickSaveFileAsync();
            if (picked is null || _quitting || _settingsWindow != window) return;

            string content;
            if (diagnostics)
            {
                var states = Catalog.Select(Display).ToArray();
                var reconcileSeconds = _settings.Current.ReconcileSeconds;
                var taskbars = CheckTaskbars();
                content = await Task.Run(() => Exports.DiagnosticsReport(states, ConnectionSource, reconcileSeconds, taskbars));
            }
            else
            {
                var history = await _history!.ExportAsync(providerId);
                if (history is null) { window.ShowMessage("Local quota history is unavailable"); return; }
                content = await Task.Run(() => Exports.History(history, csv));
            }

            await Exports.WriteAsync(picked.Path, content);
            if (_settingsWindow == window) window.ShowMessage(diagnostics ? "Diagnostics exported" : "History exported");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or InvalidOperationException)
        {
            if (_settingsWindow == window) window.ShowMessage("The export could not be saved");
            Diagnostics.Write("export_failed", e.HResult);
        }
        finally { _picking = false; }
    }

    private async void ClearHistory()
    {
        var window = _settingsWindow;
        if (window is null || _quitting) return;
        if (_history is null) { window.ShowMessage("History is unavailable in demo mode"); return; }
        var cleared = await _history.ClearAsync();
        if (_settingsWindow != window || _quitting) return;
        window.ShowMessage(cleared ? "Local quota history cleared" : "Local quota history could not be cleared");
        if (_analyticsExpanded) _details?.RequestAnalytics();
    }

    private static string ConnectionSource(ProviderDisplay state) => state.Status == ConnectionStatus.Disabled
        ? "—" : state.Provider.Id != CodexProvider.Id ? "Provider-managed connection" : state.Source switch
    {
        "selected" => "Selected executable",
        "environment" => "Environment override",
        "desktop_package" => "Registered Codex Desktop package",
        "desktop_install" => "Codex Desktop installation",
        "running_desktop" => "Running Codex Desktop",
        "app_paths" => "Windows App Paths",
        "path" => "PATH",
        "npm" => "npm installation",
        _ => "Automatic discovery"
    };
    private void ShowAlerts(IReadOnlyList<QuotaAlert> alerts)
    {
        if (_quitting || _tray is null) return;
        var options = GetHistoryOptions(_settings.Current);
        var delivered = alerts.Where(alert => _settings.Current.EnabledProviderIds.Contains(alert.ProviderKey) &&
                (alert.Threshold is int threshold ? options.Thresholds!.Contains(threshold) : (options.Alerts & alert.Kind) != 0))
            .GroupBy(alert => (alert.ProviderKey, alert.WindowKey)).Select(crossings => crossings.Last());
        foreach (var group in delivered.GroupBy(alert => alert.ProviderKey))
        {
            var provider = Catalog.First(item => item.Id == group.Key);
            var messages = group.Select(alert =>
            {
                var window = provider.Id == CodexProvider.Id
                    ? alert.WindowKey == "5h" ? "5-hour quota" : "Weekly quota"
                    : provider.Windows.FirstOrDefault(item => item.Id == alert.WindowKey)?.Name ?? "Quota";
                window = Loc.T(window);
                var remaining = QuotaText.Percent(new Limit(alert.Remaining, null));
                return alert.Kind switch
                {
                    AlertOptions.Reset => Loc.Format("{0} reset · {1} remaining", window, remaining),
                    AlertOptions.Exhausted => Loc.Format("{0} exhausted", window),
                    _ => Loc.Format("{0} · {1} remaining", window, remaining)
                };
            });
            if (_tray.Notify(Loc.Format("{0} quota", provider.Name), string.Join("\n", messages)))
                Diagnostics.Write("quota_notification_dispatched");
        }
    }

    private void OnDetailsActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated && !_opening && !_picking && _details?.MenuOpen != true) HideDetails();
    }

    private void OnDetailsClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_quitting) return;
        args.Cancel = true;
        HideDetails();
    }

    private void RequestTrayDetails(WindowGeometry.Rect anchor)
    {
        _trayAnchor = anchor;
        _trayOpen!.Stop();
        _trayOpen.Start();
    }

    private void ToggleDetails(WindowGeometry.Rect anchor)
    {
        if (_quitting || _detailsWindow is null) return;
        if (_detailsOpen) { HideDetails(); return; }

        _opening = true;
        try
        {
            var details = _detailsWindow;
            EnsureDetailsView(details);
            _details!.SetAnalyticsVisible(false);
            _detailsAnchor = anchor;
            _flyoutRevision++;
            details.AppWindow.MoveAndResize(WindowGeometry.Place(anchor, WindowGeometry.ScaleFor(anchor), DetailsView.PanelWidth, DetailsView.PanelHeight));
            _detailsOpen = true;
            RenderDetails();
            details.Activate();
            WindowGeometry.SetFlyoutChrome(WindowNative.GetWindowHandle(details));
            WindowGeometry.SetForegroundWindow(WindowNative.GetWindowHandle(details));
            _details.OnShow();
            _countdown?.Start();
            Diagnostics.Write("details_opened");
        }
        finally { _opening = false; }
    }

    private void HideDetails() => DismissDetails(animate: true);

    private void DismissDetails(bool animate)
    {
        _resize?.Stop();
        if (!_detailsOpen)
        {
            if (!animate) _detailsWindow?.AppWindow.Hide();
            return;
        }
        _detailsOpen = false;
        _analyticsExpanded = false;
        _analyticsRequest++;
        _countdown?.Stop();
        var revision = ++_flyoutRevision;
        void HideWindow()
        {
            if (_flyoutRevision != revision) return;
            _detailsWindow?.AppWindow.Hide();
            _details?.SetAnalyticsVisible(false);
            Diagnostics.Write("details_closed");
        }

        if (animate && _details is not null) _details.OnDismiss(HideWindow);
        else HideWindow();
    }

    private void SetAnalyticsExpanded(bool expanded)
    {
        if (!_detailsOpen || _detailsWindow is null || _details is null || _analyticsExpanded == expanded) return;
        var window = _detailsWindow.AppWindow;
        var scale = WindowGeometry.ScaleFor(_detailsAnchor);
        var height = DetailsView.PanelHeight + (expanded ? DetailsView.AnalyticsExtraHeight : 0);
        var target = WindowGeometry.Place(_detailsAnchor, scale, DetailsView.PanelWidth, height);
        if (expanded && target.Height < (int)Math.Ceiling(height * scale))
        {
            _details.SetAnalyticsVisible(false);
            _details.ShowMessage("Usage history needs more vertical space");
            return;
        }

        _resize?.Stop();
        _analyticsExpanded = expanded;
        _analyticsRequest++;
        if (expanded) _details.SetAnalyticsVisible(true);
        void Finish()
        {
            window.MoveAndResize(target);
            if (!expanded) _details.SetAnalyticsVisible(false);
        }

        if (!_details.AnimationsEnabled)
        {
            Finish();
            return;
        }

        var from = new RectInt32(window.Position.X, window.Position.Y, window.Size.Width, window.Size.Height);
        var started = Stopwatch.GetTimestamp();
        var timer = _resize = _detailsWindow.DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(16);
        timer.Tick += (_, _) =>
        {
            var amount = Math.Clamp(Stopwatch.GetElapsedTime(started).TotalMilliseconds / 180, 0, 1);
            if (!_detailsOpen || !ReferenceEquals(_resize, timer))
            {
                timer.Stop();
                return;
            }
            if (amount >= 1)
            {
                timer.Stop();
                _resize = null;
                Finish();
                return;
            }
            var eased = 1 - Math.Pow(1 - amount, 3);
            window.MoveAndResize(new RectInt32(
                (int)Math.Round(from.X + (target.X - from.X) * eased),
                (int)Math.Round(from.Y + (target.Y - from.Y) * eased),
                target.Width, (int)Math.Round(from.Height + (target.Height - from.Height) * eased)));
        };
        timer.Start();
    }

    private async void RequestAnalytics(HistoryWindow window, TimeSpan range)
    {
        if (!_detailsOpen || !_analyticsExpanded || _details is null) return;
        var revision = ++_analyticsRequest;
        var view = FlyoutDisplay();
        var status = view.Status;
        var data = status == ConnectionStatus.Demo
            ? UsageSession.Demo(window, range, DateTimeOffset.UtcNow, view.Snapshot.Limit(window.WindowKey))
            : _history is null ? null : await _history.ReadAsync(window, range, status != ConnectionStatus.Connected);
        if (!_detailsOpen || !_analyticsExpanded || revision != _analyticsRequest) return;
        if (data is not null) _details.RenderAnalytics(data);
        else
        {
            _details.RenderAnalytics(new(QuotaWindow.Custom, range, DateTimeOffset.UtcNow, [], UsageInsights.Empty, true)
                { ProviderKey = window.ProviderKey, WindowKey = window.WindowKey });
            _details.ShowMessage("Local quota history is unavailable");
        }
    }

    private void Receive(ProviderSnapshot snapshot, long generation)
    {
        if (_quitting || _providers?.IsCurrent(snapshot.ProviderId, generation) != true) return;
        _snapshots[snapshot.ProviderId] = snapshot;
        UpdateProviderViews();
    }

    private ProviderDescriptor[] EnabledProviders() => Catalog.Where(provider =>
        _settings.Current.EnabledProviderIds.Contains(provider.Id)).ToArray();

    private ProviderDisplay Display(ProviderDescriptor provider)
    {
        var enabled = _settings.Current.EnabledProviderIds.Contains(provider.Id);
        return new(provider, enabled && _snapshots.TryGetValue(provider.Id, out var snapshot) ? snapshot :
            ProviderSnapshot.Empty(provider.Id, enabled ? ConnectionStatus.Connecting : ConnectionStatus.Disabled));
    }

    private ProviderDisplay FlyoutDisplay() => _flyoutProviderId is { } id &&
        Catalog.FirstOrDefault(item => item.Id == id) is { } provider ? Display(provider) : _taskbarState;

    private void ConfigureProviderMenu() => _details?.SetProviders(EnabledProviders(), FlyoutDisplay().Provider.Id, _overview);

    private void SelectFlyoutProvider(string? id)
    {
        if (_analyticsExpanded)
        {
            SetAnalyticsExpanded(false);
            _details?.SetAnalyticsVisible(false);
        }
        _flyoutProviderId = id;
        _overview = id is null;
        ConfigureProviderMenu();
        RenderDetails();
    }

    internal static string ConnectionAdvice(ProviderDisplay state) => Loc.T(state.Snapshot.Issue switch
    {
        ConnectionIssue.ExecutableMissing => "Install or open Codex Desktop, or select a Codex executable in Connection settings.",
        ConnectionIssue.QuotaRequestRejected => "Check that you are signed in to Codex Desktop, then reconnect.",
        ConnectionIssue.QuotaUnavailable => "Open Codex Desktop and check that this account has quota information, then reconnect.",
        ConnectionIssue.HandshakeRejected => "Update Codex Desktop or select a supported Codex CLI, then reconnect.",
        ConnectionIssue.TimedOut or ConnectionIssue.Disconnected => "Open Codex Desktop and check your connection, then reconnect.",
        ConnectionIssue.StartFailed => "Open Codex Desktop or select a working Codex executable, then reconnect.",
        _ => ""
    });

    private void UpdateConnection(ProviderDisplay state) => _settingsWindow?.SetConnection(state.Provider.Id,
        QuotaText.Status(state), ConnectionSource(state), state.Updated, ConnectionAdvice(state));

    private void RenderDetails()
    {
        if (_details is null) return;
        if (_overview) _details.RenderOverview(EnabledProviders().Select(Display).ToArray());
        else _details.Render(FlyoutDisplay());
    }

    private void UpdateProviderViews()
    {
        var enabled = EnabledProviders();
        var preferred = _settings.Current.TaskbarProviderId;
        var provider = enabled.FirstOrDefault(item => item.Id == preferred) ?? enabled.FirstOrDefault() ??
            Catalog.FirstOrDefault(item => item.Id == preferred) ?? CodexProvider.Descriptor;
        var previous = _taskbarState;
        var state = _taskbarState = Display(provider);
        foreach (var descriptor in Catalog) UpdateConnection(Display(descriptor));
        _onboarding?.RefreshStatus();
        if (state.Provider.Id != previous.Provider.Id || state.Limit(0) != previous.Limit(0) ||
            state.Limit(1) != previous.Limit(1) || state.Status != previous.Status || _tray is { IsRegistered: false })
        {
            _widgets?.Render(state);
            var quotas = string.Join(" · ", state.Provider.Windows.Take(2).Select(window =>
                $"{window.ShortName} {QuotaText.Percent(state.Limit(window))}"));
            _tray?.Update($"{state.Provider.Name} · {quotas}\n{QuotaText.Status(state)}");
        }
        if (_detailsOpen)
        {
            RenderDetails();
            if (_analyticsExpanded) _details?.RequestAnalytics();
        }
    }

    private void RebuildWidget()
    {
        if (_quitting || _rebuilding) return;
        _rebuilding = true;
        try
        {
            var trayReady = _tray is null || _tray.IsRegistered || _tray.Register();
            var widgetsReady = _trayOnly || _widgets is null || _widgets.Reconcile(_settings.Current, _monitor, _taskbarState);
            if (!trayReady || !widgetsReady) ScheduleRetry(TimeSpan.FromSeconds(5));
        }
        catch (Exception e)
        {
            Diagnostics.Write("widget_unavailable", e.HResult);
            ScheduleRetry(TimeSpan.FromSeconds(5));
        }
        finally { _rebuilding = false; }
    }

    private void OnShellRestarted()
    {
        Diagnostics.Write("explorer_taskbar_created");
        OnDisplaysChanged();
    }

    private void OnDisplaysChanged()
    {
        if (_quitting) return;
        _detailsWindow?.DispatcherQueue.TryEnqueue(() =>
        {
            if (_quitting) return;
            _settingsWindow?.SetDisplays(DisplayTaskbars.FindDisplays());
            _onboarding?.RefreshStatus();
            ScheduleRetry(TimeSpan.FromSeconds(1));
        });
    }

    private void ScheduleRetry(TimeSpan delay)
    {
        if (_retry is null || _quitting) return;
        _retry.Stop();
        _retry.Interval = delay;
        _retry.Start();
    }

    private sealed class DemoSettingsStorage : ISettingsStorage
    {
        public string? Preferences { get; private set; }
        public string? LegacyExecutable => null;
        public string? LegacyHistory => null;
        public string? StartupCommand { get; set; }
        public void SavePreferences(string document) => Preferences = document;
    }
    private async void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        DismissDetails(animate: false);
        _retry?.Stop();
        _trayOpen?.Stop();
        _tray?.Dispose();
        _settings.Changed -= SettingsChanged;
        if (_watchingColors) _systemAppearance.ColorValuesChanged -= SystemColorsChanged;
        if (_watchingContrast) _accessibility.HighContrastChanged -= HighContrastChanged;
        _settingsWindow?.Close();
        _onboarding?.Close();
        _widgets?.Dispose();
        if (_maintenanceStop is not null)
        {
            await _maintenanceStop.CancelAsync();
            try { if (_maintenanceLoop is not null) await _maintenanceLoop; }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Diagnostics.Write("maintenance_listener_failed", error.HResult); }
            _maintenanceStop.Dispose();
        }
        if (_updates is not null) await _updates.DisposeAsync();
        if (_providers is not null) await _providers.DisposeAsync();
        if (_history is not null) await _history.DisposeAsync();
        Diagnostics.Write("application_exited");
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        Exit();
    }
}
