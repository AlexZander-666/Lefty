using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

// All coordinates here are physical screen pixels. Only the preview is scaled to
// the WPF selector. A completed crop owns its pixels independently of the desktop.
internal sealed class FrozenDesktop
{
    private readonly Rectangle bounds;
    private readonly List<(Rectangle Area, BitmapSource Pixels)> tiles = new();
    internal Brush Preview { get; }

    internal static FrozenDesktop Capture(Rectangle bounds, Func<Rectangle, BitmapSource> read, int tileSize = 0) =>
        new(bounds, read, Plan(bounds, tileSize));

    internal static List<Rectangle> Plan(Rectangle bounds, int tileSize = 0)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) throw new ArgumentOutOfRangeException(nameof(bounds));
        // Prefer balanced strips spanning the short edge. Fewer calls to CopyFromScreen
        // reduce the time between the first and last samples of a multi-display frame.
        int width = tileSize, height = tileSize;
        if (tileSize <= 0)
        {
            const int pixels = 24_000_000;
            int across = Math.Max(bounds.Width, bounds.Height);
            int along = Math.Min(32767, Math.Min(bounds.Width, bounds.Height));
            int limit = Math.Min(32767, pixels / along);
            int count = 1 + (across - 1) / limit;
            int strip = 1 + (across - 1) / count;
            (width, height) = bounds.Width >= bounds.Height ? (strip, along) : (along, strip);
        }
        var plan = new List<Rectangle>();
        for (int y = bounds.Top; y < bounds.Bottom; y += height)
        for (int x = bounds.Left; x < bounds.Right; x += width)
            plan.Add(new Rectangle(x, y, Math.Min(width, bounds.Right - x), Math.Min(height, bounds.Bottom - y)));
        return plan;
    }

    private FrozenDesktop(Rectangle bounds, Func<Rectangle, BitmapSource> read, List<Rectangle> plan)
    {
        this.bounds = bounds;
        foreach (var area in plan)
        {
            var pixels = read(area);
            if (pixels.PixelWidth != area.Width || pixels.PixelHeight != area.Height ||
                pixels.Format != PixelFormats.Bgr24 || !pixels.IsFrozen)
                throw new InvalidOperationException();
            tiles.Add((area, pixels));
        }
        if (tiles.Count == 1)
            Preview = new ImageBrush(tiles[0].Pixels) { Stretch = Stretch.Fill };
        else
        {
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open())
            {
                foreach (var (area, pixels) in tiles)
                    dc.DrawImage(pixels, new Rect(area.Left - bounds.Left, area.Top - bounds.Top, area.Width, area.Height));
            }
            Preview = new DrawingBrush(drawing) { Stretch = Stretch.Fill };
        }
        Preview.Freeze();
    }

    internal BitmapSource Crop(Rectangle area)
    {
        if (!bounds.Contains(area)) throw new ArgumentOutOfRangeException(nameof(area));
        PictureTools.CheckSize(area.Width, area.Height);
        if (area == bounds && tiles.Count == 1 && tiles[0].Pixels is { DpiX: 96, DpiY: 96 } full)
            return full;
        // Copy directly to the independent output. No second full-size array or reference to
        // off-selection pixels survives in a pin, OCR task or clipboard image.
        var result = new WriteableBitmap(area.Width, area.Height, 96, 96, PixelFormats.Bgr24, null);
        result.Lock();
        try
        {
            int stride = result.BackBufferStride;
            foreach (var (tile, pixels) in tiles)
            {
                var hit = Rectangle.Intersect(tile, area);
                if (hit.Width <= 0 || hit.Height <= 0) continue;
                int offset = (hit.Top - area.Top) * stride + (hit.Left - area.Left) * 3;
                pixels.CopyPixels(new Int32Rect(hit.Left - tile.Left, hit.Top - tile.Top, hit.Width, hit.Height),
                    result.BackBuffer + offset, stride * area.Height - offset, stride);
            }
            result.AddDirtyRect(new Int32Rect(0, 0, area.Width, area.Height));
        }
        finally { result.Unlock(); }
        result.Freeze();
        return result;
    }
}
