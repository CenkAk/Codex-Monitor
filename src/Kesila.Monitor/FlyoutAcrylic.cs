using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Kesila.Monitor;

internal sealed class FlyoutAcrylic(MonitorSettings options, Action? unsupported = null) : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _configuration;
    private MonitorSettings _options = options;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        if (!DesktopAcrylicController.IsSupported())
        {
            if (root.Content is DetailsView view) view.UseSolidSurface();
            unsupported?.Invoke();
            Diagnostics.Write("acrylic_unsupported");
            return;
        }

        var controller = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Thin };
        _configuration = GetDefaultSystemBackdropConfiguration(target, root);
        controller.SetSystemBackdropConfiguration(_configuration);
        if (!controller.AddSystemBackdropTarget(target))
        {
            controller.Dispose();
            if (root.Content is DetailsView view) view.UseSolidSurface();
            unsupported?.Invoke();
            Diagnostics.Write("acrylic_target_unavailable");
            return;
        }

        _controller = controller;
        ApplySettings(_options);
        controller.StateChanged += (sender, _) => Diagnostics.Write($"acrylic_{sender.State.ToString().ToLowerInvariant()}");
        Diagnostics.Write($"acrylic_{controller.State.ToString().ToLowerInvariant()}");
    }

    public void ApplySettings(MonitorSettings value)
    {
        _options = value;
        if (_controller is null) return;
        if (!value.CustomizeAcrylic || new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
        {
            _controller.ResetProperties();
            _controller.Kind = DesktopAcrylicKind.Thin;
            return;
        }

        var dark = value.Theme == AppTheme.Dark || value.Theme == AppTheme.System &&
            _configuration?.Theme == SystemBackdropTheme.Dark;
        var requested = AppearancePalette.Rgb(value.AcrylicTintArgb);
        byte Tint(byte channel) => dark ? (byte)(16 + channel * 54 / 255) : (byte)(210 + channel * 45 / 255);
        _controller.TintColor = Windows.UI.Color.FromArgb(255, Tint(requested.R), Tint(requested.G), Tint(requested.B));
        _controller.TintOpacity = (float)value.AcrylicOpacity;
        _controller.LuminosityOpacity = dark ? 0.86f : 0.9f;
    }

    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        // WinUI updates the configuration already bound to the controller. Its base callback can reject a transient target.
        if (target is not null && root is not null && _options.CustomizeAcrylic)
            ApplySettings(_options);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        _controller?.Dispose();
        _controller = null;
        _configuration = null;
        base.OnTargetDisconnected(target);
    }
}
