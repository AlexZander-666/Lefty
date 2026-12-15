using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class ScrollCapture
{
    private sealed class OverlapException : InvalidOperationException { }

    // Snip.Read always returns an equally sized, frozen Bgr24 frame. Only the last
    // view can overlap the next one. Detach its unique prefix after each match,
    // then assemble all rows once instead of recopying the long image every time.
    internal sealed class Sequence
    {
        private readonly List<BitmapSource> strips = new();
        private BitmapSource last;
        private Tile? tailTile, headTile;
        private int[]? hashes;
        internal int Height { get; private set; }

        internal Sequence(BitmapSource first)
        {
            PictureTools.CheckSize(first.PixelWidth, first.PixelHeight);
            if (first.Format != PixelFormats.Bgr24 || !first.IsFrozen) throw new InvalidOperationException();
            last = first;
            Height = first.PixelHeight;
        }

        internal bool Append(BitmapSource next)
        {
            if (next.PixelWidth != last.PixelWidth || next.PixelHeight != last.PixelHeight ||
                next.Format != last.Format || !next.IsFrozen) throw new OverlapException();
            var tail = tailTile ??= new Tile(last);
            var head = headTile ??= new Tile(next);
            hashes ??= tail.HashRows(last, 0, last.PixelHeight);
            var incoming = head.HashRows(next, 0, next.PixelHeight);
            int overlap = FindOverlap(last, next, tail, head, hashes, incoming);
            int added = next.PixelHeight - overlap;
            if (added == 0) return false;
            PictureTools.CheckSize(next.PixelWidth, Height + added);
            // Commit only after all checks and the copy succeed. Failed views
            // must leave the previous image and cached row hashes usable.
            strips.Add(PictureTools.Crop(last, new Rect(0, 0, last.PixelWidth, added)));
            Height += added;
            hashes = incoming;
            last = next;
            return true;
        }

        internal BitmapSource Build()
        {
            if (strips.Count == 0) return last;
            var result = new WriteableBitmap(last.PixelWidth, Height, 96, 96, last.Format, null);
            int top = 0;
            foreach (var strip in strips)
            {
                Copy(result, strip, 0, 0, top, tailTile!);
                top += strip.PixelHeight;
            }
            Copy(result, last, 0, 0, top, tailTile!);
            result.Freeze();
            return result;
        }
    }

    internal static BitmapSource Join(BitmapSource a, BitmapSource b, bool vertical) =>
        Combine(a, b, vertical, 0);

    internal static BitmapSource JoinOverlap(BitmapSource a, BitmapSource b)
    {
        if (a.PixelWidth != b.PixelWidth) throw new OverlapException();
        PictureTools.CheckSize(a.PixelWidth, a.PixelHeight);
        PictureTools.CheckSize(b.PixelWidth, b.PixelHeight);
        int count = Math.Min(a.PixelHeight, b.PixelHeight);
        var original = a;
        var format = Format(a, b);
        a = ConvertTo(a, format);
        b = ConvertTo(b, format);
        var tile = new Tile(a);
        var other = new Tile(b);
        int overlap = FindOverlap(a, b, tile, other, tile.HashRows(a, a.PixelHeight - count, count),
            other.HashRows(b, 0, count));
        return overlap == b.PixelHeight ? original : Combine(a, b, true, overlap);
    }

    private static int FindOverlap(BitmapSource a, BitmapSource b, Tile tile, Tile other, int[] tail, int[] head)
    {
        int count = head.Length;
        // KMP finds a suffix of the existing image that is also a prefix of the new
        // frame. Reject repeated patterns rather than dropping uncertain content.
        int Advance(int length, int row, int[] prefix)
        {
            while (length > 0 && head[length] != row) length = prefix[length - 1];
            return head[length] == row ? length + 1 : 0;
        }
        var prefix = new int[count];
        for (int i = 1; i < count; i++) prefix[i] = Advance(prefix[i - 1], head[i], prefix);
        int overlap = 0;
        foreach (int row in tail) overlap = Advance(overlap, row, prefix);
        if (overlap != b.PixelHeight)
        {
            // Blank leading/trailing margins may coincide. Only a second
            // informative match makes the seam ambiguous.
            bool Informative(int rows)
            {
                if (rows < Math.Max(12, count / 8)) return false;
                int changes = 0;
                for (int i = 1; i < rows; i++)
                    if (head[i] != head[i - 1] && ++changes >= 4) return true;
                return false;
            }
            if (!Informative(overlap) || Informative(prefix[overlap - 1])) throw new OverlapException();
        }

        // Row hashes only locate candidates. Verify all bytes before discarding any.
        int chunk = Math.Min(tile.Rows, other.Rows);
        for (int y = 0; y < overlap; y += chunk)
        {
            int n = Math.Min(chunk, overlap - y);
            if (!tile.Read(a, a.PixelHeight - overlap + y, n).SequenceEqual(other.Read(b, y, n)))
                throw new OverlapException();
        }
        return overlap;
    }

    private static PixelFormat Format(BitmapSource a, BitmapSource b) =>
        a.Format == PixelFormats.Bgr24 && b.Format == PixelFormats.Bgr24 ? PixelFormats.Bgr24 : PixelFormats.Pbgra32;

    private static BitmapSource ConvertTo(BitmapSource source, PixelFormat format) =>
        source.Format == format ? source : new FormatConvertedBitmap(source, format, null, 0);

    private static BitmapSource Combine(BitmapSource a, BitmapSource b, bool vertical, int skip)
    {
        PictureTools.CheckSize(a.PixelWidth, a.PixelHeight);
        PictureTools.CheckSize(b.PixelWidth, b.PixelHeight);
        int width = vertical ? Math.Max(a.PixelWidth, b.PixelWidth) : a.PixelWidth + b.PixelWidth;
        int height = vertical ? a.PixelHeight + b.PixelHeight - skip : Math.Max(a.PixelHeight, b.PixelHeight);
        PictureTools.CheckSize(width, height);
        bool padding = vertical ? a.PixelWidth != b.PixelWidth : a.PixelHeight != b.PixelHeight;
        var format = padding ? PixelFormats.Pbgra32 : Format(a, b);
        var result = new WriteableBitmap(width, height, 96, 96, format, null);
        a = ConvertTo(a, format);
        b = ConvertTo(b, format);
        Copy(result, a, 0, 0, 0, new Tile(a));
        Copy(result, b, skip, vertical ? 0 : a.PixelWidth, vertical ? a.PixelHeight : 0, new Tile(b));
        result.Freeze();
        return result;
    }

    private static void Copy(WriteableBitmap result, BitmapSource source, int start, int left, int top, Tile tile)
    {
        for (int y = start; y < source.PixelHeight; y += tile.Rows)
        {
            int n = Math.Min(tile.Rows, source.PixelHeight - y);
            tile.Read(source, y, n);
            result.WritePixels(new Int32Rect(0, 0, source.PixelWidth, n), tile.Bytes, tile.Stride,
                left, top + y - start);
        }
    }

    // Keep scratch space independent of the long image's total height.
    private sealed class Tile
    {
        internal readonly int Stride;
        internal readonly int Rows;
        internal readonly byte[] Bytes;

        internal Tile(BitmapSource source)
        {
            Stride = source.PixelWidth * (source.Format.BitsPerPixel / 8);
            Rows = Math.Min(source.PixelHeight, Math.Max(1, (64 * 1024) / Stride));
            Bytes = new byte[Rows * Stride];
        }

        internal ReadOnlySpan<byte> Read(BitmapSource source, int top, int count)
        {
            source.CopyPixels(new Int32Rect(0, top, source.PixelWidth, count), Bytes, Stride, 0);
            return Bytes.AsSpan(0, count * Stride);
        }

        internal int[] HashRows(BitmapSource source, int start, int count)
        {
            var hashes = new int[count];
            for (int y = 0; y < count; y += Rows)
            {
                int n = Math.Min(Rows, count - y);
                var pixels = Read(source, start + y, n);
                for (int i = 0; i < n; i++)
                {
                    var hash = new HashCode();
                    hash.AddBytes(pixels.Slice(i * Stride, Stride));
                    hashes[y + i] = hash.ToHashCode();
                }
            }
            return hashes;
        }
    }
}
