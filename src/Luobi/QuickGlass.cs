using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Luobi;

internal partial class Quick
{
    internal bool Acrylic { get; private set; }
    private bool maskBackdrop;

    internal void MaskBackdrop(bool hide)
    {
        if (AllowsTransparency || maskBackdrop == hide) return;
        maskBackdrop = hide;
        var hwnd = this.Handle();
        if (hwnd == 0) return;
        if (!hide) SetWindowRgn(hwnd, 0, true);
        SetCorners(VisualTreeHelper.GetDpi(this));
    }

    private static bool SystemAcrylicAvailable()
    {
        // An accepted DWM request can render a flat tint. The colorization
        // flag is a conservative fallback signal, not an Acrylic capability
        // guarantee. WPF's per-pixel alpha mode must be chosen before creation.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) || SystemParameters.HighContrast) return false;
        if (DwmGetColorizationColor(out _, out bool opaque) >= 0 && opaque) return false;
        try { return AdvancedEffectsEnabled() != 0; }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        { return false; }
    }

    [DllImport("Zephyr.Windows.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int AdvancedEffectsEnabled();

    private void ApplyGlass()
    {
        // DWMSBT_TRANSIENTWINDOW is Desktop Acrylic on Windows 11 22H2+.
        // Older Windows builds use WPF per-pixel transparency instead.
        var hwnd = this.Handle();
        bool contrast = SystemParameters.HighContrast;
        Acrylic = false;
        if (!AllowsTransparency && hwnd != 0)
        {
            SetAttribute(hwnd, 20, dark ? 1 : 0); // DWMWA_USE_IMMERSIVE_DARK_MODE
            SetAttribute(hwnd, 33, 2); // DWMWA_WINDOW_CORNER_PREFERENCE, round
            if (!contrast && HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
            {
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                Acrylic = DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0 &&
                          SetAttribute(hwnd, 38, 3); // DWMWA_SYSTEMBACKDROP_TYPE
                if (Acrylic) target.BackgroundColor = Colors.Transparent;
            }
        }
        UpdateGlassOpacity();
        if (!AllowsTransparency) SetCorners(VisualTreeHelper.GetDpi(this));
    }

    private void UpdateGlassOpacity()
    {
        Glass.Opacity = SystemParameters.HighContrast ? 1 : Acrylic ? .61 :
            Recent.Visibility == Visibility.Visible ? .94 : .90;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (!AllowsTransparency) SetCorners(VisualTreeHelper.GetDpi(this));
    }

    private void SetCorners(DpiScale dpi)
    {
        var hwnd = this.Handle();
        if (hwnd == 0) return;
        if (maskBackdrop)
        {
            var empty = CreateRectRgn(0, 0, 0, 0);
            if (empty != 0 && SetWindowRgn(hwnd, empty, true) == 0) DeleteObject(empty);
            return;
        }
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        // The HWND can still have its previous dimensions while WPF grows
        // a multiline draft. Derive the clip from the current layout instead.
        int diameter = (int)Math.Round(32 * dpi.DpiScaleX);
        int width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        int height = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
        // SetWindowRgn takes ownership only on success.
        if (region != 0 && SetWindowRgn(hwnd, region, true) == 0) DeleteObject(region);
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")]
    private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    private static bool SetAttribute(nint hwnd, int attribute, int value) =>
        DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int)) >= 0;

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetColorizationColor(out uint color, out bool opaqueBlend);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int bytes);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);
}
