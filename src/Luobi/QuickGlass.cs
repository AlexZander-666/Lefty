using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Luobi;

internal partial class Quick
{
    internal bool Acrylic { get; private set; }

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

    [DllImport("Lefty.Windows.dll", ExactSpelling = true)]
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
            SetAttribute(hwnd, 33, 1); // The clip below owns the stepped corners.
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
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        // The HWND can still have its previous dimensions while WPF grows
        // a multiline draft. Derive the clip from the current layout instead.
        int width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        int height = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        int s = (int)Math.Round(4 * dpi.DpiScaleX);
        if (width < 4*s || height < 4*s) return;
        System.Drawing.Point[] points =
        [
            new(2*s,0),new(width-2*s,0),new(width-2*s,s),new(width-s,s),new(width-s,2*s),new(width,2*s),
            new(width,height-2*s),new(width-s,height-2*s),new(width-s,height-s),new(width-2*s,height-s),
            new(width-2*s,height),new(2*s,height),new(2*s,height-s),new(s,height-s),new(s,height-2*s),
            new(0,height-2*s),new(0,2*s),new(s,2*s),new(s,s),new(2*s,s)
        ];
        var region = CreatePolygonRgn(points,points.Length,1);
        // SetWindowRgn takes ownership only on success.
        if (region != 0 && SetWindowRgn(hwnd, region, true) == 0) DeleteObject(region);
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreatePolygonRgn(System.Drawing.Point[] points,int count,int fillMode);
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
