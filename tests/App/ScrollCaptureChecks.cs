using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static class ScrollCaptureChecks
{
    internal static async Task Run()
    {
        ScrollCaptureJoinChecks.Run();
        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Scroll capture: " + name);
        }
        static void Reject(Action operation, string name)
        {
            try { operation(); }
            catch (Exception e) when (e is InvalidOperationException or System.IO.InvalidDataException) { return; }
            throw new InvalidOperationException("Scroll capture should reject " + name);
        }
        static BitmapSource Strip(int width, int height, int start, int period = 251)
        {
            var bytes = new byte[width * height * 3];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int value = (start + y + x) % period;
                    int offset = 3 * (width * y + x);
                    bytes[offset] = (byte)value;
                    bytes[offset + 1] = (byte)(value >> 8);
                }
            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, bytes, width * 3);
            source.Freeze();
            return source;
        }
        static byte Blue(BitmapSource source, int x, int y)
        {
            var bytes = new byte[4];
            source.CopyPixels(new Int32Rect(x, y, 1, 1), bytes, 4, 0);
            return bytes[0];
        }

        var first = Strip(17, 81, 0);
        var next = Strip(17, 81, 46);
        var merged = ScrollCapture.JoinOverlap(first, next);
        Require(merged.IsFrozen && merged.PixelWidth == 17 && merged.PixelHeight == 127, "overlap dimensions");
        for (int y = 0; y < 127; y++)
            Require(Blue(merged, 16, y) == y + 16, "pixel continuity");
        Require(ScrollCapture.JoinOverlap(merged, next) == merged, "duplicate frame");
        var third = ScrollCapture.JoinOverlap(merged, Strip(17, 81, 103));
        Require(third.PixelHeight == 184 && Blue(third, 0, 183) == 183, "third frame");
        var sequence = new ScrollCapture.Sequence(first);
        Require(sequence.Build() == first && !sequence.Append(first), "single view and duplicate");
        Require(sequence.Append(next) && !sequence.Append(next), "append once");
        Require(sequence.LatestStrip is { IsFrozen: true, PixelHeight: 46 } prefix &&
            prefix is not WriteableBitmap && prefix is not CroppedBitmap && prefix.Format == PixelFormats.Bgr24 &&
            Blue(prefix, 16, 45) == 61, "preview owns detached odd-width pixels without a writable render surface");
        Reject(() => sequence.Append(Strip(17, 81, 150)), "bad view mid-sequence");
        Require(sequence.Height == 127 && sequence.Append(Strip(17, 81, 103)), "retry after failed match");
        var complete = Task.Run(sequence.Build).GetAwaiter().GetResult();
        Require(complete.IsFrozen && complete.PixelHeight == 184 && complete.Format == first.Format,
            "frozen multi-view result");
        for (int y = 0; y < complete.PixelHeight; y++)
            Require(Blue(complete, 16, y) == y + 16, "multi-view continuity");
        var wide = Strip(2049, 235, 0);
        var wideNext = Strip(2049, 235, 102);
        var tiled = Task.Run(() => ScrollCapture.JoinOverlap(wide, wideNext)).GetAwaiter().GetResult();
        Require(tiled.PixelHeight == 337 && tiled.IsFrozen && Blue(tiled, 2048, 336) == (2048 + 336) % 251,
            "cross-thread join spanning multiple scratch tiles");
        var large = new ScrollCapture.Sequence(wide);
        for (int i = 1; i <= 10; i++)
        {
            int start = i * 102;
            Require(Task.Run(() => large.Append(Strip(2049, 235, start))).GetAwaiter().GetResult(),
                "append across worker threads");
        }
        var joined = large.Build();
        Require(joined.PixelHeight == 1255, "long sequence height");
        for (int y = 0; y < joined.PixelHeight; y++)
            Require(Blue(joined, 2048, y) == (2048 + y) % 251, "long sequence continuity");
        static BitmapSource Tall(int index) => Strip(6, 4096, index * 3072, 65536);
        var limited = new ScrollCapture.Sequence(Tall(0));
        for (int i = 1; i <= 9; i++) Require(limited.Append(Tall(i)), "approach edge budget");
        try
        {
            limited.Append(Tall(10));
            throw new InvalidOperationException("Scroll capture should reject oversized sequence");
        }
        catch (System.IO.InvalidDataException) { }
        var retained = limited.Build();
        Require(retained.PixelHeight == 31744 && Blue(retained, 0, 31743) == 255 && !limited.Append(Tall(9)),
            "keep valid frames and cached hashes after edge limit");
        var converted = new FormatConvertedBitmap(next, PixelFormats.Bgra32, null, 0);
        var mixed = ScrollCapture.JoinOverlap(first, converted);
        Require(mixed.IsFrozen && mixed.PixelHeight == 127 && Blue(mixed, 9, 126) == 135, "mixed pixel formats");
        var margin = Strip(17, 18, 0, 1);
        var paragraph = ScrollCapture.Join(ScrollCapture.Join(margin, Strip(17, 23, 101), true), margin, true);
        var before = ScrollCapture.Join(first, paragraph, true);
        var after = ScrollCapture.Join(paragraph, next, true);
        Require(ScrollCapture.JoinOverlap(before, after).PixelHeight == 221, "ignore blank competing margins");
        Reject(() => ScrollCapture.JoinOverlap(ScrollCapture.Join(first, margin, true),
            ScrollCapture.Join(margin, next, true)), "blank overlap");
        var small = Strip(3, 2, 190);
        var down = ScrollCapture.Join(first, small, true);
        Require(down.PixelWidth == 17 && down.PixelHeight == 83 && Blue(down, 2, 82) == 193, "vertical join");
        var right = ScrollCapture.Join(small, first, false);
        Require(right.PixelWidth == 20 && right.PixelHeight == 81 && Blue(right, 19, 80) == 96, "horizontal join");
        var padding = new byte[4];
        right.CopyPixels(new Int32Rect(0, 10, 1, 1), padding, 4, 0);
        Require(right.Format == PixelFormats.Pbgra32 && padding[3] == 0, "transparent padding");
        Reject(() => ScrollCapture.JoinOverlap(first, small), "different widths");
        Reject(() => ScrollCapture.JoinOverlap(first, Strip(17, 81, 105)), "missing overlap");
        Reject(() => ScrollCapture.JoinOverlap(first, Strip(17, 81, 74)), "weak overlap");
        Reject(() => ScrollCapture.JoinOverlap(Strip(17, 81, 0, 6), Strip(17, 81, 2, 6)), "ambiguous pattern");
        Reject(() => ScrollCapture.JoinOverlap(Strip(17, 120, 0, 100), Strip(17, 120, 125, 100)),
            "a shorter reverse overlap exposes a skipped period");
        Reject(() => ScrollCapture.Join(Strip(5000, 1, 0), Strip(1, 5000, 0), true), "pixel budget");
        Reject(() => ScrollCapture.Join(Strip(1, 20000, 0), Strip(1, 20000, 0), true), "edge budget");

        // A viewport with persistent toolbars and a narrow scrollbar. The two
        // bars intentionally look alike, so matching only their rows is unsafe.
        static BitmapSource View(int start, int top, int bottom, bool scrollbar = false,
            bool cards = false, int changed = -1, string variant = "")
        {
            const int w = 160, h = 120;
            var bytes = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int row = start + y;
                if (cards && row is >= 80 and < 120) row = 80 + row % 20;
                if (y < top) row = 5000 + y;
                if (y >= h - bottom) row = 5000 + y + bottom - h;
                if (scrollbar && x >= w - 6) row = 3000 + y + start * 3;
                if (variant == "reverse" && x < w - 8) row %= h;
                if (variant == "edge text" && start > 0 && y is >= 8 and < 18 && x is >= 150 and <= 152) row += 600;
                if (x >= w - 6 && variant is "hover" or "middle")
                {
                    bool thumb = variant == "middle" ? (start == 0 ? y < 20 : y is >= 44 and < 64) :
                        (start == 0 ? y < 80 : y >= 40);
                    row = !thumb ? 8000 : start == 0 ? 7000 : 7100;
                }
                int offset = (y * w + x) * 3;
                bytes[offset] = (byte)row;
                bytes[offset + 1] = (byte)(row >> 8);
                bytes[offset + 2] = (byte)(y == changed && x == 66 ? 1 : 0);
            }
            var frame = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, bytes, w * 3);
            frame.Freeze();
            return frame;
        }
        foreach (var (top, bottom, rail) in new[] { (16,16,false), (10,9,false), (0,0,true), (10,9,true) })
        {
            var pages = new ScrollCapture.Sequence(View(0, top, bottom, rail));
            Require(pages.Append(View(60, top, bottom, rail)) && pages.Height == 180,
                "do not match the footer to the header");
            Require(!pages.Append(View(60, top, bottom, rail)), "skip identical view with fixed controls");
            Reject(() => pages.Append(View(280, top, bottom, rail)), "disconnected middle with matching bars");
            Require(pages.Height == 180 && pages.Append(View(118, top, bottom, rail)) &&
                pages.Append(View(120, top, bottom, rail)), "retry then small final movement");
            var final = pages.Build();
            Require(final.PixelHeight == 240, "fixed bars appear only once");
            var all = new byte[240 * 160 * 3];
            final.CopyPixels(all, 160 * 3, 0);
            for (int y = 0; y < 240; y++)
            for (int x = 0; x < (rail ? 154 : 160); x++)
            {
                int actual = (y * 160 + x) * 3;
                int expected = y < top ? 5000 + y : y >= 240 - bottom ? 5000 + y + bottom - 240 : y;
                Require(all[actual] + (all[actual+1] << 8) == expected && all[actual+2] == 0,
                    "every body pixel survives fixed bars and retry");
            }
        }
        Reject(() => new ScrollCapture.Sequence(Strip(17,120,0,80)).Append(Strip(17,120,110,80)),
            "repetition masks an insufficient overlap");
        Reject(() => new ScrollCapture.Sequence(Strip(17,120,0,120)).Append(Strip(17,120,90,120)),
            "stronger reverse scroll match");
        Reject(() => new ScrollCapture.Sequence(View(0,0,0,true,true)).Append(View(80,0,0,true,true,27)),
            "one changed row cannot turn repeated cards into a short seam");
        Reject(() => new ScrollCapture.Sequence(View(0,0,0)).Append(View(80,0,0,changed:27)),
            "a changed body pixel cannot be silently discarded");
        foreach (string mode in new[] { "hover", "middle" })
        {
            var page = new ScrollCapture.Sequence(View(0,16,16,variant:mode));
            Require(page.Append(View(60,16,16,variant:mode)) && page.Height == 180,
                "moving scrollbar cannot turn a fixed footer into a duplicate header");
        }
        Reject(() => new ScrollCapture.Sequence(View(120,0,0,variant:"reverse")).Append(View(40,0,0,variant:"reverse")),
            "never ignore the line numbers proving a reverse scroll");
        Reject(() => new ScrollCapture.Sequence(View(0,0,0,variant:"edge text")).Append(View(60,0,0,variant:"edge text")),
            "text near the edge is not a scrollbar");

        // A compact spinner on a stationary, otherwise textured document
        // does not replace the reference for the next real scroll.
        static BitmapSource SmallUpdate(int offset, int span)
        {
            const int w = 160, h = 96;
            var data = new byte[w*h*3];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int p = (y*w+x)*3;
                data[p] = (byte)(y+offset);
                if (y is >= 42 and < 54 && x >= 70 && x < 70+span) data[p+2] = 252;
            }
            var bitmap = BitmapSource.Create(w,h,96,96,PixelFormats.Bgr24,null,data,3*w);
            bitmap.Freeze();
            return bitmap;
        }
        var original = SmallUpdate(0,0);
        var changing = new ScrollCapture.Sequence(original);
        Reject(() => changing.Append(SmallUpdate(0,80)), "a broad changed region cannot count as an idle frame");
        Require(!changing.Append(SmallUpdate(0,16)) && changing.Build() == original &&
            changing.Append(SmallUpdate(48,0)) && changing.Height == 144,
            "a small local refresh keeps the stationary reference for the next wheel step");

        foreach (bool english in new[] { false, true })
        {
            var overlay = new Snip(new Rectangle(40,40,480,320), english) { ShowActivated = false, Opacity = 0 };
            try
            {
                overlay.Show();
                var area = new Rectangle(50,65,190,120);
                overlay.SelectArea(area);
                var canvas = ((Grid)overlay.Content).Children.OfType<Canvas>().Single();
                var tools = (WrapPanel)canvas.Children.OfType<Border>().Single().Child;
                var scroll = tools.Children.OfType<Button>().Single(b => b.Tag is Feature.Scroll);
                if (english) scroll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else
                {
                    // A routed synthetic S still inherits the physical keyboard's
                    // modifiers. Never turn the fixture into a Ctrl+S save.
                    for (int n = 0; n < 50 && Keyboard.Modifiers != ModifierKeys.None; ++n)
                        await Task.Delay(20);
                    Require(Keyboard.Modifiers == ModifierKeys.None, "fixture requires an unmodified S");
                    overlay.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(overlay)!, 0, Key.S)
                        { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                }
                Require(overlay.Choice == new CaptureArea(area, CaptureMode.Scroll, Feature.Scroll) && !overlay.IsVisible,
                    "start scrolling from an existing selection without redrawing it");
            }
            finally { if (overlay.IsVisible) overlay.Close(); }
        }

        var work = new Rectangle(-1280, -120, 1280, 800);
        var bar = new Rectangle(-460, 560, 338, 160);
        foreach (var selection in new[] { new Rectangle(-1280, -120, 937, 800),
            new Rectangle(-942, -120, 942, 800), new Rectangle(-1280, -120, 1280, 640) })
        {
            var placed = ScrollCapture.PlaceControls(selection, work, bar, false);
            Require(work.Contains(placed) && !selection.IntersectsWith(placed),
                "use available space even when the preferred gap does not fit");
        }
        var moved = ScrollCapture.PlaceControls(work, work, bar, true);
        Require(moved.Left == bar.Left && moved.Bottom == work.Bottom, "keep dragged controls reachable after resize");

        var region = new Rectangle(40, 40, 17, 81);
        int reads = 0;
        BitmapSource Read(Rectangle selected)
        {
            ++reads;
            if (selected != region) throw new InvalidOperationException();
            return reads switch { 1 => first, 2 => throw new InvalidOperationException(), _ => next };
        }
        var result = ScrollCapture.RunAsync(region, Appearance.Default with { English = true }, Read);
        try
        {
            var window = Application.Current.Windows.OfType<ScrollCapture.Session>().Single();
            bool hidden = false;
            window.IsVisibleChanged += (_, _) => hidden |= !window.IsVisible;
            for (int n = 0; n < 150 && window.Views < 2; n++) await Task.Delay(20);
            Require(window.Views == 2 && reads >= 3 && !hidden && window.Opacity == 1,
                "automatic retry keeps the same preview window after a failed read");
            window.Finish();
            Require((await result.WaitAsync(TimeSpan.FromSeconds(3)))?.PixelHeight == 127,
                "finish after a failed read retains earlier views");
            int beforeCancel = reads;
            var cancelled = ScrollCapture.RunAsync(region, Appearance.Default, Read);
            ScrollCapture.StopAll();
            await Task.Delay(180);
            Require(await cancelled == null && reads == beforeCancel, "cancel pending read without resurrection");
        }
        finally { ScrollCapture.StopAll(); }
    }
}
