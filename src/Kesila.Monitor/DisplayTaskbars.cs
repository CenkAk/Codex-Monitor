using System.Runtime.InteropServices;

namespace Kesila.Monitor;

internal static class DisplayTaskbars
{
    public sealed record Target(int Ordinal, nint Handle, string Device);

    public static IReadOnlyList<Target> FindTaskbars()
    {
        var result = new List<Target>();
        var primary = FindWindowW("Shell_TrayWnd", null);
        if (primary != 0) result.Add(new(0, primary, DeviceAt(primary)));
        var secondary = new List<(nint Handle, WindowGeometry.Rect Rect)>();
        for (nint h = 0; (h = FindWindowExW(0, h, "Shell_SecondaryTrayWnd", null)) != 0;)
            if (WindowGeometry.GetWindowRect(h, out var rect)) secondary.Add((h, rect));
        foreach (var item in secondary.OrderBy(x => x.Rect.Left).ThenBy(x => x.Rect.Top))
            result.Add(new(secondaryOrdinal(result), item.Handle, DeviceAt(item.Handle)));

        return result;

        static int secondaryOrdinal(List<Target> list) => list.Count(item => item.Ordinal != 0) + 1;
    }

    public static IReadOnlyList<(string Id, string Label)> FindDisplays()
    {
        var displays = new List<(string Id, bool Primary)>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = Info(monitor);
            if (!string.IsNullOrEmpty(info.Device)) displays.Add((info.Device, (info.Flags & 1) != 0));
            return true;
        }, 0);
        return displays.OrderByDescending(x => x.Primary).ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .Select(x => (x.Id, x.Id.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase)
                ? Loc.Format(x.Primary ? "Display {0} (primary)" : "Display {0}", x.Id[11..])
                : x.Id)).ToArray();
    }

    public static nint ParentOf(nint handle) => GetAncestor(handle, 1);

    private static string DeviceAt(nint window) => Info(MonitorFromWindow(window, 2)).Device ?? "";

    private static MonitorInfo Info(nint monitor)
    {
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (monitor != 0) GetMonitorInfoW(monitor, ref info);
        return info;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public WindowGeometry.Rect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string? Device;
    }

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool MonitorCallback(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowW(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string cls, string? title);
}
