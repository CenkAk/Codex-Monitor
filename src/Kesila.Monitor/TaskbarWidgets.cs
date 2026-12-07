using Deskband11Lib.Core;
using Deskband11Lib.WinUI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace Kesila.Monitor;

internal sealed class TaskbarWidgets(DispatcherQueue queue, Action<WindowGeometry.Rect> open, Action retry) : IDisposable
{
    private readonly List<Hosted> _widgets = [];
    private bool _disposed;

    public int Count => _widgets.Count;
    public int ValidatedCount => _widgets.Count(widget => WindowGeometry.IsWindow(widget.Handle) &&
        DisplayTaskbars.ParentOf(widget.Handle) == widget.Target.Handle);

    public bool Reconcile(MonitorSettings options, int? ordinalOverride, ProviderDisplay state)
    {
        var available = DisplayTaskbars.FindTaskbars();
        var targets = Select(available, options, ordinalOverride);
        foreach (var widget in _widgets.ToArray())
        {
            if (!targets.Contains(widget.Target) || !WindowGeometry.IsWindow(widget.Handle) ||
                DisplayTaskbars.ParentOf(widget.Handle) != widget.Target.Handle)
                Remove(widget);
        }

        foreach (var target in targets)
        {
            if (_widgets.Any(widget => widget.Target == target)) continue;
            Add(target, options, state);
        }
        return _widgets.Count != 0 && _widgets.Count == targets.Count;
    }

    public void ApplySettings(MonitorSettings options)
    {
        foreach (var widget in _widgets) widget.View.ApplySettings(options);
    }

    public void Render(ProviderDisplay state)
    {
        foreach (var widget in _widgets) widget.View.Render(state);
    }

    public void Reset()
    {
        foreach (var widget in _widgets.ToArray()) Remove(widget);
    }

    private static IReadOnlyList<DisplayTaskbars.Target> Select(IReadOnlyList<DisplayTaskbars.Target> available,
        MonitorSettings options, int? ordinalOverride)
    {
        if (available.Count == 0) return Array.Empty<DisplayTaskbars.Target>();
        if (ordinalOverride is int ordinal)
            return new[] { available.FirstOrDefault(x => x.Ordinal == ordinal) ?? available[0] };
        if (options.AllMonitors) return available;
        return new[] { available.FirstOrDefault(x => string.Equals(x.Device, options.Monitor, StringComparison.OrdinalIgnoreCase))
            ?? available[0] };
    }

    private void Add(DisplayTaskbars.Target target, MonitorSettings settings, ProviderDisplay state)
    {
        var window = new Window { Title = "Kesila Codex quota indicator" };
        var handle = WindowNative.GetWindowHandle(window);
        var view = new Indicator(() =>
        {
            if (WindowGeometry.GetWindowRect(handle, out var rect)) open(rect);
        });
        TaskbarContentHost? host = null;
        try
        {
            window.AppWindow.IsShownInSwitchers = false;
            window.Content = view;
            window.SystemBackdrop = new WinUIEx.TransparentTintBackdrop();
            view.ApplySettings(settings);
            view.Render(state);
            host = new TaskbarContentHost(window, view, new()
            {
                PreferredWidth = settings.Size switch { WidgetSize.Compact => 128, WidgetSize.Expanded => 194, _ => 156 },
                PreferredHeight = 40,
                Placement = settings.Placement switch
                {
                    WidgetPlacement.Automatic => TaskbarContentPlacement.Auto,
                    WidgetPlacement.LeftEdge => TaskbarContentPlacement.LeftEdge,
                    WidgetPlacement.BeforeStart => TaskbarContentPlacement.BeforeStartButton,
                    _ => TaskbarContentPlacement.BeforeNotificationArea
                },
                PreferredMonitorIdentity = target.Ordinal,
                AnimateLayoutChanges = false, HighRefreshRateMode = false,
                LayoutRefreshInterval = TimeSpan.FromSeconds(1)
            });
            var hosted = new Hosted(target, window, handle, view, host);
            host.TaskbarEdgeChanged += (_, _) => view.UseVerticalLayout = hosted.Host.IsTaskbarVertical;
            host.TaskbarWindowRecreationRequired += (_, _) => queue.TryEnqueue(() =>
            {
                if (_disposed || !_widgets.Contains(hosted)) return;
                Remove(hosted);
                Diagnostics.Write("widget_recreation_requested");
                retry();
            });
            host.Attach();
            if (DisplayTaskbars.ParentOf(handle) != target.Handle)
                throw new InvalidOperationException("The requested taskbar could not host the widget.");
            view.UseVerticalLayout = host.IsTaskbarVertical;
            var foreground = WindowGeometry.GetForegroundWindow();
            window.Activate();
            if (foreground != 0 && WindowGeometry.GetForegroundWindow() == handle)
                WindowGeometry.SetForegroundWindow(foreground);
            _widgets.Add(hosted);
            Diagnostics.Write("widget_attached");
        }
        catch (Exception e)
        {
            Close(window, handle, host);
            Diagnostics.Write("widget_unavailable", e.HResult);
        }
    }

    private void Remove(Hosted widget)
    {
        _widgets.Remove(widget);
        Close(widget.Window, widget.Handle, widget.Host);
    }

    private static void Close(Window window, nint handle, TaskbarContentHost? host)
    {
        if (WindowGeometry.IsWindow(handle)) WindowGeometry.ShowWindow(handle, 0);
        host?.Dispose();
        if (WindowGeometry.IsWindow(handle)) window.Close();
    }

    public void Dispose()
    {
        _disposed = true;
        Reset();
    }

    private sealed record Hosted(DisplayTaskbars.Target Target, Window Window, nint Handle, Indicator View, TaskbarContentHost Host);
}
