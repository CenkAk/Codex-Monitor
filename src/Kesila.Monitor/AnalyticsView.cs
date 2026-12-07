using Kesila.Codex;
using Kesila.Providers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Kesila.Monitor;

internal sealed class AnalyticsView : UserControl
{
    private const int PlotHeight = 98;
    private const double AxisWidth = 35;
    private const double PlotInset = 6;

    private readonly ToggleButton _fiveHours = Option("5-hour", "5-hour quota");
    private readonly ToggleButton _week = Option("Weekly", "Weekly quota");
    private readonly StackPanel _quotas = new() { Orientation = Orientation.Horizontal, Spacing = 3 };
    private readonly (TimeSpan Range, ToggleButton Button)[] _ranges =
    [
        (TimeSpan.FromHours(5), Option("5h", "Last 5 hours")),
        (TimeSpan.FromDays(1), Option("24h", "Last 24 hours")),
        (TimeSpan.FromDays(7), Option("7d", "Last 7 days")),
        (TimeSpan.FromDays(30), Option("30d", "Last 30 days"))
    ];
    private readonly Border _surface = new() { Padding = new Thickness(9, 8, 9, 8), CornerRadius = new CornerRadius(12) };
    private readonly PlotRegion _plot = new() { Height = PlotHeight, IsTabStop = true, UseSystemFocusVisuals = true };
    private readonly Canvas _canvas = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly Line[] _gridLines = [new(), new(), new()];
    private readonly TextBlock[] _levels = [
        Caption(Loc.Format("{0:0.#}%", 100)), Caption(Loc.Format("{0:0.#}%", 50)), Caption(Loc.Format("{0:0.#}%", 0))];
    private readonly Path _area = new() { Stretch = Stretch.None };
    private readonly Path _series = new() { Stretch = Stretch.None, StrokeThickness = 1.75, StrokeLineJoin = PenLineJoin.Round };
    private readonly Path _points = new() { Stretch = Stretch.None };
    private readonly Path _resets = new() { Stretch = Stretch.None, StrokeThickness = 1.5 };
    private readonly Line _cursor = new() { StrokeThickness = 1, Opacity = 0.68 };
    private readonly Ellipse _selectedPoint = new() { Width = 7, Height = 7 };
    private readonly TextBlock _leftAxis = Caption();
    private readonly TextBlock _rightAxis = Caption();
    private readonly TextBlock _sample = Caption("Waiting for quota observations");
    private readonly TextBlock _rate = Caption("Recent use —");
    private readonly TextBlock _change = Caption("Change —");
    private readonly TextBlock _estimate = Caption("Empty-time estimate —");
    private readonly TextBlock _pace = Caption("High usage pace");
    private readonly TextBlock _stale = Caption("Stale data");
    private HistoryView? _data;
    private QuotaObservation[] _samples = [];
    private int _selected = -1;
    private HistoryWindow _window = HistoryWindow.Codex(QuotaWindow.FiveHours);
    private ProviderDescriptor? _provider;
    private TimeSpan _range = TimeSpan.FromHours(5);

    public AnalyticsView()
    {
        Language = Loc.Culture.Name;
        var ranges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        foreach (var (range, button) in _ranges)
        {
            ranges.Children.Add(button);
            button.Click += (_, _) => Select(_window, range);
        }
        _fiveHours.Click += (_, _) => Select(HistoryWindow.Codex(QuotaWindow.FiveHours), _range);
        _week.Click += (_, _) => Select(HistoryWindow.Codex(QuotaWindow.Week), _range);

        for (var index = 0; index < _gridLines.Length; index++)
        {
            _canvas.Children.Add(_gridLines[index]);
            _canvas.Children.Add(_levels[index]);
        }
        _canvas.Children.Add(_area);
        _canvas.Children.Add(_series);
        _canvas.Children.Add(_points);
        _canvas.Children.Add(_resets);
        _canvas.Children.Add(_cursor);
        _canvas.Children.Add(_selectedPoint);
        foreach (var child in _canvas.Children) child.IsHitTestVisible = false;
        _plot.Content = _canvas;
        _plot.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _plot.VerticalContentAlignment = VerticalAlignment.Stretch;
        AutomationProperties.SetName(_plot, Loc.T("Quota history chart"));
        AutomationProperties.SetHelpText(_plot, Loc.T("Use the left and right arrow keys to browse observations. Home and End go to the first and last observation."));
        AutomationProperties.SetLiveSetting(_sample, AutomationLiveSetting.Polite);
        _canvas.SizeChanged += (_, _) => Draw();
        _plot.PointerMoved += (_, args) => PickAt(args.GetCurrentPoint(_canvas).Position.X);
        _plot.PointerPressed += (_, args) =>
        {
            _plot.Focus(FocusState.Pointer);
            PickAt(args.GetCurrentPoint(_canvas).Position.X);
        };
        _plot.PointerExited += (_, _) => { if (_plot.FocusState != FocusState.Keyboard) ShowSample(-1); };
        _plot.GotFocus += (_, _) => { if (_plot.FocusState == FocusState.Keyboard && _selected < 0 && _samples.Length > 0) ShowSample(_samples.Length - 1); };
        _plot.LostFocus += (_, _) => ShowSample(-1);
        _plot.KeyDown += Browse;

        _leftAxis.Margin = new Thickness(AxisWidth, 0, 0, 0);
        _rightAxis.Margin = new Thickness(0, 0, PlotInset, 0);
        _pace.Visibility = _stale.Visibility = Visibility.Collapsed;
        var body = new StackPanel
        {
            Spacing = 4,
            Children = { Row(_quotas, ranges), _plot, Row(_leftAxis, _rightAxis), Row(_sample, _stale),
                Row(_rate, _change), Row(_estimate, _pace) }
        };
        _surface.Child = body;
        Content = _surface;
        UpdateOptions();
        ShowSample(-1);
    }

    public event Action<HistoryWindow, TimeSpan>? SelectionChanged;

    public void Request() => SelectionChanged?.Invoke(_window, _range);

    public void SetProvider(ProviderDescriptor provider)
    {
        if (_provider == provider) return;
        _provider = provider;
        _quotas.Children.Clear();
        if (provider.Windows.Count == 0) return;
        var first = provider.Windows[0];
        ClearPlot();
        _window = new(provider.Id, first.Id, first.Duration);
        if (provider.Id == CodexProvider.Id)
        {
            _quotas.Children.Add(_fiveHours);
            _quotas.Children.Add(_week);
            UpdateOptions();
            return;
        }

        var choices = new ComboBox { MaxWidth = 135, MinWidth = 0, FontSize = 11 };
        AutomationProperties.SetName(choices, Loc.T("Quota window"));
        foreach (var window in provider.Windows) choices.Items.Add(Loc.T(window.Name));
        choices.SelectedIndex = 0;
        choices.SelectionChanged += (_, _) =>
        {
            if (_provider != provider || choices.SelectedIndex < 0) return;
            var window = provider.Windows[choices.SelectedIndex];
            Select(new(provider.Id, window.Id, window.Duration), _range);
        };
        _quotas.Children.Add(choices);
    }

    public void Theme(Brush surface, Color muted, Color track, Color accent)
    {
        _surface.Background = surface;
        var mutedBrush = new SolidColorBrush(muted);
        var accentBrush = new SolidColorBrush(accent);
        var trackBrush = new SolidColorBrush(track);
        foreach (var text in _levels.Concat(new[] { _leftAxis, _rightAxis, _sample, _change, _stale }))
            text.Foreground = mutedBrush;
        foreach (var line in _gridLines) line.Stroke = trackBrush;
        _series.Stroke = _cursor.Stroke = _resets.Stroke = _points.Fill = _selectedPoint.Fill = accentBrush;
        _area.Fill = new SolidColorBrush(Color.FromArgb(28, accent.R, accent.G, accent.B));
        _pace.Foreground = accentBrush;
    }

    public void Render(HistoryView data)
    {
        if (data.ProviderKey != _window.ProviderKey || data.WindowKey != _window.WindowKey || data.Range != _range) return;
        DateTimeOffset? selectedAt = _selected >= 0 ? _samples[_selected].At : null;
        _data = data;
        _samples = data.Observations.Where(observation => !observation.IsGap && observation.Remaining is not null).ToArray();
        _selected = selectedAt is { } at ? Array.FindIndex(_samples, sample => sample.At == at) : -1;
        var start = data.Now - data.Range;
        var axisFormat = data.Range.TotalDays switch { > 1 => Loc.T("MMM d"), 1 => Loc.T("MMM d, HH:mm"), _ => "t" };
        _leftAxis.Text = start.ToLocalTime().ToString(axisFormat, Loc.Culture);
        _rightAxis.Text = data.Now.ToLocalTime().ToString(axisFormat, Loc.Culture);
        _rate.Text = data.Insights.RecentRate is { } rate ? Loc.Format("Recent use {0:0.#} pp/h", rate) : Loc.T("Recent use —");
        _change.Text = data.Insights.Change is { } change ? Loc.Format("Change {0:+0.#;-0.#;0} pp", change) : Loc.T("Change —");
        _estimate.Text = data.Insights.Exhaustion is { } empty ? Loc.Format("Est. empty in {0}", Duration(empty)) : Loc.T("Empty-time estimate —");
        ToolTipService.SetToolTip(_estimate, Loc.T(data.Insights.Exhaustion is not null
            ? "Estimated from the recent observed decline. The official reset time appears above."
            : data.Stale ? "The most recent quota observation is stale or unavailable."
            : data.Insights.RecentRate is null ? "More continuous observations in the same quota window are needed."
            : data.Insights.RecentRate <= 0 ? "The recent observations show no sustained decrease."
            : "A forecast requires a known reset and a projected exhaustion before that reset."));
        _pace.Visibility = data.Insights.HighRate ? Visibility.Visible : Visibility.Collapsed;
        _stale.Visibility = data.Stale && _samples.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowSample(_selected);
        Draw();
    }

    private void Select(HistoryWindow window, TimeSpan range)
    {
        var changed = window != _window || range != _range;
        _window = window;
        _range = range;
        UpdateOptions();
        if (changed)
        {
            ClearPlot();
            Request();
        }
    }

    private void ClearPlot()
    {
        _data = null;
        _samples = [];
        _rate.Text = Loc.T("Recent use —");
        _change.Text = Loc.T("Change —");
        _estimate.Text = Loc.T("Empty-time estimate —");
        _leftAxis.Text = _rightAxis.Text = "";
        _pace.Visibility = _stale.Visibility = Visibility.Collapsed;
        ShowSample(-1);
        Draw();
    }

    private void UpdateOptions()
    {
        _fiveHours.IsChecked = _window.WindowKey == "5h";
        _week.IsChecked = _window.WindowKey == "7d";
        foreach (var (range, button) in _ranges) button.IsChecked = range == _range;
    }

    private void Draw()
    {
        var width = _canvas.ActualWidth;
        var bottom = PlotHeight - PlotInset;
        for (var index = 0; index < _gridLines.Length; index++)
        {
            var y = PlotInset + (bottom - PlotInset) * index / 2;
            var line = _gridLines[index];
            line.X1 = AxisWidth;
            line.X2 = Math.Max(AxisWidth, width - PlotInset);
            line.Y1 = line.Y2 = y;
            Canvas.SetTop(_levels[index], y - 6);
        }

        var series = new PathGeometry();
        var area = new PathGeometry();
        var points = new GeometryGroup();
        var resets = new GeometryGroup();
        if (_data is { } data && width > AxisWidth + PlotInset)
        {
            PathFigure? line = null;
            PathFigure? fill = null;
            var last = new Point();
            DateTimeOffset? previousDeadline = null;
            foreach (var observation in data.Observations)
            {
                if (observation.IsGap || observation.Remaining is null || observation.IsReset ||
                    line is not null && observation.ResetAt != previousDeadline)
                {
                    FinishStep(line, fill, last, bottom);
                    line = fill = null;
                }
                if (observation.IsGap || observation.Remaining is null) continue;
                previousDeadline = observation.ResetAt;

                var point = Position(observation);
                if (line is null || fill is null)
                {
                    line = new PathFigure { StartPoint = point, IsFilled = false };
                    series.Figures.Add(line);
                    fill = new PathFigure { StartPoint = new Point(point.X, bottom), IsClosed = true };
                    area.Figures.Add(fill);
                    AddSegment(fill, point);
                    if (observation.IsReset)
                        resets.Children.Add(new EllipseGeometry { Center = point, RadiusX = 3.5, RadiusY = 3.5 });
                    else
                        points.Children.Add(new EllipseGeometry { Center = point, RadiusX = 2.5, RadiusY = 2.5 });
                }
                else if (point.Y != last.Y)
                {
                    var corner = new Point(point.X, last.Y);
                    AddSegment(line, corner);
                    AddSegment(line, point);
                    AddSegment(fill, corner);
                    AddSegment(fill, point);
                }
                last = point;
            }
            FinishStep(line, fill, last, bottom);
        }
        _series.Data = series;
        _area.Data = area;
        _points.Data = points;
        _resets.Data = resets;
        PlaceCursor();
    }

    private Point Position(QuotaObservation observation)
    {
        var data = _data!;
        var fraction = 1 - (data.Now - observation.At).TotalSeconds / data.Range.TotalSeconds;
        return new Point(AxisWidth + Math.Clamp(fraction, 0, 1) * Math.Max(0, _canvas.ActualWidth - AxisWidth - PlotInset),
            PlotInset + (100 - observation.Remaining.GetValueOrDefault()) * (PlotHeight - 2 * PlotInset) / 100);
    }

    private void PickAt(double x)
    {
        if (_samples.Length == 0 || x < AxisWidth || x > _canvas.ActualWidth - PlotInset)
        {
            ShowSample(-1);
            return;
        }
        var first = 0;
        var last = _samples.Length - 1;
        while (first < last)
        {
            var middle = first + (last - first) / 2;
            if (Position(_samples[middle]).X < x) first = middle + 1;
            else last = middle;
        }
        var nearest = first > 0 && x - Position(_samples[first - 1]).X < Position(_samples[first]).X - x ? first - 1 : first;
        ShowSample(Math.Abs(Position(_samples[nearest]).X - x) <= 12 ? nearest : -1);
    }

    private void Browse(object sender, KeyRoutedEventArgs args)
    {
        if (_samples.Length == 0) return;
        var index = args.Key switch
        {
            VirtualKey.Left => _selected < 0 ? _samples.Length - 1 : Math.Max(0, _selected - 1),
            VirtualKey.Right => _selected < 0 ? 0 : Math.Min(_samples.Length - 1, _selected + 1),
            VirtualKey.Home => 0,
            VirtualKey.End => _samples.Length - 1,
            _ => -1
        };
        if (index < 0) return;
        args.Handled = true;
        ShowSample(index);
        FrameworkElementAutomationPeer.CreatePeerForElement(_sample)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void ShowSample(int index)
    {
        _selected = index;
        if (index >= 0)
        {
            var sample = _samples[index];
            _sample.Text = Loc.Format("{0:g} · {1} remaining", sample.At.ToLocalTime(), Loc.Format("{0:0.#}%", sample.Remaining)) +
                (sample.IsReset ? Loc.T(" · reset observed") : "");
            ToolTipService.SetToolTip(_sample, sample.ResetAt is { } reset
                ? _sample.Text + "\n" + Loc.Format("Official reset shown then: {0:g}", reset.ToLocalTime())
                : _sample.Text);
        }
        else
        {
            _sample.Text = _samples.Length switch
            {
                0 => Loc.T(_data is null ? "Waiting for quota observations" : "No observations in this range"),
                1 => Loc.T("1 quota observation"),
                _ => Loc.Format("{0:N0} quota observations", _samples.Length)
            };
            ToolTipService.SetToolTip(_sample, _data?.Observations.Any(point => point.IsGap) == true
                ? Loc.T("Breaks show intervals without verified quota observations.")
                : _sample.Text);
        }
        PlaceCursor();
    }

    private void PlaceCursor()
    {
        _cursor.Visibility = _selectedPoint.Visibility = _selected < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_selected < 0) return;
        var point = Position(_samples[_selected]);
        _cursor.X1 = _cursor.X2 = point.X;
        _cursor.Y1 = PlotInset;
        _cursor.Y2 = PlotHeight - PlotInset;
        Canvas.SetLeft(_selectedPoint, point.X - _selectedPoint.Width / 2);
        Canvas.SetTop(_selectedPoint, point.Y - _selectedPoint.Height / 2);
    }

    private static ToggleButton Option(string text, string name)
    {
        var button = new ToggleButton
        {
            Content = Loc.T(text), FontSize = 11, MinHeight = 26, MinWidth = 0, Padding = new Thickness(6, 1, 6, 1),
            CornerRadius = new CornerRadius(6)
        };
        AutomationProperties.SetName(button, Loc.T(name));
        return button;
    }

    private static TextBlock Caption(string text = "") => new()
    {
        Text = Loc.T(text), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static Grid Row(FrameworkElement left, FrameworkElement right)
    {
        var row = new Grid { ColumnSpacing = 6 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }

    private static void AddSegment(PathFigure figure, Point point) => figure.Segments.Add(new LineSegment { Point = point });

    private static void FinishStep(PathFigure? line, PathFigure? fill, Point last, double bottom)
    {
        if (line is null || fill is null) return;
        AddSegment(line, last);
        AddSegment(fill, last);
        AddSegment(fill, new Point(last.X, bottom));
    }

    private static string Duration(TimeSpan time)
    {
        if (time.TotalMinutes < 1) return Loc.T("<1 min");
        if (time.TotalHours < 1) return Loc.Format("{0:0} min", Math.Ceiling(time.TotalMinutes));
        return time.TotalDays >= 1 ? Loc.Format("{0:0.#} d", time.TotalDays) : Loc.Format("{0:0.#} h", time.TotalHours);
    }

    private sealed class PlotRegion : UserControl
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new PlotPeer(this);

        private sealed class PlotPeer(PlotRegion owner) : FrameworkElementAutomationPeer(owner)
        {
            protected override string GetClassNameCore() => "QuotaHistoryChart";
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        }
    }
}
