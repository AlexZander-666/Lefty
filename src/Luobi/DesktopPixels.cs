using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static class DesktopPixels
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, ImageSize, X, Y, Used, Important;
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(nint dc, ref BitmapHeader info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int left, int top, uint operation);

    internal static BitmapSource Read(Rectangle area)
    {
        nint screen = GetDC(0);
        if (screen == 0) throw new InvalidOperationException();
        try { return Copy(screen, area); }
        finally { ReleaseDC(0, screen); }
    }

    internal static BitmapSource Copy(nint source, Rectangle area)
    {
        PictureTools.CheckSize(area.Width, area.Height);
        // Ask GDI for top-down BGR rows in the format also used by the stitcher.
        // Only WPF's immutable copy outlives this read. No GDI+ bitmap or LockBits pass.
        var info = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = area.Width,
            Height = -area.Height, Planes = 1, Bits = 24 };
        int stride = (area.Width * 3 + 3) & ~3;
        nint dc = CreateCompatibleDC(source);
        if (dc == 0) throw new InvalidOperationException();
        nint image = 0, previous = 0;
        try
        {
            image = CreateDIBSection(source, ref info, 0, out var data, 0, 0);
            if (image == 0 || data == 0) throw new Win32Exception();
            previous = SelectObject(dc, image);
            if (previous == 0) throw new InvalidOperationException();
            if (!BitBlt(dc, 0, 0, area.Width, area.Height, source, area.X, area.Y, 0x00cc0020))
                throw new Win32Exception();
            if (!GdiFlush()) throw new InvalidOperationException();
            var result = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr24,
                null, data, checked(stride * area.Height), stride);
            result.Freeze();
            return result;
        }
        finally
        {
            if (previous != 0) SelectObject(dc, previous);
            DeleteDC(dc);
            if (image != 0) DeleteObject(image);
        }
    }
}
