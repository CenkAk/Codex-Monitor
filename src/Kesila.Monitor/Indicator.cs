using Kesila.Codex;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Kesila.Monitor;

internal sealed class Indicator : Grid
{
    private readonly Button _button;
    private readonly Grid _content = new() { ColumnSpacing = 8 };
    private readonly StackPanel _rows = new() { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    private readonly FrameworkElement _icon = MonitorVisuals.CodexIcon(19);
    private readonly Meter _fiveHours = new("5H");
    private readonly Meter _week = new("7D");
    private readonly bool _interactive;
    private bool _vertical;
    private MonitorSettings _options = new();

    public Indicator(Action open, bool interactive = true)
    {
        Language = Loc.Culture.Name;
        _interactive = interactive;
        _rows.Children.Add(_fiveHours.Root);
        _rows.Children.Add(_week.Root);
        _content.Children.Add(_icon);
        _content.Children.Add(_rows);
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _button = new()
        {
            Content = _content,
            Padding = new Thickness(5, 1, 5, 1),
            MinWidth = 0,
            MinHeight = 0,
            IsTabStop = interactive,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = transparent,
            BorderBrush = transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            Visibility = Visibility.Collapsed
        };
        var hover = new SolidColorBrush(Color.FromArgb(35, 127, 127, 127));
        _button.Resources["ButtonBackgroundPointerOver"] = hover;
        _button.Resources["ButtonBackgroundPressed"] = hover;
        _button.Resources["ButtonBorderBrushPointerOver"] = transparent;
        _button.Resources["ButtonBorderBrushPressed"] = transparent;
        AutomationProperties.SetName(_button, Loc.T("Codex quota details"));
        _button.Click += (_, _) => open();
        Children.Add(_button);
        Layout();
        SizeChanged += (_, _) => Fit();
        ActualThemeChanged += (_, _) => ApplyTheme();
        Loaded += (_, _) => ApplyTheme();
    }

    public bool UseVerticalLayout
    {
        set
        {
            if (_vertical == value) return;
            _vertical = value;
            Layout();
            Fit();
        }
    }

    public void Render(ProviderDisplay state)
    {
        _fiveHours.Render(state.Label(0), state.Limit(0));
        _week.Render(state.Label(1), state.Limit(1));
        var status = QuotaText.Status(state);
        _rows.Opacity = QuotaText.IsStale(state) ? 0.65 : 1;
        ToolTipService.SetToolTip(_button, status);
        var labels = state.Provider.Id == CodexProvider.Id
            ? Loc.Format("5 hours {0}, weekly {1}", QuotaText.Percent(state.Limit(0)), QuotaText.Percent(state.Limit(1)))
            : string.Join(", ", state.Provider.Windows.Take(2).Select(window => $"{Loc.T(window.Name)} {QuotaText.Percent(state.Limit(window))}"));
        AutomationProperties.SetName(_button, Loc.Format("{0} quota details. {1}. {2}", state.Provider.Name, labels, status));
    }

    public void ApplySettings(MonitorSettings options)
    {
        _options = options;
        Layout();
        Fit();
        ApplyTheme();
    }

    private void Layout()
    {
        _content.ColumnDefinitions.Clear();
        _content.RowDefinitions.Clear();
        _content.RowSpacing = _vertical ? 4 : 0;
        if (_vertical)
        {
            _content.RowDefinitions.Add(new() { Height = GridLength.Auto });
            _content.RowDefinitions.Add(new() { Height = GridLength.Auto });
        }
        else
        {
            _content.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            _content.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        }

        SetColumn(_rows, _vertical ? 0 : 1);
        SetRow(_rows, _vertical ? 1 : 0);
        _fiveHours.Layout(_vertical, _options.Mode);
        _week.Layout(_vertical, _options.Mode);
        _rows.Spacing = _vertical ? 5 : 3;
    }

    private void Fit()
    {
        var horizontalMin = _options.Mode == WidgetMode.Combined ? 92 : 69;
        var fits = _vertical ? ActualWidth >= 36 && ActualHeight >= 115 : ActualWidth >= horizontalMin && ActualHeight >= 32;
        _icon.Visibility = _options.ShowIcon && (_vertical || ActualWidth >= horizontalMin + 28)
            ? Visibility.Visible : Visibility.Collapsed;
        _content.ColumnSpacing = _icon.Visibility == Visibility.Visible ? 8 : 0;
        _button.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        IsHitTestVisible = _interactive && fits;
    }

    private void ApplyTheme()
    {
        var dark = ActualTheme == ElementTheme.Dark;
        var highContrast = new AccessibilitySettings().HighContrast;
        var settings = new UISettings();
        var text = highContrast ? settings.GetColorValue(UIColorType.Foreground) :
            dark ? Color.FromArgb(255, 242, 246, 251) : Color.FromArgb(255, 29, 36, 48);
        var track = dark ? Color.FromArgb(77, 225, 238, 255) : Color.FromArgb(68, 39, 61, 96);
        var fill = highContrast ? text : AppearancePalette.Accent(_options, dark,
            dark ? Color.FromArgb(255, 122, 185, 252) : Color.FromArgb(255, 33, 95, 161));
        _fiveHours.Theme(text, track, fill);
        _week.Theme(text, track, fill);
    }

    private sealed class Meter
    {
        private readonly TextBlock _name;
        private readonly TextBlock _value = new()
        {
            FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        private readonly RoundedMeter _progress;

        public Meter(string label)
        {
            _name = new() { Text = label, FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
            _progress = new(Loc.Format("{0} quota remaining", Loc.T(label)), 4);
            Root = new() { ColumnSpacing = 5, Children = { _name, _progress, _value } };
            Layout(false, WidgetMode.Combined);
        }

        public Grid Root { get; }

        public void Layout(bool vertical, WidgetMode mode)
        {
            Root.ColumnDefinitions.Clear();
            Root.RowDefinitions.Clear();
            SetColumnSpan(_value, 1);
            _progress.Visibility = mode == WidgetMode.Percentages ? Visibility.Collapsed : Visibility.Visible;
            _value.Visibility = mode == WidgetMode.Bars ? Visibility.Collapsed : Visibility.Visible;

            if (vertical)
            {
                Root.RowDefinitions.Add(new() { Height = GridLength.Auto });
                Root.RowDefinitions.Add(new() { Height = GridLength.Auto });
                Root.RowDefinitions.Add(new() { Height = new GridLength(6) });
                SetColumn(_progress, 0);
                SetColumn(_value, 0);
                SetRow(_value, 1);
                SetRow(_progress, 2);
                _name.HorizontalAlignment = HorizontalAlignment.Center;
                _value.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                Root.ColumnDefinitions.Add(new() { Width = new GridLength(17) });
                Root.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
                Root.ColumnDefinitions.Add(new() { Width = new GridLength(mode == WidgetMode.Bars ? 0 : 39) });
                SetRow(_value, 0);
                SetRow(_progress, 0);
                SetColumn(_progress, 1);
                SetColumn(_value, 2);
                if (mode == WidgetMode.Percentages)
                {
                    SetColumn(_value, 1);
                    SetColumnSpan(_value, 2);
                }
                _name.HorizontalAlignment = HorizontalAlignment.Left;
                _value.HorizontalAlignment = HorizontalAlignment.Right;
            }
        }

        public void Render(string label, Limit? limit)
        {
            Root.Visibility = label.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _name.Text = label;
            AutomationProperties.SetName(_progress, Loc.Format("{0} quota remaining", label));
            _progress.Set(limit?.Remaining);
            _value.Text = QuotaText.Percent(limit);
        }

        public void Theme(Color text, Color track, Color fill)
        {
            _name.Foreground = _value.Foreground = new SolidColorBrush(text);
            _progress.SetColors(track, fill);
        }
    }
}

internal static class QuotaText
{
    public static string Percent(Limit? limit) => limit is null ? "—" : Loc.Format("{0:0.#}%", limit.Remaining);
    public static bool IsStale(ProviderDisplay state) => state.Updated is not null &&
        state.Status is ConnectionStatus.Unavailable or ConnectionStatus.MissingCli or ConnectionStatus.Failed;

    public static string Status(ProviderDisplay state) => state.Status switch
    {
        ConnectionStatus.Demo => Loc.T("Demo · Simulated quotas"),
        ConnectionStatus.Disabled => Loc.Format("{0} disabled", state.Provider.Name),
        ConnectionStatus.Connected => Loc.Format("Connected to {0}", state.Provider.Name),
        ConnectionStatus.MissingCli when IsStale(state) => Loc.Format("Stale · {0} executable unavailable", state.Provider.Name),
        ConnectionStatus.MissingCli => Loc.Format("{0} executable unavailable", state.Provider.Name),
        ConnectionStatus.Unavailable when IsStale(state) => Loc.T("Stale · Reconnecting"),
        ConnectionStatus.Unavailable => Loc.Format("{0} quotas unavailable · Retrying", state.Provider.Name),
        ConnectionStatus.Failed when IsStale(state) => Loc.Format("Stale · {0} connection stopped", state.Provider.Name),
        ConnectionStatus.Failed => Loc.Format("{0} connection stopped", state.Provider.Name),
        _ => Loc.Format("Connecting to {0}…", state.Provider.Name)
    };

    public static string Reset(Limit? limit, DateTimeOffset now)
    {
        if (limit?.Reset is not { } reset) return Loc.T("Reset time unavailable");
        var remaining = reset - now;
        if (remaining <= TimeSpan.Zero) return Loc.T("Reset due · Awaiting update");
        var seconds = (long)Math.Ceiling(remaining.TotalSeconds);
        return seconds >= 86400
            ? Loc.Format("Resets in {0}d {1}h {2}m", seconds / 86400, seconds / 3600 % 24, seconds / 60 % 60)
            : Loc.Format("Resets in {0}h {1:00}m {2:00}s", seconds / 3600, seconds / 60 % 60, seconds % 60);
    }
}
