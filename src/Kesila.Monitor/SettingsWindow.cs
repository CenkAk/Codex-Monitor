using System.Reflection;
using Kesila.Codex;
using Kesila.Providers;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Kesila.Monitor;

internal sealed class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly UpdateSession _updates;
    private readonly IReadOnlyList<ProviderDescriptor> _providers;
    private readonly Grid _surface = new();
    private readonly NavigationView _navigation = new()
    {
        IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
        IsSettingsVisible = false,
        IsPaneToggleButtonVisible = true,
        OpenPaneLength = 190,
        CompactModeThresholdWidth = 700,
        ExpandedModeThresholdWidth = 780,
        PaneDisplayMode = NavigationViewPaneDisplayMode.Auto
    };
    private readonly InfoBar _message = new() { IsClosable = true, Severity = InfoBarSeverity.Informational };
    private readonly SolidColorBrush _card = new();
    private readonly SolidColorBrush _outline = new();
    private readonly SolidColorBrush _secondary = new();
    private readonly SolidColorBrush _previewSurface = new();
    private readonly AccessibilitySettings _accessibility = new();
    private readonly UISettings _systemColors = new();
    private readonly List<Action<MonitorSettings>> _readers = [];
    private IReadOnlyList<(string Id, string Label)> _displays = [];
    private readonly Dictionary<string, (string Status, string Source, string Updated)> _connections = new(StringComparer.Ordinal);
    private string _connectionProviderId = MonitorSettings.DefaultProviderId;
    private string? _historyProviderId;
    private Action? _refreshConnection;
    private Action? _refreshUpdates;
    private Action<MonitorSettings>? _refreshDisplays;
    private bool _reading;
    private bool _confirming;
    private bool _cleaningStorage;

    public SettingsWindow(SettingsService settings, IReadOnlyList<ProviderDescriptor> providers, UpdateSession updates)
    {
        _settings = settings;
        _updates = updates;
        _providers = providers.ToArray();
        Title = Loc.T("Kesila Codex Monitor Settings");
        _surface.Language = Loc.Culture.Name;
        Branding.ApplyIcon(this);
        var pages = new (string Label, string Glyph, Func<StackPanel> Build)[]
        {
            ("General", "\uE713", GeneralPage),
            ("Appearance", "\uE790", AppearancePage),
            ("Taskbar", "\uECDC", TaskbarPage),
            ("Displays", "\uE7F4", DisplaysPage),
            ("History", "\uE81C", HistoryPage),
            ("Notifications", "\uEA8F", NotificationsPage),
            ("Connection", "\uE968", ConnectionPage),
            ("Updates", "\uE895", UpdatesPage),
            ("Storage", "\uEDA2", StoragePage),
            ("About", "\uE946", AboutPage)
        };
        foreach (var (label, glyph, build) in pages)
        {
            _navigation.MenuItems.Add(new NavigationViewItem
            {
                Content = Loc.T(label),
                Icon = Icon(glyph),
                Tag = build
            });
        }

        _surface.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _surface.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        _message.Margin = new Thickness(12, 8, 12, 4);
        Grid.SetRow(_navigation, 1);
        _surface.Children.Add(_message);
        _surface.Children.Add(_navigation);
        _surface.ActualThemeChanged += (_, _) => ApplyPalette();
        _surface.Loaded += (_, _) => ApplyPalette();
        Content = _surface;
        _navigation.SelectionChanged += (_, args) =>
        {
            if (args.SelectedItem is NavigationViewItem { Content: string heading, Tag: Func<StackPanel> build })
                ShowPage(heading, build);
        };
        _navigation.SelectedItem = _navigation.MenuItems[0];
        _settings.Changed += OnSettingsChanged;
        _updates.Changed += UpdateViewChanged;
        Closed += (_, _) =>
        {
            _settings.Changed -= OnSettingsChanged;
            _updates.Changed -= UpdateViewChanged;
        };
    }

    public FrameworkElement Surface => _surface;
    public bool DialogOpen => _confirming || _cleaningStorage;

    public void ApplyAppearance(MonitorSettings options)
    {
        _surface.RequestedTheme = AppearancePalette.Theme(options);
        ApplyPalette();
        ReadSettings(options);
    }
    public event Action? PickExecutable;
    public event Action<string>? ReconnectRequested;
    public event Action? AutomaticDiscovery;
    public event Action<string, string?>? ExportRequested;
    public event Action? ClearHistory;
    public event Action? OnboardingRequested;
    public event Action? DiagnosticsRequested;

    public void SetConnection(string providerId, string status, string source, DateTimeOffset? updated, string advice)
    {
        _connections[providerId] = (advice.Length == 0 ? status : $"{status}\n{advice}", Loc.T(source),
            updated?.ToLocalTime().ToString("g", Loc.Culture) ?? Loc.T("Awaiting an update"));
        if (providerId == _connectionProviderId) _refreshConnection?.Invoke();
    }

    public void SetDisplays(IReadOnlyList<(string Id, string Label)> displays)
    {
        if (_displays.SequenceEqual(displays)) return;
        _displays = displays.ToArray();
        if (_refreshDisplays is { } refresh) ReadSettings(_settings.Current, refresh);
    }

    public void ShowMessage(string text)
    {
        _message.Message = Loc.T(text);
        _message.IsOpen = true;
    }

    private void ShowPage(string heading, Func<StackPanel> build)
    {
        _readers.Clear();
        _refreshDisplays = null;
        _refreshConnection = null;
        _refreshUpdates = null;
        var title = new TextBlock
        {
            Text = heading,
            FontSize = 30,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var page = new StackPanel
        {
            Spacing = 20,
            Padding = new Thickness(24, 20, 24, 28),
            MaxWidth = 850,
            Children =
            {
                title,
                build()
            }
        };
        _navigation.Content = new ScrollViewer
        {
            Content = page,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        ReadSettings(_settings.Current);
    }

    private StackPanel GeneralPage()
    {
        var startup = Toggle("Start with Windows", s => s.StartWithWindows, (s, value) => s with { StartWithWindows = value });
        var language = Choice("Display language", s => s.Language, (s, value) => s with { Language = value },
            ("Use Windows language", "system"), ("English", "en"), ("Türkçe", "tr"));
        return Body(
            Row("Start with Windows", "Open the monitor when you sign in.", startup),
            Row("Display language", "Restart the monitor to apply a different language.", language),
            Row("Getting started", "Review the optional setup and your preferences.",
                Button("Open setup guide", () => OnboardingRequested?.Invoke())),
            Row("Restore defaults", "Reset all preferences.", ConfirmButton("Reset settings", "Reset settings?",
                "All monitor preferences will be restored to their defaults. Your usage history will be kept.",
                () => Commit(_settings.Reset))));
    }

    private StackPanel AppearancePage()
    {
        var theme = Choice("App theme", s => s.Theme, (s, value) => s with { Theme = value },
            ("Use Windows theme", AppTheme.System), ("Light", AppTheme.Light), ("Dark", AppTheme.Dark));
        var windowsAccent = Toggle("Use Windows accent color", s => s.UseWindowsAccent,
            (s, value) => s with { UseWindowsAccent = value });
        var accent = ColorButton("Accent color", s => s.AccentArgb, (s, value) => s with { AccentArgb = value },
            s => !s.UseWindowsAccent);
        var customize = Toggle("Customize Acrylic", s => s.CustomizeAcrylic,
            (s, value) => s with { CustomizeAcrylic = value });
        var tint = ColorButton("Acrylic tint", s => s.AcrylicTintArgb, (s, value) => s with { AcrylicTintArgb = value },
            s => s.CustomizeAcrylic);
        var opacity = OpacitySlider();
        var animations = Toggle("Animations", s => s.Animations, (s, value) => s with { Animations = value });
        return Body(
            Preview(),
            Section("Theme",
                Row("App theme", "Choose the theme for the monitor’s windows.", theme),
                Row("Use Windows accent color", null, windowsAccent),
                Row("Accent color", "Used for quota bars and highlights.", accent)),
            Section("Acrylic",
                Row("Customize Acrylic", "Adjust the tint and opacity of the window backdrop.", customize),
                Row("Acrylic tint", null, tint),
                Row("Acrylic opacity", null, opacity)),
            Row("Animations", "Use motion when opening the usage flyout.", animations));
    }

    private StackPanel TaskbarPage()
    {
        var placement = Choice("Placement", s => s.Placement, (s, value) => s with { Placement = value },
            ("Notification area only", WidgetPlacement.NotificationArea), ("Automatic", WidgetPlacement.Automatic),
            ("Far left", WidgetPlacement.LeftEdge), ("Before Start", WidgetPlacement.BeforeStart));
        var size = Choice("Size", s => s.Size, (s, value) => s with { Size = value },
            ("Compact", WidgetSize.Compact), ("Standard", WidgetSize.Standard), ("Expanded", WidgetSize.Expanded));
        var mode = Choice("Display mode", s => s.Mode, (s, value) => s with { Mode = value },
            ("Bars and percentages", WidgetMode.Combined), ("Bars only", WidgetMode.Bars),
            ("Percentages only", WidgetMode.Percentages));
        var iconLabel = _providers is [var only] && only.Id == CodexProvider.Id ? "Show Codex icon" : "Show provider icon";
        var icon = Toggle(iconLabel, s => s.ShowIcon, (s, value) => s with { ShowIcon = value });
        var provider = ProviderMenu("Taskbar provider");
        var providerRow = Row("Taskbar provider", "Choose the quotas shown on the taskbar.", provider);
        _readers.Add(settings =>
        {
            var enabled = settings.EnabledProviderIds;
            var available = _providers.Where(item => enabled.Contains(item.Id)).ToArray();
            providerRow.Visibility = available.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (available.Length <= 1) return;
            var selected = available.FirstOrDefault(item => item.Id == settings.TaskbarProviderId) ?? available[0];
            ReadProviderMenu(provider, available, selected.Id);
        });
        provider.SelectionChanged += (_, _) =>
        {
            if (!_reading && provider.SelectedItem is ComboBoxItem { Tag: string selected })
                Save(s => s with { TaskbarProviderId = selected });
        };
        return Body(
            Preview(),
            Section("Taskbar indicator",
                providerRow,
                Row("Placement", "The notification area remains available if there is no room on the taskbar.", placement),
                Row("Size", null, size),
                Row("Display mode", null, mode),
                Row(iconLabel, null, icon)));
    }

    private StackPanel DisplaysPage()
    {
        var all = Toggle("Show on all displays", s => s.AllMonitors, (s, value) => s with { AllMonitors = value });
        var display = new ComboBox { MaxWidth = 240, MinWidth = 144 };
        AutomationProperties.SetName(display, Loc.T("Preferred display"));
        _refreshDisplays = value =>
        {
            display.Items.Clear();
            display.Items.Add(new ComboBoxItem { Content = Loc.T("Primary display") });
            foreach (var (id, label) in _displays)
                display.Items.Add(new ComboBoxItem { Content = label, Tag = id });
            if (value.Monitor is { } saved && !display.Items.OfType<ComboBoxItem>().Any(item => Equals(item.Tag, saved)))
                display.Items.Add(new ComboBoxItem { Content = Loc.T("Disconnected display"), Tag = saved });
            display.SelectedItem = display.Items.OfType<ComboBoxItem>().First(item => Equals(item.Tag, value.Monitor));
            display.IsEnabled = !value.AllMonitors;
        };
        _readers.Add(value => _refreshDisplays?.Invoke(value));
        display.SelectionChanged += (_, _) =>
        {
            if (!_reading && display.SelectedItem is ComboBoxItem item)
                Save(s => s with { Monitor = item.Tag as string });
        };
        return Body(
            Row("Show on all displays", "Use each display with an active Windows taskbar.", all),
            Row("Preferred display", "Falls back to the primary display if the selected display is disconnected.", display));
    }

    private StackPanel HistoryPage()
    {
        var days = Number("Retention in days", HistoryOptions.MinRetentionDays, HistoryOptions.MaxRetentionDays,
            s => s.RetentionDays, (s, value) => s with { RetentionDays = value });
        var usage = Section("Usage history",
            Row("Export as CSV", "Download quota observations as a spreadsheet-ready file.",
                Button("Export CSV", () => ExportRequested?.Invoke("csv", _historyProviderId))),
            Row("Export as JSON", null, Button("Export JSON", () => ExportRequested?.Invoke("json", _historyProviderId))),
            Row("Clear history", "Permanently delete saved quota observations.",
                ConfirmButton("Clear history", "Clear usage history?", "This permanently deletes the saved quota observations.",
                    () => ClearHistory?.Invoke())));
        if (_providers.Count > 1)
        {
            var provider = ProviderMenu("Export provider");
            ReadProviderMenu(provider, _providers, _historyProviderId, includeAll: true);
            provider.SelectionChanged += (_, _) => _historyProviderId = (provider.SelectedItem as ComboBoxItem)?.Tag as string;
            usage.Children.Insert(1, Row("Export provider", null, provider));
        }
        return Body(
            Row("Retention in days", "Older quota observations are removed automatically.", days),
            usage);
    }

    private StackPanel NotificationsPage()
    {
        var exhausted = Toggle("Quota exhausted", s => s.ExhaustedAlert, (s, value) => s with { ExhaustedAlert = value });
        var reset = Toggle("Quota reset", s => s.ResetAlert, (s, value) => s with { ResetAlert = value });
        return Body(
            Row("Remaining quota thresholds", "Enter whole percentages from 1 to 99, separated by commas. Leave blank to disable threshold alerts.",
                ThresholdsEditor()),
            Section("Quota events",
                Row("Quota exhausted", "Notify when a quota reaches 0%.", exhausted),
                Row("Quota reset", "Notify when a quota resets.", reset)));
    }

    private StackPanel ConnectionPage()
    {
        if (_providers.Count == 0) return Body(new TextBlock { Text = Loc.T("No providers are available.") });
        var selected = _providers.FirstOrDefault(provider => provider.Id == _connectionProviderId) ?? _providers[0];
        _connectionProviderId = selected.Id;
        var toggles = _providers.Select(provider =>
        {
            var toggle = Toggle(Loc.Format("Enable {0}", provider.Name), s => s.EnabledProviderIds.Contains(provider.Id), (s, value) =>
                s with
                {
                    EnabledProviderIds = value
                        ? [.. s.EnabledProviderIds, provider.Id]
                        : s.EnabledProviderIds.Where(id => id != provider.Id).ToArray()
                });
            return Row(provider.Name, null, toggle);
        }).ToArray();
        var interval = Number("Reconciliation interval in seconds", 60, 180, s => s.ReconcileSeconds,
            (s, value) => s with { ReconcileSeconds = value });
        var executable = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = _secondary };
        var status = ConnectionValue();
        var source = ConnectionValue();
        var updated = ConnectionValue();
        var reconnect = Button("Reconnect", () => ReconnectRequested?.Invoke(selected.Id));
        var discover = Button("Use automatic discovery", () => AutomaticDiscovery?.Invoke());
        var codexExecutable = Section("Codex executable",
            RowWithDescription("Executable", executable, Button("Browse…", () => PickExecutable?.Invoke())),
            Row("Automatic discovery", "Let the monitor find Codex on this computer.", discover),
            Row("Reconciliation interval in seconds", "Check quotas periodically between Codex updates.", interval));
        _refreshConnection = () =>
        {
            var enabled = _settings.Current.EnabledProviderIds.Contains(selected.Id);
            var isCodex = selected.Id == CodexProvider.Id;
            var connection = enabled
                ? _connections.GetValueOrDefault(selected.Id,
                    (Loc.Format("Connecting to {0}…", selected.Name), isCodex ? Loc.T("Automatic discovery") : "—", Loc.T("Awaiting an update")))
                : (Loc.T("Disabled"), "—", "—");
            status.Text = connection.Item1;
            source.Text = connection.Item2;
            updated.Text = connection.Item3;
            reconnect.IsEnabled = enabled && selected.Capabilities.HasFlag(ProviderCapabilities.Reconnect);
            codexExecutable.Visibility = isCodex ? Visibility.Visible : Visibility.Collapsed;
        };
        _readers.Add(settings =>
        {
            executable.Text = settings.Executable ?? Loc.T("Automatic discovery");
            discover.IsEnabled = settings.Executable is not null;
            _refreshConnection?.Invoke();
        });
        var diagnostics = Section("Connection status",
            Row("Status", null, status),
            Row("Source", null, source),
            Row("Last update", null, updated),
            Row("Reconnect", "Restart this provider’s connection.", reconnect));
        if (_providers.Count > 1)
        {
            var provider = ProviderMenu("Connection provider");
            ReadProviderMenu(provider, _providers, selected.Id);
            provider.SelectionChanged += (_, _) =>
            {
                if (provider.SelectedItem is not ComboBoxItem { Tag: string id }) return;
                selected = _providers.First(item => item.Id == id);
                _connectionProviderId = id;
                _refreshConnection?.Invoke();
            };
            diagnostics.Children.Insert(1, Row("Connection provider", null, provider));
        }
        return Body(Section("Providers", toggles), diagnostics, codexExecutable,
            Row("Connection and taskbar check", "Check Codex, native taskbars and the notification area.",
                Button("Run diagnostics", () => DiagnosticsRequested?.Invoke())));
    }

    private static TextBlock ConnectionValue() => new() { MaxWidth = 230, TextWrapping = TextWrapping.Wrap };

    private StackPanel UpdatesPage()
    {
        var channel = Choice("Release channel", s => s.UpdateChannel, (s, value) => s with { UpdateChannel = value },
            ("Stable", UpdateReleaseChannel.Stable), ("Beta", UpdateReleaseChannel.Beta));
        var automatic = Toggle("Check for updates automatically", s => s.CheckForUpdatesAutomatically,
            (s, value) => s with { CheckForUpdatesAutomatically = value });
        var lastCheck = ConnectionValue();
        _readers.Add(s => lastCheck.Text = s.LastUpdateCheckUtc?.ToLocalTime().ToString("g", Loc.Culture) ?? Loc.T("Never"));

        var check = Button("Check for updates", async () => await _updates.CheckAsync());
        var download = Button("Download update", async () => await _updates.DownloadAsync());
        var install = Button("Install update", async () => await _updates.InstallAsync());
        var cancel = Button("Cancel", _updates.Cancel);
        var postpone = Button("Remind me tomorrow", _updates.Postpone);
        var skip = Button("Skip this version", _updates.Skip);
        var manual = Button("Open release downloads", OpenDownloads);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var notes = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var progress = new ProgressBar { Minimum = 0, Maximum = 100 };
        AutomationProperties.SetName(progress, Loc.T("Update download progress"));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { download, install, cancel } };
        var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { postpone, skip } };
        var notesSection = Section("Release notes", notes);

        _refreshUpdates = () =>
        {
            var view = _updates.View;
            status.Text = view.Message;
            check.IsEnabled = !view.Busy && !_updates.IsDemo;
            var available = view.Release is not null;
            download.Visibility = available && view.StagedPath is null && !view.Busy ? Visibility.Visible : Visibility.Collapsed;
            install.Visibility = view.StagedPath is not null && !view.Busy ? Visibility.Visible : Visibility.Collapsed;
            cancel.Visibility = view.Busy ? Visibility.Visible : Visibility.Collapsed;
            actions.Visibility = available || view.Busy ? Visibility.Visible : Visibility.Collapsed;
            choices.Visibility = available && !view.Busy ? Visibility.Visible : Visibility.Collapsed;
            progress.Visibility = view.Downloading ? Visibility.Visible : Visibility.Collapsed;
            progress.Value = view.Progress ?? 0;
            notesSection.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            notes.Text = view.Release?.ReleaseNotes ?? "";
            manual.Content = Loc.T(_updates.ManualDownload is null ? "Open application folder" : "Open release downloads");
        };
        _refreshUpdates();

        return Body(Section("Update preferences",
                Row("Current version", null, new TextBlock { Text = UpdateSession.CurrentVersion }),
                Row("Release channel", null, channel),
                Row("Check for updates automatically", "Checks once a day when a signed release feed is configured.", automatic),
                Row("Last update check", null, lastCheck), Row("Check now", null, check)),
            Section("Available update", status, progress, actions, choices, manual), notesSection);
    }

    private void UpdateViewChanged() => _refreshUpdates?.Invoke();

    private async void OpenDownloads()
    {
        try
        {
            if (_updates.ManualDownload is { } uri)
                await Windows.System.Launcher.LaunchUriAsync(uri);
            else
                await Windows.System.Launcher.LaunchFolderAsync(
                    await Windows.Storage.StorageFolder.GetFolderFromPathAsync(AppContext.BaseDirectory));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { ShowMessage("The release location could not be opened."); }
    }

    private StackPanel StoragePage()
    {
        var summary = new TextBlock { Text = Loc.T("Reading storage…"), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(summary, AutomationLiveSetting.Polite);
        async Task Refresh(Func<int>? cleanup = null)
        {
            if (_updates.IsDemo) { summary.Text = Loc.T("Storage management is unavailable in demo mode."); return; }
            if (cleanup is not null && _cleaningStorage) return;
            if (cleanup is not null) _cleaningStorage = true;
            try
            {
                var result = await Task.Run(() => (Removed: cleanup?.Invoke(), Storage: LocalStorage.Inspect()));
                double MiB(long bytes) => bytes / 1048576d;
                var value = result.Storage;
                summary.Text = Loc.Format("History: {0:0.##} MiB\nUpgrade backups: {1} ({2:0.##} MiB)\nStaged updates: {3} ({4:0.##} MiB)\nDiagnostic logs: {5:0.##} MiB\nInstalled payloads: {6}",
                    MiB(value.HistoryBytes), value.Backups, MiB(value.BackupBytes), value.Updates,
                    MiB(value.UpdateBytes), MiB(value.LogBytes), value.InstalledPayloads);
                if (result.Removed is int count) ShowMessage(Loc.Format("Removed {0} eligible folders.", count));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { ShowMessage("Local storage could not be read or cleaned."); }
            finally { if (cleanup is not null) _cleaningStorage = false; }
        }
        _ = Refresh();
        return Body(Section("Local storage", summary),
            Row("Staged updates", "Remove unused installer downloads older than 30 days.",
                Button("Clean staged updates", async () =>
                {
                    if (_updates.View.Busy) return;
                    var protectedFile = _updates.View.StagedPath;
                    await Refresh(() => LocalStorage.CleanOldUpdates(protectedFile));
                })),
            Row("Upgrade backups", "History cleared in Settings can remain in earlier backups.",
                ConfirmButton("Clean older backups", "Delete older upgrade backups?",
                    "This deletes recognized backups older than 30 days. The two newest backups, active history, and settings are kept.",
                    async () => await Refresh(() => LocalStorage.CleanBackups()))));
    }

    private StackPanel AboutPage()
    {
        var version = typeof(SettingsWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0] ?? "Unknown version";
        var updates = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 300, Text = _updates.View.Message };
        _refreshUpdates = () => updates.Text = _updates.View.Message;
        return Body(
            Row("Kesila Codex Monitor", Loc.Format("Version {0} · Kesila Studio", version), Branding.Mark(36)),
            Row("Product information", "Independent Windows utility for Codex quotas. No OpenAI affiliation.",
                new TextBlock { Text = "Kesila Studio" }),
            Row("Update status", null, updates),
            Row("Third-party licenses", "Review Satoshi Variable and dependency notices.",
                Button("Open licenses", OpenLicenses)),
            Row("Diagnostics", "Save a report for troubleshooting.",
                Button("Export diagnostics", () => ExportRequested?.Invoke("diagnostics", null))));
    }

    private async void OpenLicenses()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "licenses");
            await Windows.System.Launcher.LaunchFolderAsync(await Windows.Storage.StorageFolder.GetFolderFromPathAsync(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { ShowMessage("The licenses folder could not be opened."); }
    }

    private FrameworkElement Preview()
    {
        var sample = new Indicator(() => { }, interactive: false);
        AutomationProperties.SetAccessibilityView(sample, AccessibilityView.Raw);
        var frame = new Border
        {
            IsHitTestVisible = false,
            Padding = new Thickness(10, 5, 10, 5),
            CornerRadius = new CornerRadius(8),
            Background = _previewSurface,
            BorderBrush = _outline,
            BorderThickness = new Thickness(1),
            Child = sample
        };
        _readers.Add(settings =>
        {
            var enabled = settings.EnabledProviderIds;
            var preferred = settings.TaskbarProviderId;
            var descriptor = _providers.FirstOrDefault(provider => provider.Id == preferred && enabled.Contains(provider.Id))
                ?? _providers.FirstOrDefault(provider => enabled.Contains(provider.Id))
                ?? _providers.FirstOrDefault(provider => provider.Id == preferred) ?? CodexProvider.Descriptor;
            var windows = descriptor.Windows.Take(2).ToArray();
            var limits = windows.Select((window, index) => (window.Id, Limit: new Limit(index == 0 ? 74 : 38, null)))
                .ToDictionary(item => item.Id, item => (Limit?)item.Limit);
            sample.Render(new ProviderDisplay(descriptor, new ProviderSnapshot(descriptor.Id, ConnectionStatus.Demo,
                null, limits, limits.Keys.ToArray())));
            var accessibility = descriptor.Id == CodexProvider.Id
                ? "Sample quota values. 74 percent for 5 hours and 38 percent for the week."
                : "Sample quota values for " + descriptor.Name + ". " + string.Join(", ",
                    windows.Select(window => $"{window.Name} {QuotaText.Percent(limits[window.Id])}"));
            AutomationProperties.SetName(frame, accessibility);
            sample.ApplySettings(settings);
            sample.Height = 40;
            sample.Width = settings.Size switch
            {
                WidgetSize.Compact => 128,
                WidgetSize.Expanded => 194,
                _ => 156
            };
        });
        return Row("Taskbar preview", "Sample quota values", frame);
    }

    private FrameworkElement ThresholdsEditor()
    {
        var editor = new TextBox { Width = 142, PlaceholderText = "25, 10, 5", MaxLength = 390 };
        AutomationProperties.SetName(editor, Loc.T("Remaining quota thresholds"));
        string? previous = null;
        var apply = new Button { Content = Loc.T("Save"), IsEnabled = false };
        apply.Click += (_, _) => UpdateThresholds();
        AutomationProperties.SetName(apply, Loc.T("Save quota thresholds"));
        editor.TextChanged += (_, _) => apply.IsEnabled = editor.Text != previous;
        editor.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter || !apply.IsEnabled) return;
            args.Handled = true;
            UpdateThresholds();
        };
        _readers.Add(settings =>
        {
            var current = string.Join(", ", settings.Thresholds);
            if (current == previous) return;
            previous = current;
            editor.Text = current;
            apply.IsEnabled = false;
        });
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { editor, apply } };

        void UpdateThresholds()
        {
            var parts = string.IsNullOrWhiteSpace(editor.Text)
                ? Array.Empty<string>()
                : editor.Text.Split(',', StringSplitOptions.TrimEntries);
            var values = new List<int>(parts.Length);
            foreach (var part in parts)
            {
                if (!int.TryParse(part, out var value) || value is <= 0 or >= 100)
                {
                    ShowMessage("Enter whole percentages from 1 to 99, separated by commas.");
                    editor.Focus(FocusState.Programmatic);
                    return;
                }
                values.Add(value);
            }
            if (!Save(s => s with { Thresholds = values.ToArray() })) return;
            editor.Text = previous ?? "";
            apply.IsEnabled = false;
        }
    }

    private ToggleSwitch Toggle(string name, Func<MonitorSettings, bool> read,
        Func<MonitorSettings, bool, MonitorSettings> write)
    {
        var toggle = new ToggleSwitch { MinWidth = 0, OnContent = Loc.T("On"), OffContent = Loc.T("Off") };
        AutomationProperties.SetName(toggle, Loc.T(name));
        toggle.Toggled += (_, _) =>
        {
            if (!_reading) Save(s => write(s, toggle.IsOn));
        };
        _readers.Add(s => toggle.IsOn = read(s));
        return toggle;
    }

    private ComboBox Choice<T>(string name, Func<MonitorSettings, T> read, Func<MonitorSettings, T, MonitorSettings> write,
        params (string Label, T Value)[] options)
    {
        var menu = new ComboBox { MinWidth = 144, MaxWidth = 240 };
        AutomationProperties.SetName(menu, Loc.T(name));
        foreach (var option in options) menu.Items.Add(new ComboBoxItem
        {
            Content = new TextBlock { Text = Loc.T(option.Label), TextWrapping = TextWrapping.Wrap },
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        });
        menu.SelectionChanged += (_, _) =>
        {
            if (!_reading && menu.SelectedIndex >= 0) Save(s => write(s, options[menu.SelectedIndex].Value));
        };
        _readers.Add(s => menu.SelectedIndex = Array.FindIndex(options,
            item => EqualityComparer<T>.Default.Equals(item.Value, read(s))));
        return menu;
    }

    private static ComboBox ProviderMenu(string name)
    {
        var menu = new ComboBox { MinWidth = 144, MaxWidth = 240 };
        AutomationProperties.SetName(menu, Loc.T(name));
        return menu;
    }

    private static void ReadProviderMenu(ComboBox menu, IReadOnlyList<ProviderDescriptor> providers,
        string? selection, bool includeAll = false)
    {
        var keys = providers.Select(provider => (string?)provider.Id);
        if (includeAll) keys = keys.Prepend(null);
        var items = menu.Items.OfType<ComboBoxItem>();
        // Settings changes can be raised by this ComboBox while WinUI still owns its open popup.
        if (!items.Select(item => item.Tag as string).SequenceEqual(keys))
        {
            menu.IsDropDownOpen = false;
            menu.Items.Clear();
            if (includeAll) menu.Items.Add(new ComboBoxItem { Content = Loc.T("All providers") });
            foreach (var provider in providers)
                menu.Items.Add(new ComboBoxItem { Content = provider.Name, Tag = provider.Id });
        }
        var selected = items.FirstOrDefault(item => Equals(item.Tag, selection));
        if (!ReferenceEquals(menu.SelectedItem, selected)) menu.SelectedItem = selected;
    }

    private NumberBox Number(string name, int min, int max, Func<MonitorSettings, int> read,
        Func<MonitorSettings, int, MonitorSettings> write)
    {
        var number = new NumberBox
        {
            Minimum = min,
            Maximum = max,
            SmallChange = 1,
            Width = 110,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline
        };
        AutomationProperties.SetName(number, Loc.T(name));
        number.ValueChanged += (_, args) =>
        {
            if (_reading) return;
            if (double.IsFinite(args.NewValue)) Save(s => write(s, (int)Math.Round(args.NewValue)));
            ReadSettings(_settings.Current);
        };
        _readers.Add(s => number.Value = read(s));
        return number;
    }

    private FrameworkElement OpacitySlider()
    {
        var slider = new Slider { Minimum = 0, Maximum = 100, StepFrequency = 1, Width = 118 };
        var text = new TextBlock { MinWidth = 36, VerticalAlignment = VerticalAlignment.Center, Foreground = _secondary };
        AutomationProperties.SetName(slider, Loc.T("Acrylic opacity percent"));
        slider.ValueChanged += (_, args) =>
        {
            if (!_reading) Save(s => s with { AcrylicOpacity = args.NewValue / 100 });
        };
        _readers.Add(s =>
        {
            slider.Value = Math.Round(s.AcrylicOpacity * 100);
            slider.IsEnabled = s.CustomizeAcrylic;
            text.Text = s.AcrylicOpacity.ToString("P0", Loc.Culture);
        });
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { slider, text } };
    }

    private Button ColorButton(string name, Func<MonitorSettings, uint> read, Func<MonitorSettings, uint, MonitorSettings> write,
        Func<MonitorSettings, bool> enabled)
    {
        var swatch = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(4) };
        var hex = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { swatch, hex } }
        };
        AutomationProperties.SetName(button, Loc.T(name));
        button.Click += (_, _) =>
        {
            var picker = new ColorPicker
            {
                Color = ReadColor(read(_settings.Current)),
                IsColorPreviewVisible = true,
                IsHexInputVisible = true,
                IsAlphaEnabled = false
            };
            var flyout = new Flyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
            var apply = Button("Apply", () =>
            {
                var color = picker.Color;
                var argb = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
                if (Save(s => write(s, argb))) flyout.Hide();
            });
            apply.HorizontalAlignment = HorizontalAlignment.Right;
            flyout.Content = new StackPanel { Spacing = 8, Children = { picker, apply } };
            flyout.ShowAt(button);
        };
        _readers.Add(s =>
        {
            button.IsEnabled = enabled(s);
            swatch.Background = new SolidColorBrush(ReadColor(read(s)));
            hex.Text = $"#{read(s) & 0x00FFFFFF:X6}";
        });
        return button;
    }

    private Button ConfirmButton(string label, string title, string explanation, Action confirmed) => Button(label, async () =>
    {
        if (_confirming || _surface.XamlRoot is not { } xamlRoot) return;
        _confirming = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = xamlRoot,
                RequestedTheme = _surface.ActualTheme,
                Title = Loc.T(title),
                Content = new TextBlock { Text = Loc.T(explanation), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = Loc.T(label),
                CloseButtonText = Loc.T("Cancel"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary) confirmed();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            ShowMessage("The confirmation could not open.");
        }
        finally { _confirming = false; }
    });

    private FrameworkElement Row(string label, string? description, FrameworkElement action) =>
        RowWithDescription(label, description is null ? null : new TextBlock
        {
            Text = Loc.T(description),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Foreground = _secondary
        }, action);

    private FrameworkElement RowWithDescription(string label, TextBlock? description, FrameworkElement action)
    {
        var title = new TextBlock { Text = Loc.T(label), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var details = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (description is not null) details.Children.Add(description);
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        row.RowDefinitions.Add(new() { Height = GridLength.Auto });
        row.RowDefinitions.Add(new() { Height = GridLength.Auto });
        action.VerticalAlignment = VerticalAlignment.Center;
        action.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(action, 1);
        row.Children.Add(details);
        row.Children.Add(action);
        row.SizeChanged += (_, args) =>
        {
            var stacked = args.NewSize.Width < 400;
            row.RowSpacing = stacked ? 10 : 0;
            Grid.SetColumnSpan(details, stacked ? 2 : 1);
            Grid.SetColumnSpan(action, stacked ? 2 : 1);
            Grid.SetColumn(action, stacked ? 0 : 1);
            Grid.SetRow(action, stacked ? 1 : 0);
            action.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        };
        return new Border
        {
            Background = _card,
            BorderBrush = _outline,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 9, 14, 9),
            MinHeight = 55,
            Child = row
        };
    }

    private static StackPanel Body(params UIElement[] children)
    {
        var body = new StackPanel { Spacing = 16 };
        foreach (var child in children) body.Children.Add(child);
        return body;
    }

    private static StackPanel Section(string title, params UIElement[] children)
    {
        var heading = new TextBlock
        {
            Text = Loc.T(title), FontSize = 15, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(1, 0, 0, 3)
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        var body = new StackPanel { Spacing = 5, Children = { heading } };
        foreach (var child in children) body.Children.Add(child);
        return body;
    }

    private static Button Button(string text, Action invoke)
    {
        var button = new Button { Content = Loc.T(text) };
        button.Click += (_, _) => invoke();
        return button;
    }

    private static FontIcon Icon(string glyph) => new() { Glyph = glyph, FontFamily = new FontFamily("Segoe Fluent Icons") };

    private static Color ReadColor(uint value) => Color.FromArgb((byte)(value >> 24), (byte)(value >> 16),
        (byte)(value >> 8), (byte)value);

    private void ApplyPalette()
    {
        var dark = _surface.ActualTheme == ElementTheme.Dark;
        var contrast = _accessibility.HighContrast;
        _card.Color = contrast ? _systemColors.GetColorValue(UIColorType.Background) : ReadColor(dark ? 0x12FFFFFFu : 0xA3FFFFFFu);
        _outline.Color = contrast ? _systemColors.GetColorValue(UIColorType.Foreground) : ReadColor(dark ? 0x16FFFFFFu : 0x15000000u);
        _secondary.Color = contrast ? _outline.Color : ReadColor(dark ? 0xFFBBBCC4u : 0xFF545560u);
        _previewSurface.Color = contrast ? _card.Color : ReadColor(dark ? 0xFF24252Cu : 0xFFF0F2F7u);
    }

    private bool Save(Func<MonitorSettings, MonitorSettings> update) => Commit(() => _settings.Update(update));

    private bool Commit(Action save)
    {
        try
        {
            save();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or InvalidOperationException)
        {
            Diagnostics.Write("preferences_write_failed", error.HResult);
            ReadSettings(_settings.Current);
            ShowMessage("Preferences could not be saved.");
            return false;
        }
    }

    private void OnSettingsChanged(MonitorSettings previous, MonitorSettings current) => ReadSettings(current);

    private void ReadSettings(MonitorSettings value, Action<MonitorSettings>? specific = null)
    {
        _reading = true;
        try
        {
            if (specific is not null) specific(value);
            else foreach (var read in _readers) read(value);
        }
        finally { _reading = false; }
    }
}
