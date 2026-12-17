using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

// The selection is in physical desktop pixels. The transparent HWND has no
// input controls, focus, taskbar entry or WPF owner to activate on shutdown.
internal sealed class CaptureFrame : IDisposable
{
    private const int Transparent = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000, Layered = 0x80000;
    private const int Border = 3;
    private readonly HwndSource source;
    private readonly DrawingVisual visual = new();
    private readonly Rectangle bounds;
    private readonly bool excluded;
    internal nint Handle { get; }
    internal bool IsPassive => (GetWindowLongW(Handle, -20) & (Transparent | NoActivate | Layered)) ==
        (Transparent | NoActivate | Layered);

    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint hwnd, uint affinity);
    internal static bool Exclude(nint hwnd) => SetWindowDisplayAffinity(hwnd, 0x11);

    internal static Rectangle OuterBounds(Rectangle area, Rectangle screen)
    {
        // Keep edges on-screen when a selection touches the monitor edge.
        // A selection spanning several monitors must never be cropped to one.
        var extent = Rectangle.Union(area, screen);
        return Rectangle.Intersect(Rectangle.Inflate(area, Border, Border), extent);
    }

    internal static CaptureFrame Show(Rectangle area) =>
        new(area, OuterBounds(area, Forms.Screen.FromRectangle(area).Bounds));

    private CaptureFrame(Rectangle area, Rectangle outer)
    {
        bounds = outer;
        var parameters = new HwndSourceParameters("Lefty capture frame", bounds.Width, bounds.Height)
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP
            ExtendedWindowStyle = Transparent | NoActivate | ToolWindow,
            UsesPerPixelOpacity = true, PositionX = bounds.Left, PositionY = bounds.Top
        };
        source = new HwndSource(parameters);
        try
        {
            Handle = source.Handle;
            source.SizeToContent = SizeToContent.Manual;
            source.RootVisual = visual;
            excluded = Exclude(Handle);
            // Without compositor exclusion, draw only if every painted pixel
            // lies outside the selected image. Never risk encoding the outline.
            if (!IsPassive || (!excluded && bounds != Rectangle.Inflate(area, Border, Border)) ||
                !Native.SetWindowPos(Handle, -1, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x50))
                throw new InvalidOperationException();
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    internal void Update(Color color, string label)
    {
        if (source.IsDisposed) return;
        using var dc = visual.RenderOpen();
        var transform = source.CompositionTarget!.TransformFromDevice;
        dc.PushTransform(new MatrixTransform(transform));
        double w = bounds.Width, h = bounds.Height;
        var accent = new SolidColorBrush(PictureTools.FrameGray(color));
        // Strokes are centered, so inset by half their width in device pixels.
        dc.DrawRectangle(null, new Pen(Brushes.Black, Border),
            new Rect(1.5, 1.5, Math.Max(0, w - 3), Math.Max(0, h - 3)));
        dc.DrawRectangle(null, new Pen(accent, 2),
            new Rect(1, 1, Math.Max(0, w - 2), Math.Max(0, h - 2)));
        if (excluded && w > 80 && h > 54 && label.Length > 0)
        {
            var text = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI, Microsoft YaHei UI"), 13 / transform.M11, Brushes.White, 1);
            double width = Math.Ceiling(text.Width) + 26, height = Math.Ceiling(text.Height) + 10;
            if (width + 16 <= w && height + 16 <= h)
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(225, 27, 27, 27)), null,
                    new Rect(8, 8, width, height), 6, 6);
                dc.DrawEllipse(accent, null, new Point(17, 8 + height / 2), 3, 3);
                dc.DrawText(text, new Point(25, 13));
            }
        }
        dc.Pop();
    }

    public void Dispose()
    {
        if (!source.IsDisposed) source.Dispose();
    }
}
