using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class Checks
{
    internal static void CheckFrozenDesktop()
    {
        var screen = new Rectangle(-32, -18, 64, 36);
        int reads = 0;
        byte generation = 7;
        BitmapSource Read(Rectangle bounds)
        {
            reads++;
            int stride = bounds.Width * 3;
            var pixels = new byte[bounds.Height * stride];
            for (int y = 0; y < bounds.Height; y++)
            for (int x = 0; x < bounds.Width; x++)
            {
                int i = y * stride + x * 3;
                pixels[i] = (byte)(bounds.Left - screen.Left + x);
                pixels[i + 1] = (byte)(bounds.Top - screen.Top + y);
                pixels[i + 2] = generation;
            }
            var frame = BitmapSource.Create(bounds.Width, bounds.Height, 144, 144,
                PixelFormats.Bgr24, null, pixels, stride);
            frame.Freeze();
            return frame;
        }

        var desktop = FrozenDesktop.Capture(screen, Read, tileSize: 16);
        generation++;
        var area = new Rectangle(-11, -6, 25, 19);
        var crop = desktop.Crop(area);
        var bytes = new byte[area.Width * area.Height * 3];
        crop.CopyPixels(bytes, area.Width * 3, 0);
        bool exact = true;
        for (int y = 0; y < area.Height; y++)
        for (int x = 0; x < area.Width; x++)
        {
            int i = (y * area.Width + x) * 3;
            exact &= bytes[i] == x + 21 && bytes[i + 1] == y + 12 && bytes[i + 2] == 7;
        }
        Expect(exact && reads == 12 && crop.IsFrozen && crop.DpiX == 96 && crop.PixelWidth == 25 && crop.PixelHeight == 19,
            "frozen selection keeps the initial frame across tile boundaries, negative coordinates and 150% DPI");

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawRectangle(desktop.Preview, null, new Rect(0, 0, screen.Width / 1.5, screen.Height / 1.5));
        var preview = new RenderTargetBitmap(screen.Width, screen.Height, 144, 144, PixelFormats.Pbgra32);
        preview.Render(visual);
        var sample = new byte[4];
        preview.CopyPixels(new Int32Rect(21, 12, 1, 1), sample, 4, 0);
        Expect(sample[0] == bytes[0] && sample[1] == bytes[1] && sample[2] == bytes[2] && sample[3] == 255,
            "the 150% DPI selector preview and the copied selection show the same pixels");

        var refreshed = FrozenDesktop.Capture(screen, Read);
        Expect(refreshed.Preview is ImageBrush { IsFrozen: true, ImageSource: BitmapSource },
            "a single frozen view uses the source image directly without a drawing layer");
        refreshed.Crop(area).CopyPixels(bytes, area.Width * 3, 0);
        Expect(reads == 13 && bytes[2] == 8, "a deliberate refresh captures a new desktop only once");
        var single = refreshed.Crop(screen);
        Expect(single.DpiX == 96 && single.DpiY == 96 && single.IsFrozen && single.Format == PixelFormats.Bgr24,
            "full-display output uses physical pixel dimensions even at fractional DPI");
        var full = FrozenDesktop.Capture(screen, _ => single);
        Expect(ReferenceEquals(full.Crop(screen), single), "a full 96 DPI image is already self-contained");
        var tiny = desktop.Crop(new Rectangle(-1, -3, 7, 6));
        var last = new byte[3];
        tiny.CopyPixels(new Int32Rect(6, 5, 1, 1), last, 3, 0);
        Expect(last[0] == 37 && last[1] == 20 && last[2] == 7,
            "an odd-width crop crossing four tiles keeps its final pixel");
        bool rejected = false;
        try { desktop.Crop(new Rectangle(screen.Left - 1, screen.Top, 20, 10)); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Expect(rejected, "a selection outside the frozen desktop never falls back to live pixels");
        foreach (var bounds in new[] { new Rectangle(-3840, -2160, 7680, 4320),
            new Rectangle(-3840, 0, 11520, 2160), new Rectangle(0, -3840, 2160, 11520) })
        {
            var tiles = FrozenDesktop.Plan(bounds);
            Expect(tiles.Count == 2 && Rectangle.Union(tiles[0], tiles[1]) == bounds &&
                !tiles[0].IntersectsWith(tiles[1]) && tiles.TrueForAll(t => (long)t.Width * t.Height <= 24_000_000),
                "large display layouts use two complete non-overlapping reads within budget");
        }
    }
}
