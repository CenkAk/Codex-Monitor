using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Kesila.Monitor;

internal static class MonitorVisuals
{
    public static FrameworkElement CodexIcon(double size) => new Viewbox
    {
        Width = size,
        Height = size,
        IsHitTestVisible = false,
        Child = new Canvas
        {
            Width = 24,
            Height = 24,
            Children =
            {
                new Polyline
                {
                    Points = { new Point(4, 5), new Point(11, 12), new Point(4, 19) },
                    Stroke = new SolidColorBrush(Color.FromArgb(255, 94, 158, 239)),
                    StrokeThickness = 2.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                },
                new Line
                {
                    X1 = 14, X2 = 21, Y1 = 18, Y2 = 18,
                    Stroke = new SolidColorBrush(Color.FromArgb(255, 94, 158, 239)),
                    StrokeThickness = 2.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                }
            }
        }
    };
}

internal sealed class RoundedMeter : Grid
{
    private readonly ColumnDefinition _filled = new();
    private readonly ColumnDefinition _empty = new();
    private readonly Border _track;
    private readonly Border _fill;

    public RoundedMeter(string label, double height)
    {
        Height = height;
        VerticalAlignment = VerticalAlignment.Center;
        ColumnDefinitions.Add(_filled);
        ColumnDefinitions.Add(_empty);
        _track = new() { CornerRadius = new CornerRadius(height / 2) };
        _fill = new() { CornerRadius = _track.CornerRadius };
        SetColumnSpan(_track, 2);
        Children.Add(_track);
        Children.Add(_fill);
        AutomationProperties.SetName(this, label);
        Set(null);
    }

    public void Set(double? remaining)
    {
        var amount = remaining ?? 0;
        _filled.Width = new GridLength(amount, GridUnitType.Star);
        _empty.Width = new GridLength(100 - amount, GridUnitType.Star);
        _fill.Visibility = amount <= 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetColors(Color track, Color fill)
    {
        _track.Background = new SolidColorBrush(track);
        _fill.Background = new SolidColorBrush(fill);
    }
}
