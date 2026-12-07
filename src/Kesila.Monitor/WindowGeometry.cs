using System.Runtime.InteropServices;
using Windows.Graphics;

namespace Kesila.Monitor;

internal static class WindowGeometry
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }

    public static Rect CursorAnchor()
    {
        GetCursorPos(out var point);
        return new() { Left = point.X, Right = point.X + 1, Top = point.Y, Bottom = point.Y + 1 };
    }

    public static RectInt32 Place(Rect anchor, double scale, int width, int height)
    {
        var monitor = MonitorFromRect(in anchor, 2);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(monitor, ref info);
        var screen = info.Monitor;
        var work = info.Work;
        if (work.Width <= 0 || work.Height <= 0) work = anchor;
        var gap = (int)Math.Round(8 * scale);
        var w = Math.Min((int)Math.Ceiling(width * scale), work.Width);
        var h = Math.Min((int)Math.Ceiling(height * scale), work.Height);
        var atLeft = anchor.Right <= work.Left + gap || (anchor.Left <= screen.Left + gap && anchor.Height > anchor.Width);
        var atRight = anchor.Left >= work.Right - gap || (anchor.Right >= screen.Right - gap && anchor.Height > anchor.Width);
        var atTop = anchor.Bottom <= work.Top + gap || anchor.Top <= screen.Top + gap;

        var x = atLeft ? anchor.Right + gap : atRight ? anchor.Left - w - gap : (anchor.Left + anchor.Right - w) / 2;
        var y = atLeft || atRight ? (anchor.Top + anchor.Bottom - h) / 2 : atTop ? anchor.Bottom + gap : anchor.Top - h - gap;
        return new(Math.Clamp(x, work.Left, work.Right - w), Math.Clamp(y, work.Top, work.Bottom - h), w, h);
    }

    public static RectInt32 CenterOnWorkArea(Rect anchor, int width, int height)
    {
        var monitor = MonitorFromRect(in anchor, 2);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(monitor, ref info)) return new(0, 0, width, height);
        var scale = ScaleFor(anchor);
        var w = Math.Min((int)Math.Ceiling(width * scale), info.Work.Width);
        var h = Math.Min((int)Math.Ceiling(height * scale), info.Work.Height);
        return new(info.Work.Left + (info.Work.Width - w) / 2, info.Work.Top + (info.Work.Height - h) / 2, w, h);
    }

    public static double ScaleFor(Rect anchor)
    {
        var monitor = MonitorFromRect(in anchor, 2);
        return GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi != 0 ? dpi / 96d : 1;
    }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(nint window);

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")] private static extern nint MonitorFromRect(in Rect rect, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, char[] name, int count);

    public static void SetFlyoutChrome(nint handle)
    {
        // The non-resizable WinUI presenter can still leave WS_DLGFRAME set.
        const int styles = -16;
        const int dialogFrame = 0x00400000;
        var current = GetWindowLongW(handle, styles);
        if ((current & dialogFrame) != 0)
        {
            _ = SetWindowLongW(handle, styles, current & ~dialogFrame);
            _ = SetWindowPos(handle, 0, 0, 0, 0, 0, 0x0037);
        }

        uint noBorder = 0xfffffffe;
        uint round = 2;
        _ = DwmSetWindowAttribute(handle, 34, in noBorder, sizeof(uint));
        _ = DwmSetWindowAttribute(handle, 33, in round, sizeof(uint));
    }

    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint window, int index, int value);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, uint attribute, in uint value, uint size);

    public static bool HasTaskbarParent(nint handle)
    {
        var parent = GetAncestor(handle, 1);
        if (parent == 0) return false;
        var name = new char[64];
        var length = GetClassNameW(parent, name, name.Length);
        return name.AsSpan(0, length).SequenceEqual("Shell_TrayWnd") || name.AsSpan(0, length).SequenceEqual("Shell_SecondaryTrayWnd");
    }
}
