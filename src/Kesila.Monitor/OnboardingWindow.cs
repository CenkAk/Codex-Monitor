using Kesila.Codex;
using Kesila.Providers;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

namespace Kesila.Monitor;

internal static class Branding
{
    public static Image Mark(double size) => new()
    {
        Source = new BitmapImage(new Uri("ms-appx:///Assets/Branding/Kesila.png")),
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center
    };

    public static void ApplyIcon(Window window)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Branding", "Kesila.ico");
        if (File.Exists(path)) window.AppWindow.SetIcon(path);
    }
}

internal sealed class OnboardingWindow : Window
{
    private readonly SettingsService _settings;
    private readonly Func<ProviderDisplay> _codex;
    private readonly Func<int> _taskbars;
    private readonly IReadOnlyList<(string? Id, string Label, bool All)> _displays;
    private readonly StackPanel _body = new() { Spacing = 14 };
    private readonly TextBlock _connection = Text("");
    private readonly TextBlock _displayCount = Text("");
    private readonly InfoBar _error = new() { Severity = InfoBarSeverity.Error, IsClosable = true };
    private readonly Button _next = new(), _back = new(), _skip = new();
    private readonly SolidColorBrush _card = new();
    private readonly MonitorSettings _original;
    private MonitorSettings _draft;
    private int _step;

    public OnboardingWindow(SettingsService settings, Func<ProviderDisplay> codex, Func<int> taskbars, Action verify)
    {
        _settings = settings;
        _original = _draft = settings.Current;
        _codex = codex;
        _taskbars = taskbars;
        _displays = new (string?, string, bool)[] { (null, Loc.T("Primary display"), false), (null, Loc.T("All displays"), true) }
            .Concat(DisplayTaskbars.FindDisplays().Select(x => ((string?)x.Id, x.Label, false))).ToArray();
        Title = Loc.T("Kesila Codex Monitor setup");
        Branding.ApplyIcon(this);

        var heading = Text("Kesila Codex Monitor", 24, semibold: true);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children =
        {
            Branding.Mark(48), new StackPanel { Spacing = 3, Children = { heading, Text("Kesila Studio") } }
        } };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _back, _skip, _next } };
        _back.Content = Loc.T("Back");
        _skip.Content = Loc.T("Skip setup");
        _back.Click += (_, _) => ShowStep(_step - 1);
        _skip.Click += (_, _) => Finish(apply: false);
        _next.Click += (_, _) => { if (_step < 2) ShowStep(_step + 1); else Finish(apply: true); };
        AutomationProperties.SetLiveSetting(_connection, AutomationLiveSetting.Polite);

        Verify = verify;
        var root = new Grid { Padding = new Thickness(24), RowSpacing = 16, Language = Loc.Culture.Name };
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var content = new ScrollViewer { Content = _body, HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var bottom = new StackPanel { Spacing = 8, Children = { _error, actions } };
        Grid.SetRow(content, 1);
        Grid.SetRow(bottom, 2);
        root.Children.Add(brand);
        root.Children.Add(content);
        root.Children.Add(bottom);
        root.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Escape && !args.Handled) { args.Handled = true; Finish(apply: false); }
        };
        Content = root;
        root.ActualThemeChanged += (_, _) => ApplyAppearance();
        ApplyAppearance();
        ShowStep(0);
    }

    private Action Verify { get; }
    public FrameworkElement Surface => (FrameworkElement)Content;

    public void RefreshStatus()
    {
        var codex = _codex();
        _connection.Text = string.Join(" ", new[] { QuotaText.Status(codex), App.ConnectionAdvice(codex) }
            .Where(text => text.Length > 0));
        _displayCount.Text = Loc.Format("Available Windows taskbars: {0}", _taskbars());
    }

    public void ApplyAppearance()
    {
        Surface.RequestedTheme = AppearancePalette.Theme(_draft);
        var highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        _card.Color = highContrast ? new Windows.UI.ViewManagement.UISettings()
            .GetColorValue(Windows.UI.ViewManagement.UIColorType.Background)
            : Surface.ActualTheme == ElementTheme.Dark ? Windows.UI.Color.FromArgb(23, 255, 255, 255)
            : Windows.UI.Color.FromArgb(145, 255, 255, 255);
    }

    private void ShowStep(int step)
    {
        _step = step;
        _error.IsOpen = false;
        _body.Children.Clear();
        _body.Children.Add(Text(Loc.Format("Step {0} of 3", step + 1)));
        var heading = Text(step switch { 0 => "Your Codex quotas at a glance", 1 => "Make it yours", _ => "Startup and notifications" }, 27, true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        _body.Children.Add(heading);
        if (step == 0)
        {
            _body.Children.Add(Text("The monitor discovers Codex Desktop and uses its existing sign-in to read quotas."));
            var verify = new Button { Content = Loc.T("Verify Codex connection") };
            verify.Click += (_, _) => { Verify(); RefreshStatus(); };
            _body.Children.Add(Card("Codex connection", _connection, verify));
            _body.Children.Add(Card("Displays", _displayCount));
            _body.Children.Add(Card("Privacy", Text("Quota history stays on this PC. The monitor does not collect prompts or sign-in credentials.")));
            RefreshStatus();
        }
        else if (step == 1)
        {
            var display = Choice("Taskbar display", _displays.Select(x => x.Label),
                Math.Max(0, Array.FindIndex(_displays.ToArray(), x => x.All == _draft.AllMonitors &&
                    (x.All || x.Id == _draft.Monitor))));
            var theme = Choice("App theme", new[] { "Use Windows theme", "Light", "Dark" }, (int)_draft.Theme, translate: true);
            var preview = new Indicator(() => { }, interactive: false);
            AutomationProperties.SetAccessibilityView(preview, AccessibilityView.Raw);
            void RefreshPreview()
            {
                ApplyAppearance();
                preview.ApplySettings(_draft);
                preview.Render(_codex());
            }
            display.SelectionChanged += (_, _) =>
            {
                if (display.SelectedIndex < 0) return;
                var item = _displays[display.SelectedIndex];
                _draft = _draft with { Monitor = item.Id, AllMonitors = item.All };
            };
            theme.SelectionChanged += (_, _) =>
            {
                if (theme.SelectedIndex < 0) return;
                _draft = _draft with { Theme = (AppTheme)theme.SelectedIndex };
                RefreshPreview();
            };
            var accent = Toggle("Use Windows accent color", _draft.UseWindowsAccent);
            accent.Toggled += (_, _) => { _draft = _draft with { UseWindowsAccent = accent.IsOn }; RefreshPreview(); };
            RefreshPreview();
            _body.Children.Add(Card("Taskbar and appearance", display, theme, accent, Text("Taskbar preview"), preview));
        }
        else
        {
            var startup = Toggle("Start with Windows", _draft.StartWithWindows);
            startup.Toggled += (_, _) => _draft = _draft with { StartWithWindows = startup.IsOn };
            var alerts = Toggle("Remaining quota alerts", _draft.Thresholds.Length != 0);
            alerts.Toggled += (_, _) => _draft = _draft with
            {
                Thresholds = alerts.IsOn ? _settings.Current.Thresholds is { Length: > 0 } thresholds ? thresholds : [25, 10, 5] : []
            };
            _body.Children.Add(Card("Preferences", startup, alerts, Text("New alerts are set at 25%, 10%, and 5% remaining. You can adjust them in Settings.")));
        }
        _back.IsEnabled = step > 0;
        _next.Content = Loc.T(step == 2 ? "Finish setup" : "Continue");
    }

    private void Finish(bool apply)
    {
        try
        {
            _settings.Update(current => apply ? current with
            {
                OnboardingPending = false,
                Monitor = _original.Monitor != _draft.Monitor ? _draft.Monitor : current.Monitor,
                AllMonitors = _original.AllMonitors != _draft.AllMonitors ? _draft.AllMonitors : current.AllMonitors,
                Theme = _original.Theme != _draft.Theme ? _draft.Theme : current.Theme,
                UseWindowsAccent = _original.UseWindowsAccent != _draft.UseWindowsAccent ? _draft.UseWindowsAccent : current.UseWindowsAccent,
                StartWithWindows = _original.StartWithWindows != _draft.StartWithWindows ? _draft.StartWithWindows : current.StartWithWindows,
                Thresholds = _original.Thresholds.SequenceEqual(_draft.Thresholds) ? current.Thresholds : _draft.Thresholds
            } : current with { OnboardingPending = false });
            Close();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.Security.SecurityException)
        {
            Diagnostics.Write("preferences_write_failed", error.HResult);
            _error.Message = Loc.T("Settings could not be saved.");
            _error.IsOpen = true;
        }
    }

    private Border Card(string label, params UIElement[] children)
    {
        var body = new StackPanel { Spacing = 7 };
        body.Children.Add(Text(label, 15, true));
        foreach (var child in children) body.Children.Add(child);
        return new Border { Padding = new Thickness(14), CornerRadius = new CornerRadius(10),
            Background = _card,
            Child = body };
    }

    private static TextBlock Text(string label, double size = 14, bool semibold = false) => new()
    {
        Text = Loc.T(label), FontSize = size, TextWrapping = TextWrapping.Wrap,
        FontWeight = semibold ? FontWeights.SemiBold : FontWeights.Normal
    };

    private static ToggleSwitch Toggle(string label, bool value) => new()
    { Header = Loc.T(label), IsOn = value, OnContent = Loc.T("On"), OffContent = Loc.T("Off") };

    private static ComboBox Choice(string title, IEnumerable<string> items, int index, bool translate = false) => new()
    { Header = Loc.T(title), ItemsSource = (translate ? items.Select(Loc.T) : items).ToArray(), SelectedIndex = index };
}
