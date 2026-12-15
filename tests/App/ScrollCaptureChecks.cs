using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class ScrollCaptureChecks
{
    internal static void Run()
    {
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
        Reject(() => ScrollCapture.Join(Strip(5000, 1, 0), Strip(1, 5000, 0), true), "pixel budget");
        Reject(() => ScrollCapture.Join(Strip(1, 20000, 0), Strip(1, 20000, 0), true), "edge budget");
    }
}
