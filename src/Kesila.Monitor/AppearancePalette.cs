using Microsoft.UI.Xaml;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Kesila.Monitor;

internal static class AppearancePalette
{
    public static ElementTheme Theme(MonitorSettings options) => options.Theme switch
    {
        AppTheme.Light => ElementTheme.Light,
        AppTheme.Dark => ElementTheme.Dark,
        _ => ElementTheme.Default
    };

    public static Color Rgb(uint value) => Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);

    public static Color Accent(MonitorSettings options, bool dark, Color fallback)
    {
        var system = new UISettings();
        if (new AccessibilitySettings().HighContrast) return system.GetColorValue(UIColorType.Foreground);
        if (!options.UseWindowsAccent && options.AccentArgb == 0xff86c0ff) return fallback;

        var accent = options.UseWindowsAccent ? system.GetColorValue(UIColorType.Accent) : Rgb(options.AccentArgb);
        var surface = dark ? Color.FromArgb(255, 51, 55, 64) : Color.FromArgb(255, 235, 238, 244);
        var foreground = dark ? (byte)255 : (byte)0;
        var surfaceLuminance = Luminance(surface);
        for (var mix = 0; mix <= 10; mix++)
        {
            byte Blend(byte channel) => (byte)((channel * (10 - mix) + foreground * mix) / 10);
            var candidate = Color.FromArgb(255, Blend(accent.R), Blend(accent.G), Blend(accent.B));
            var value = Luminance(candidate);
            if ((Math.Max(value, surfaceLuminance) + 0.05) / (Math.Min(value, surfaceLuminance) + 0.05) >= 4.5)
                return candidate;
        }
        return fallback;
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var component = channel / 255d;
            return component <= 0.04045 ? component / 12.92 : Math.Pow((component + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
