using System.Numerics;
using Kesila.Codex;
using Kesila.Providers;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Kesila.Monitor;

internal sealed class DetailsView : UserControl
{
    public const int PanelWidth = 352;
    public const int PanelHeight = 292;
    public const int AnalyticsExtraHeight = 240;
    private readonly UISettings _settings = new();
    private readonly AccessibilitySettings _accessibility = new();
    private readonly StackPanel _body = new() { Padding = new Thickness(18, 15, 18, 14), Spacing = 10 };
    private readonly TextBlock _status = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _updated = new() { FontSize = 11 };
    private readonly Ellipse _statusDot = new() { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _settingsButton;
    private readonly ToggleButton _historyButton = new()
    {
        Content = Loc.T("History"), FontSize = 12, MinHeight = 30,
        VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(8),
        Padding = new Thickness(8, 3, 8, 3)
    };
    private readonly ContentControl _historySlot = new()
    {
        Visibility = Visibility.Collapsed, HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    private readonly MenuFlyoutItem _refresh = new() { Text = Loc.T("Refresh quotas") };
    private readonly MenuFlyout _menu = new() { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
    private MenuFlyoutSubItem? _providerMenu;
    private string[] _providerIds = [];
    private readonly TextBlock _title = new()
    {
        Text = Loc.T("Codex usage"), FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly ContentControl _quotaArea = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel _quotaRows = new() { Spacing = 10 };
    private readonly ScrollViewer _quotaScroll = new() { MaxHeight = 184 };
    private readonly List<(ProviderWindow Window, QuotaCard Card)> _cards = [];
    private ProviderDescriptor? _cardProvider;
    private ProviderDisplay? _state;
    private bool _solidSurface;
    private MonitorSettings _options = new();
    private AnalyticsView? _analytics;

    public DetailsView()
    {
        Language = Loc.Culture.Name;
        _menu.Items.Add(_refresh);
        var settings = new MenuFlyoutItem { Text = Loc.T("Settings") };
        _menu.Items.Add(settings);
        _menu.Items.Add(new MenuFlyoutSeparator());
        settings.Click += (_, _) => OpenSettings?.Invoke();
        var exit = new MenuFlyoutItem { Text = Loc.T("Exit monitor") };
        _menu.Items.Add(exit);
        _menu.Opening += (_, _) => MenuOpen = true;
        _menu.Closed += (_, _) => MenuOpen = false;
        _refresh.Click += (_, _) => Refresh?.Invoke();
        exit.Click += (_, _) => Quit?.Invoke();

        _settingsButton = new()
        {
            Width = 32, Height = 32, Padding = new Thickness(0),
            Content = new FontIcon { FontFamily = new FontFamily("Segoe Fluent Icons"), Glyph = "\uE712", FontSize = 15 },
            BorderThickness = new Thickness(0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            CornerRadius = new CornerRadius(8), Flyout = _menu,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_settingsButton, Loc.T("Monitor settings"));
        ToolTipService.SetToolTip(_settingsButton, Loc.T("Monitor settings"));
        AutomationProperties.SetName(_historyButton, Loc.T("Usage history"));
        _historyButton.Click += (_, _) => AnalyticsToggled?.Invoke(_historyButton.IsChecked == true);

        var heading = new Grid { ColumnSpacing = 9 };
        heading.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_title, 1);
        heading.Children.Add(MonitorVisuals.CodexIcon(20));
        heading.Children.Add(_title);
        var statusLine = new Grid { ColumnSpacing = 7, VerticalAlignment = VerticalAlignment.Center };
        statusLine.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        statusLine.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_status, 1);
        statusLine.Children.Add(_statusDot);
        statusLine.Children.Add(_status);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center,
            Children = { _historyButton, _settingsButton }
        };
        _body.Children.Add(Row(heading, actions));
        _body.Children.Add(_quotaArea);
        _body.Children.Add(_historySlot);
        _body.Children.Add(Row(statusLine, _updated));
        Content = _body;

        ActualThemeChanged += (_, _) => ApplySurface();
        Loaded += (_, _) => ApplySurface();
        var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
        escape.Invoked += (_, args) => { args.Handled = true; Dismiss?.Invoke(); };
        KeyboardAccelerators.Add(escape);
    }

    public bool MenuOpen { get; private set; }
    public bool AnimationsEnabled => _options.Animations && _settings.AnimationsEnabled;
    public event Action? Dismiss;
    public event Action? Refresh;
    public event Action? Quit;
    public event Action? OpenSettings;
    public event Action<bool>? AnalyticsToggled;
    public event Action<HistoryWindow, TimeSpan>? AnalyticsRequested;
    public event Action<string?>? ProviderSelected;

    public void SetProviders(IReadOnlyList<ProviderDescriptor> providers, string? selected, bool overview)
    {
        var ids = providers.Select(provider => provider.Id).ToArray();
        if (!_providerIds.SequenceEqual(ids))
        {
            if (_providerMenu is not null) _menu.Items.Remove(_providerMenu);
            _providerMenu = null;
            _providerIds = ids;
            if (providers.Count > 1)
            {
                _providerMenu = new MenuFlyoutSubItem { Text = Loc.T("Provider") };
                foreach (var provider in providers) Add(provider.Name, provider.Id);
                Add(Loc.T("Combined overview"), null);
                _menu.Items.Insert(0, _providerMenu);
            }
        }
        if (_providerMenu is not null)
            foreach (var item in _providerMenu.Items.OfType<RadioMenuFlyoutItem>())
                item.IsChecked = overview ? item.Tag is null : Equals(item.Tag, selected);

        void Add(string label, string? id)
        {
            var item = new RadioMenuFlyoutItem { Text = label, Tag = id, GroupName = "QuotaProvider" };
            item.Click += (_, _) => ProviderSelected?.Invoke(id);
            _providerMenu!.Items.Add(item);
        }
    }
    public void ApplySettings(MonitorSettings value)
    {
        _options = value;
        RequestedTheme = AppearancePalette.Theme(value);
        ApplySurface();
    }
    public void SetAnalyticsVisible(bool visible)
    {
        _historyButton.IsChecked = visible;
        if (visible && _analytics is null)
        {
            _analytics = new AnalyticsView();
            if (_cardProvider is not null) _analytics.SetProvider(_cardProvider);
            _analytics.SelectionChanged += (window, range) => AnalyticsRequested?.Invoke(window, range);
            _historySlot.Content = _analytics;
            ApplySurface();
        }
        _historySlot.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (visible) RequestAnalytics();
    }

    public void RequestAnalytics()
    {
        if (_historySlot.Visibility == Visibility.Visible) _analytics?.Request();
    }

    public void RenderAnalytics(HistoryView data) => _analytics?.Render(data);

    public void Render(ProviderDisplay state)
    {
        _state = state;
        _historyButton.Visibility = state.Provider.Windows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _refresh.Visibility = Visibility.Visible;
        _title.Text = Loc.Format("{0} usage", state.Provider.Name);
        ToolTipService.SetToolTip(_title, _title.Text);
        if (_cardProvider != state.Provider)
        {
            _cardProvider = state.Provider;
            _cards.Clear();
            _quotaRows.Children.Clear();
            foreach (var window in state.Provider.Windows)
            {
                var card = new QuotaCard(Loc.T(window.Name));
                _cards.Add((window, card));
                _quotaRows.Children.Add(card.Root);
            }
            ShowQuotaRows(_cards.Count > 2);
            _analytics?.SetProvider(state.Provider);
            ApplySurface();
        }
        var status = QuotaText.Status(state);
        _status.Text = status;
        ToolTipService.SetToolTip(_status, status);
        foreach (var (window, card) in _cards) card.Render(state.Limit(window));
        _updated.Text = state.Updated is { } at ? Loc.Format("Updated {0:t}", at.ToLocalTime()) : "";
        _refresh.IsEnabled = state.Status is not (ConnectionStatus.Demo or ConnectionStatus.Disabled) &&
            state.Provider.Capabilities.HasFlag(ProviderCapabilities.Refresh);
        RenderStatusDot();
        UpdateCountdown();
    }

    public void RenderOverview(IReadOnlyList<ProviderDisplay> states)
    {
        _state = null;
        _cardProvider = null;
        _cards.Clear();
        _quotaRows.Children.Clear();
        _historyButton.Visibility = _refresh.Visibility = Visibility.Collapsed;
        _title.Text = Loc.T("Provider overview");
        ToolTipService.SetToolTip(_title, _title.Text);
        foreach (var state in states)
        {
            var group = new StackPanel { Spacing = 3 };
            group.Children.Add(new TextBlock { Text = state.Provider.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            group.Children.Add(new TextBlock { Text = QuotaText.Status(state), FontSize = 11 });
            foreach (var window in state.Provider.Windows)
            {
                var limit = state.Limit(window);
                var reset = limit?.Reset is { } due ? Loc.Format("Resets {0:g}", due.ToLocalTime()) : Loc.T("Reset time unavailable");
                group.Children.Add(new TextBlock { Text = $"{Loc.T(window.Name)} · {QuotaText.Percent(limit)} · {reset}",
                    TextWrapping = TextWrapping.Wrap, FontSize = 12 });
            }
            _quotaRows.Children.Add(group);
        }
        ShowQuotaRows(scroll: true);
        _updated.Text = "";
        ShowMessage(Loc.Format("{0} enabled providers", states.Count));
        RenderStatusDot();
    }

    private void ShowQuotaRows(bool scroll)
    {
        _quotaArea.Content = null;
        _quotaScroll.Content = null;
        if (scroll) _quotaScroll.Content = _quotaRows;
        _quotaArea.Content = scroll ? _quotaScroll : _quotaRows;
    }

    public void ShowMessage(string message)
    {
        _status.Text = message;
        ToolTipService.SetToolTip(_status, message);
    }

    public void UpdateCountdown()
    {
        if (_state is not { } state) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var (window, card) in _cards) card.Reset.Text = QuotaText.Reset(state.Limit(window), now);
    }

    public void OnShow()
    {
        _settingsButton.Focus(FocusState.Programmatic);
        Animate(opening: true);
    }

    public void OnDismiss(Action completed) => Animate(opening: false, completed);

    private void Animate(bool opening, Action? completed = null)
    {
        var visual = ElementCompositionPreview.GetElementVisual(_body);
        visual.StopAnimation("Opacity");
        if (!AnimationsEnabled)
        {
            visual.Opacity = 1;
            completed?.Invoke();
            return;
        }

        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new(0.16f, 0.75f), new(0.3f, 1f));
        var duration = TimeSpan.FromMilliseconds(opening ? 185 : 105);
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, opening ? 0 : 1);
        fade.InsertKeyFrame(1, opening ? 1 : 0, ease);
        fade.Duration = duration;

        ElementCompositionPreview.SetIsTranslationEnabled(_body, true);
        var shift = new Vector3(0, 5, 0);
        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0, opening ? shift : Vector3.Zero);
        slide.InsertKeyFrame(1, opening ? Vector3.Zero : shift, ease);
        slide.Duration = duration;

        if (completed is null)
        {
            visual.StartAnimation("Opacity", fade);
            visual.StartAnimation("Translation", slide);
            return;
        }
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        batch.Completed += (_, _) => { batch.Dispose(); completed(); };
        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation", slide);
        batch.End();
    }

    public void UseSolidSurface()
    {
        _solidSurface = true;
        ApplySurface();
    }

    private void ApplySurface()
    {
        var dark = ActualTheme == ElementTheme.Dark;
        var highContrast = _accessibility.HighContrast;
        var ink = _settings.GetColorValue(UIColorType.Foreground);
        var window = _settings.GetColorValue(UIColorType.Background);
        var muted = highContrast ? ink : dark ? Color.FromArgb(255, 193, 206, 222) : Color.FromArgb(255, 65, 78, 99);
        var accent = highContrast ? ink : AppearancePalette.Accent(_options, dark, dark ? Color.FromArgb(255, 134, 192, 255) : Color.FromArgb(255, 36, 101, 175));
        var track = highContrast ? Color.FromArgb(150, ink.R, ink.G, ink.B) :
            dark ? Color.FromArgb(75, 160, 199, 247) : Color.FromArgb(54, 42, 79, 126);
        Brush surface = highContrast ? new SolidColorBrush(window) : new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = dark ? Color.FromArgb(33, 198, 222, 255) : Color.FromArgb(155, 255, 255, 255), Offset = 0 },
                new GradientStop { Color = dark ? Color.FromArgb(15, 148, 181, 216) : Color.FromArgb(69, 255, 255, 255), Offset = 1 }
            }
        };
        _body.Background = highContrast ? new SolidColorBrush(window) : _solidSurface
            ? new SolidColorBrush(dark ? Color.FromArgb(255, 34, 41, 55) : Color.FromArgb(255, 235, 243, 253))
            : null;
        _status.Foreground = _updated.Foreground = new SolidColorBrush(muted);
        foreach (var (_, card) in _cards) card.Theme(surface, muted, track, accent);
        _analytics?.Theme(surface, muted, track, accent);
        RenderStatusDot();
    }

    private void RenderStatusDot()
    {
        var dark = ActualTheme == ElementTheme.Dark;
        var color = _state?.Status switch
        {
            ConnectionStatus.Connected => dark ? Color.FromArgb(255, 104, 219, 177) : Color.FromArgb(255, 30, 118, 85),
            ConnectionStatus.MissingCli or ConnectionStatus.Unavailable or ConnectionStatus.Failed => dark ? Color.FromArgb(255, 249, 190, 107) : Color.FromArgb(255, 147, 86, 14),
            _ => dark ? Color.FromArgb(255, 143, 172, 209) : Color.FromArgb(255, 68, 102, 144)
        };
        _statusDot.Fill = new SolidColorBrush(_accessibility.HighContrast ? _settings.GetColorValue(UIColorType.Foreground) : color);
    }

    private static Grid Row(FrameworkElement left, FrameworkElement right)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }

    private sealed class QuotaCard
    {
        private readonly TextBlock _percent = new()
        {
            FontSize = 29, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        private readonly RoundedMeter _meter;
        public TextBlock Reset { get; } = new() { FontSize = 11 };

        public QuotaCard(string title)
        {
            _meter = new(Loc.Format("{0} quota remaining", title), 7);
            var caption = new TextBlock
            {
                Text = title, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            var fields = new StackPanel { Spacing = 5, Children = { Row(caption, _percent), _meter, Reset } };
            Root = new() { Child = fields, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 7, 12, 9) };
        }

        public Border Root { get; }

        public void Render(Limit? limit)
        {
            _percent.Text = QuotaText.Percent(limit);
            _meter.Set(limit?.Remaining);
        }

        public void Theme(Brush surface, Color muted, Color track, Color accent)
        {
            Root.Background = surface;
            Reset.Foreground = new SolidColorBrush(muted);
            _meter.SetColors(track, accent);
        }
    }
}
