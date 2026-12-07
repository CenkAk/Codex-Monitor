using System.Runtime.InteropServices;

namespace Kesila.Monitor;

internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = 0x8001;
    private const uint Select = 0x0400;
    private const uint KeySelect = 0x0401;
    private readonly nint _window;
    private readonly Action<WindowGeometry.Rect> _open;
    private readonly Action _shellRestarted;
    private readonly Action? _displayChanged;
    private readonly Action? _appearanceChanged;
    private readonly SubclassProc _procedure;
    private readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly nint _ownedIcon;
    private readonly nint _icon;
    private string _tooltip = "Kesila Codex Monitor";
    private bool _registered;
    private bool _disposed;

    public TrayIcon(nint window, Action<WindowGeometry.Rect> open, Action shellRestarted,
        Action? displayChanged = null, Action? appearanceChanged = null)
    {
        _window = window;
        var dpi = Math.Max(96u, GetDpiForWindow(window));
        _ownedIcon = LoadImageW(0, Path.Combine(AppContext.BaseDirectory, "Assets", "Branding", "KesilaTray.ico"),
            1, GetSystemMetricsForDpi(49, dpi), GetSystemMetricsForDpi(50, dpi), 0x10);
        _icon = _ownedIcon != 0 ? _ownedIcon : LoadIconW(0, 32512);
        _open = open;
        _shellRestarted = shellRestarted;
        _displayChanged = displayChanged;
        _appearanceChanged = appearanceChanged;
        _procedure = WindowProcedure;
        if (!SetWindowSubclass(window, _procedure, 1, 0))
        {
            if (_ownedIcon != 0) DestroyIcon(_ownedIcon);
            throw new InvalidOperationException("Unable to register shell notifications.");
        }
        Register();
    }

    public bool IsRegistered => _registered;

    public bool Notify(string title, string text)
    {
        const uint acceptsNotifications = 5;
        if (!_registered || SHQueryUserNotificationState(out var state) != 0 || state != acceptsNotifications)
            return false;

        var data = Data();
        data.Flags = 0x10 | 0x40; // NIF_INFO | NIF_REALTIME
        data.InfoTitle = title.Length < 64 ? title : title[..63];
        data.Info = text.Length < 256 ? text : text[..255];
        data.InfoFlags = 0x01 | 0x10 | 0x80; // Info, no sound, respect quiet time.
        return Shell_NotifyIconW(1, ref data);
    }

    public void Update(string tooltip)
    {
        if (_tooltip == tooltip && _registered) return;
        _tooltip = tooltip;
        if (!_registered) { Register(); return; }
        var data = Data();
        if (!Shell_NotifyIconW(1, ref data)) _registered = false;
    }

    public bool Register()
    {
        if (_disposed) return false;
        var data = Data();
        _registered = Shell_NotifyIconW(0, ref data) || Shell_NotifyIconW(1, ref data);
        if (_registered)
        {
            data.Version = 4;
            if (!Shell_NotifyIconW(4, ref data)) Diagnostics.Write("tray_version_unavailable");
        }
        return _registered;
    }

    private NotifyIconData Data() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = _window, Id = 1, Flags = 0x87, CallbackMessage = Callback, Icon = _icon,
        Tip = _tooltip.Length <= 127 ? _tooltip : _tooltip[..127],
        Info = "", InfoTitle = ""
    };

    private WindowGeometry.Rect Anchor()
    {
        var identifier = new NotifyIconIdentifier { Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(), Window = _window, Id = 1 };
        return Shell_NotifyIconGetRect(in identifier, out var rect) >= 0 ? rect : WindowGeometry.CursorAnchor();
    }

    private nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (message == 0x007E || message == 0x001A && wParam == 0x002F || message == 0x0219 && wParam == 7)
            _displayChanged?.Invoke();
        if (message == 0x0015 || message == 0x001A && wParam == 0x0043)
            _appearanceChanged?.Invoke();
        if (message == _taskbarCreated && message != 0)
        {
            _registered = false;
            Register();
            _shellRestarted();
        }
        if (message == Callback)
        {
            var input = (uint)(lParam.ToInt64() & 0xffff);
            if (input is Select or KeySelect or 0x0202 or 0x007b)
            {
                _open(Anchor());
                return 0;
            }
        }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var data = Data();
        Shell_NotifyIconW(2, ref data);
        RemoveWindowSubclass(_window, _procedure, 1);
        if (_ownedIcon != 0) DestroyIcon(_ownedIcon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier { public uint Size; public nint Window; public uint Id; public Guid Guid; }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint SubclassProc(nint window, uint message, nuint wParam, nint lParam, nuint id, nuint data);
    [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(nint window, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string message);
    [DllImport("user32.dll")] private static extern nint LoadIconW(nint instance, nint name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint LoadImageW(nint instance, string name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint action, ref NotifyIconData data);
    [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(in NotifyIconIdentifier identifier, out WindowGeometry.Rect icon);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out uint state);
}
