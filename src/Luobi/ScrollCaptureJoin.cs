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
        private int lastStart;
        private Tile? tailTile, headTile;
        private int[]? hashes, bodyHashes;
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
            int height = last.PixelHeight;
            int gutter = Math.Min(24, last.PixelWidth / 14) * 3;
            bodyHashes ??= new int[height];
            hashes ??= tail.HashRows(last, 0, height, gutter, bodyHashes);
            var body = new int[height];
            var incoming = head.HashRows(next, 0, height, gutter, body);
            if (hashes.AsSpan().SequenceEqual(incoming))
            {
                Verify(last, next, tail, head, 0, 0, height);
                return false;
            }
            // A moving scrollbar can cross the header or footer. Identify
            // stationary bands from the interior before testing full rows.
            int top = bodyHashes.AsSpan().CommonPrefixLength(body);
            int end = height;
            while (end > top && bodyHashes[end - 1] == body[end - 1]) end--;
            int minimum = Math.Max(12, height / 8);
            if (end - top <= minimum) throw new OverlapException();
            int overlap = Locate(hashes.AsSpan(top, end - top), incoming.AsSpan(top, end - top), minimum);
            bool useGutter = overlap == 0 && gutter > 0;
            if (useGutter) overlap = Locate(bodyHashes.AsSpan(top, end - top), body.AsSpan(top, end - top), minimum);
            if (overlap == 0) throw new OverlapException();
            int added = end - top - overlap;
            Verify(last, next, tail, head, top + added, top, overlap, useGutter ? gutter : 0);
            Verify(last, next, tail, head, 0, 0, top, gutter);
            Verify(last, next, tail, head, end, end, height - end, gutter);
            // One initial header, one final footer. Keep the original height
            // invariant even if identical blank rows near a bar change the seam.
            int seam = Math.Clamp(lastStart, top, top + overlap - 1);
            int rows = added + seam - lastStart;
            if (rows <= 0) throw new OverlapException();
            PictureTools.CheckSize(next.PixelWidth, Height + added);
            // Commit only after all checks and the copy succeed. Failed views
            // must leave the previous image and cached row hashes usable.
            strips.Add(PictureTools.Crop(last, new Rect(0, lastStart, last.PixelWidth, rows)));
            lastStart = seam;
            Height += added;
            hashes = incoming;
            bodyHashes = body;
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
            Copy(result, last, lastStart, 0, top, tailTile!);
            result.Freeze();
            return result;
        }
    }

    private static int Locate(ReadOnlySpan<int> tail, ReadOnlySpan<int> head, int minimum)
    {
        int overlap = Match(tail, head, out int alternate);
        int reverse = Match(head, tail, out _);
        if (reverse >= Math.Max(overlap, minimum) && Varied(tail[..reverse])) throw new OverlapException();
        if (overlap < minimum || !Varied(head[..overlap])) return 0;
        // A very short competing pattern may indicate that the document has
        // jumped by a whole period. A stronger reverse match means scroll-up.
        if (Varied(head[..alternate]) ||
            (overlap * 2 <= tail.Length && tail.Slice(tail.Length - 2 * overlap, overlap).SequenceEqual(head[..overlap])))
            throw new OverlapException();
        return overlap;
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
        var head = other.HashRows(b, 0, count);
        int overlap = Match(tile.HashRows(a, a.PixelHeight - count, count), head, out int alternate);
        int minimum = Math.Max(12, count / 8);
        if (overlap != b.PixelHeight && (overlap < minimum || !Varied(head.AsSpan(0, overlap)) ||
            (alternate >= minimum && Varied(head.AsSpan(0, alternate))))) throw new OverlapException();
        Verify(a, b, tile, other, a.PixelHeight - overlap, 0, overlap);
        return overlap == b.PixelHeight ? original : Combine(a, b, true, overlap);
    }

    private static bool Varied(ReadOnlySpan<int> rows)
    {
        int changes = 0;
        for (int i = 1; i < rows.Length; i++)
            if (rows[i] != rows[i - 1] && ++changes >= 4) return true;
        return false;
    }

    private static int Match(ReadOnlySpan<int> tail, ReadOnlySpan<int> head, out int alternate)
    {
        int count = head.Length;
        // KMP finds a suffix of the existing image that is also a prefix of the new
        // frame. Reject repeated patterns rather than dropping uncertain content.
        static int Advance(int length, int row, int[] prefix, ReadOnlySpan<int> head)
        {
            while (length > 0 && head[length] != row) length = prefix[length - 1];
            return head[length] == row ? length + 1 : 0;
        }
        var prefix = new int[count];
        for (int i = 1; i < count; i++) prefix[i] = Advance(prefix[i - 1], head[i], prefix, head);
        int overlap = 0;
        foreach (int row in tail) overlap = Advance(overlap, row, prefix, head);
        alternate = overlap == 0 ? 0 : prefix[overlap - 1];
        return overlap;
    }

    private static void Verify(BitmapSource a, BitmapSource b, Tile tile, Tile other,
        int from, int to, int overlap, int gutter = 0)
    {
        // Row hashes only locate candidates. Verify all bytes before discarding any.
        int chunk = Math.Min(tile.Rows, other.Rows);
        int differences = 0;
        for (int y = 0; y < overlap; y += chunk)
        {
            int n = Math.Min(chunk, overlap - y);
            var left = tile.Read(a, from + y, n);
            var right = other.Read(b, to + y, n);
            if (left.SequenceEqual(right)) continue;
            if (gutter == 0) throw new OverlapException();
            for (int i = 0; i < n; i++)
            {
                int offset = i * tile.Stride, width = tile.Stride - gutter;
                if (!left.Slice(offset, width).SequenceEqual(right.Slice(offset, width))) throw new OverlapException();
                var aEdge = left.Slice(offset + width, gutter);
                var bEdge = right.Slice(offset + width, gutter);
                int changed = aEdge.CommonPrefixLength(bEdge);
                if (changed == gutter) continue;
                // Permit a solid scrollbar touching the right edge, never
                // arbitrary text, a cursor or a badge inside the strip.
                int first = changed - changed % 3;
                if (!aEdge[first..^3].SequenceEqual(aEdge[(first + 3)..]) ||
                    !bEdge[first..^3].SequenceEqual(bEdge[(first + 3)..])) throw new OverlapException();
                differences++;
            }
        }
        if (from != to && differences is > 0 and < 4) throw new OverlapException();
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

        internal int[] HashRows(BitmapSource source, int start, int count, int gutter = 0, int[]? body = null)
        {
            var hashes = new int[count];
            for (int y = 0; y < count; y += Rows)
            {
                int n = Math.Min(Rows, count - y);
                var pixels = Read(source, start + y, n);
                for (int i = 0; i < n; i++)
                {
                    var hash = new HashCode();
                    hash.AddBytes(pixels.Slice(i * Stride, Stride - gutter));
                    if (body != null) body[y + i] = hash.ToHashCode();
                    if (gutter != 0) hash.AddBytes(pixels.Slice((i + 1) * Stride - gutter, gutter));
                    hashes[y + i] = hash.ToHashCode();
                }
            }
            return hashes;
        }
    }
}
