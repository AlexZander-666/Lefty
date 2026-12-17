using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class ScrollCapture
{
    private sealed class OverlapException : InvalidOperationException { }

    // A transient blank frame after the selector closes would otherwise
    // anchor the entire session to an image with no matchable rows.
    internal static bool EmptyFrame(BitmapSource frame)
    {
        if (frame.Format != PixelFormats.Bgr24 || !frame.IsFrozen) return true;
        var tile = new Tile(frame);
        Span<int> low = stackalloc int[] { 255, 255, 255 };
        Span<int> high = stackalloc int[] { 0, 0, 0 };
        for (int y = 0; y < frame.PixelHeight; y += tile.Rows)
        {
            var row = tile.Read(frame, y, Math.Min(tile.Rows, frame.PixelHeight - y));
            for (int i = 0; i < row.Length; i += 3)
            for (int c = 0; c < 3; ++c)
            {
                low[c] = Math.Min(low[c], row[i + c]);
                high[c] = Math.Max(high[c], row[i + c]);
                if (high[c] >= 10 && high[c] - low[c] > 3) return false;
            }
        }
        return true;
    }

    // Snip.Read always returns an equally sized, frozen Bgr24 frame. Only the last
    // view can overlap the next one. Detach its unique prefix after each match,
    // then assemble all rows once instead of recopying the long image every time.
    internal sealed class Sequence
    {
        private readonly List<BitmapSource> strips = new();
        private BitmapSource last;
        private int lastStart;
        private Tile? tailTile, headTile;
        private int[]? hashes, bodyHashes, incomingRows, incomingBody, prefix;
        private Dictionary<int, (int Old, int New)>? hoverAnchors;
        private Motion? motion;
        private double fraction;
        internal int Height { get; private set; }
        internal BitmapSource? LatestStrip => strips.Count == 0 ? null : strips[^1];
        internal int LastStart => lastStart;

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
            if (next == last) return false;
            var tail = tailTile ??= new Tile(last);
            var head = headTile ??= new Tile(next);
            int height = last.PixelHeight;
            // Periodic refresh and the final capture often repeat the last
            // view. Compare full tiles first, including the right-hand gutter.
            int same = 0;
            while (same < height)
            {
                int count = Math.Min(tail.Rows, height - same);
                if (!tail.Read(last, same, count).SequenceEqual(head.Read(next, same, count))) break;
                same += count;
            }
            if (same == height) return false;
            int gutter = Math.Min(24, last.PixelWidth / 14) * 3;
            bodyHashes ??= new int[height];
            hashes ??= tail.HashRows(last, 0, height, gutter, bodyHashes);
            var body = incomingBody ??= new int[height];
            var incoming = incomingRows ??= new int[height];
            bodyHashes.AsSpan(0, same).CopyTo(body);
            hashes.AsSpan(0, same).CopyTo(incoming);
            head.HashRows(next, 0, height, gutter, body, incoming, same);
            if (hashes.AsSpan().SequenceEqual(incoming))
                throw new OverlapException(); // A byte difference with identical hashes.
            // A moving scrollbar can cross the header or footer. Identify
            // stationary bands from the interior before testing full rows.
            int top = bodyHashes.AsSpan().CommonPrefixLength(body);
            int end = height;
            while (end > top && bodyHashes[end - 1] == body[end - 1]) end--;
            int minimum = Math.Max(12, height / 8);
            prefix ??= new int[height];
            int added, seam;
            double remainder = fraction;
            try
            {
                if (end == top) throw new OverlapException();
                int overlap;
                try
                {
                    overlap = MatchRows(next, tail, head, same, top, end, minimum, gutter, incoming, body);
                }
                catch (OverlapException)
                {
                    overlap = MatchPane(last, next, tail, head, ref top, end, minimum, prefix);
                }
                if (overlap == 0) return false;
                added = end - top - overlap;
                seam = Math.Clamp(lastStart, top, top + overlap - 1);
            }
            catch (OverlapException)
            {
                // A compositor may resample every glyph. Treat only one
                // independently verified, forward motion as an advance.
                motion ??= new Motion(last.PixelWidth, height);
                (added, seam, remainder) = motion.Align(last, next, tail, head, lastStart, fraction);
                if (added == 0) return false;
            }
            int rows = added + seam - lastStart;
            if (rows <= 0) throw new OverlapException();
            PictureTools.CheckSize(next.PixelWidth, Height + added);
            // Commit only after all checks and the copy succeed. Failed views
            // must leave the previous image and cached row hashes usable.
            // The dispatcher may be rendering last. Constructing a writable
            // crop locks that source through MediaContext startup, while the
            // renderer can take those locks in the opposite order. Finish
            // reading the source before creating any new WPF resource.
            int stride = tail.Stride;
            var pixels = GC.AllocateUninitializedArray<byte>(checked(rows * stride));
            last.CopyPixels(new Int32Rect(0, lastStart, last.PixelWidth, rows), pixels, stride, 0);
            var strip = BitmapSource.Create(last.PixelWidth, rows, 96, 96, PixelFormats.Bgr24, null, pixels, stride);
            strip.Freeze();
            strips.Add(strip);
            lastStart = seam;
            fraction = remainder;
            Height += added;
            (hashes, incomingRows) = (incoming, hashes);
            (bodyHashes, incomingBody) = (body, bodyHashes);
            last = next;
            return true;
        }

        private int MatchRows(BitmapSource next, Tile tail, Tile head, int same, int top, int end,
            int minimum, int gutter, int[] incoming, int[] body)
        {
            int height = last.PixelHeight;
            int overlap = Locate(hashes.AsSpan(top, end - top), incoming.AsSpan(top, end - top), minimum, prefix);
            bool useGutter = overlap == 0 && gutter > 0;
            if (useGutter) overlap = Locate(bodyHashes.AsSpan(top, end - top), body.AsSpan(top, end - top), minimum, prefix);
            bool hover = overlap == 0;
            if (hover)
            {
                // A stationary pointer highlights a different list item after
                // a scroll. A contiguous KMP overlap then cannot span that row.
                hoverAnchors ??= new(height);
                int offset = HoverOffset(bodyHashes!, body, top, end, minimum, prefix!, hoverAnchors);
                if (offset == 0)
                {
                    Verify(last, next, tail, head, 0, 0, height, gutter, allowHover: true);
                    return 0;
                }
                overlap = end - top - offset;
            }
            int added = end - top - overlap;
            Verify(last, next, tail, head, top + added, top, overlap, useGutter ? gutter : 0, hover);
            Verify(last, next, tail, head, same, same, top - same, gutter);
            Verify(last, next, tail, head, end, end, height - end, gutter);
            return overlap;
        }

        internal BitmapSource Build()
        {
            if (strips.Count == 0) return last;
            // Allocate a private destination without a source. All source
            // CopyPixels calls have returned before Unlock touches WPF.
            var result = new WriteableBitmap(last.PixelWidth, Height, 96, 96, last.Format, null);
            result.Lock();
            try
            {
                int top = 0;
                foreach (var strip in strips)
                {
                    Copy(result, strip, 0, 0, top);
                    top += strip.PixelHeight;
                }
                Copy(result, last, lastStart, 0, top);
                result.AddDirtyRect(new Int32Rect(0, 0, result.PixelWidth, result.PixelHeight));
            }
            finally { result.Unlock(); }
            result.Freeze();
            return result;
        }
    }

    // Only fall back to a narrower region if every pixel outside it is
    // stationary at screen coordinates. A clock can change in a small,
    // separated header band; this alone never advances the reference.
    private static int MatchPane(BitmapSource before, BitmapSource after, Tile old, Tile next,
        ref int top, int end, int minimum, int[] prefix)
    {
        int height = before.PixelHeight, width = before.PixelWidth;
        if (height < 80 || width < 96) throw new OverlapException();
        int left = width, right = 0, changed = 0, last = -1, texture = 0, textureAbove = 0;
        bool clock = false;
        for (int y = 0; y < height; y += old.Rows)
        {
            int count = Math.Min(old.Rows, height - y);
            var a = old.Read(before, y, count);
            var b = next.Read(after, y, count);
            for (int i = 0; i < count; ++i)
            {
                var row = a.Slice(i * old.Stride, old.Stride);
                var other = b.Slice(i * old.Stride, old.Stride);
                int start = row.CommonPrefixLength(other) / 3;
                if (start == width)
                {
                    if (i > 0 && !row.SequenceEqual(a.Slice((i - 1) * old.Stride, old.Stride))) ++texture;
                    continue;
                }
                if (changed == 0) textureAbove = texture;
                if (!clock && changed >= 3 && last < height / 5 && y + i > last + 4 &&
                    right - left <= width / 3 && right - left >= 6 && right <= width - 4)
                {
                    clock = true;
                    top = y + i;
                    left = width;
                    right = changed = 0;
                }
                int stop = width;
                while (stop > start && row.Slice((stop - 1) * 3, 3).SequenceEqual(other.Slice((stop - 1) * 3, 3))) --stop;
                left = Math.Min(left, start);
                right = Math.Max(right, stop);
                ++changed;
                last = y + i;
            }
        }
        int columns = right - left;
        if (!clock && texture >= 24 && changed >= 3 && end <= height / 5 && columns >= 6 &&
            columns <= width / 3 && right <= width - 4) return 0;
        // Like native/core/scroll.cpp localRefresh, ignore a small animated
        // patch only on an otherwise byte-identical page. Require distinct
        // rows on both sides, no scrollbar edits and no matchable pane.
        int span = last - top + 1;
        if (!clock && textureAbove >= 12 && texture - textureAbove >= 12 &&
            changed >= 3 && span >= changed && span <= Math.Min(24,height/4) &&
            columns is >= 6 and < 40 && columns <= width / 3 && left >= 4 &&
            right <= width - Math.Min(24,width / 14) && span * columns <= width * height / 20)
            return 0;
        if (changed < 16 || columns < 40 || (!clock && columns == width) ||
            end - top < minimum + 1 || last >= end) throw new OverlapException();

        int offset = left * 3, bytes = columns * 3;
        var tail = old.HashColumns(before, top, end, offset, bytes);
        var head = next.HashColumns(after, top, end, offset, bytes);
        int overlap = Locate(tail, head, minimum, prefix);
        if (overlap == 0) throw new OverlapException();
        for (int y = 0; y < overlap; y += old.Rows)
        {
            int count = Math.Min(old.Rows, overlap - y);
            var a = old.Read(before, end - overlap + y, count);
            var b = next.Read(after, top + y, count);
            for (int i = 0; i < count; i++)
            {
                int x = i * old.Stride + offset;
                if (!a.Slice(x, bytes).SequenceEqual(b.Slice(x, bytes))) throw new OverlapException();
            }
        }
        return overlap;
    }

    private static int HoverOffset(int[] before, int[] after, int top, int end, int minimum, int[] votes,
        Dictionary<int, (int Old, int New)> anchors)
    {
        // Only use text-height runs unique in BOTH views. Require a strong
        // consensus: the rounded hover corners can themselves be unique.
        const int length = 25;
        static int Run(int[] rows, int y)
        {
            var hash = new HashCode();
            hash.AddBytes(MemoryMarshal.AsBytes(rows.AsSpan(y, length)));
            return hash.ToHashCode();
        }
        anchors.Clear();
        for (int y = top; y + length <= end; y++)
        {
            if (!Varied(before.AsSpan(y, length))) continue;
            int key = Run(before, y);
            if (!anchors.TryAdd(key, (y, -1))) anchors[key] = (-1, -1);
        }
        int changed = 0;
        for (int y = top; y < end; y++)
        {
            if (before[y] != after[y]) changed++;
            if (y + length > end) continue;
            int key = Run(after, y);
            if (anchors.TryGetValue(key, out var row))
                anchors[key] = row.New < 0 ? (row.Old, y) : (-1, -1);
        }
        Array.Clear(votes);
        int offset = 0, count = 0;
        foreach (var (a, b) in anchors.Values)
        {
            if (a < 0 || b < 0 || a == b) continue;
            count++;
            if (a > b && ++votes[a - b] > votes[offset]) offset = a - b;
        }
        // No movement can be accepted only after checking every pixel
        // against the same narrowly bounded hover rules below.
        if (count == 0 && changed <= before.Length / 3) return 0;
        if (votes[offset] * 5 < count * 4 || votes[offset] < Math.Max(8, minimum / 2) ||
            end - top - offset < minimum)
            throw new OverlapException();
        return offset;
    }

    private static int Locate(ReadOnlySpan<int> tail, ReadOnlySpan<int> head, int minimum, int[]? prefix = null)
    {
        prefix ??= new int[head.Length];
        int overlap = Match(tail, head, prefix, out int alternate);
        int reverse = Match(head, tail, prefix, out _);
        if (reverse >= Math.Max(overlap, minimum) && Varied(tail[..reverse])) throw new OverlapException();
        if (overlap < minimum || !Varied(head[..overlap])) return 0;
        // A very short competing pattern may indicate that the document has
        // jumped by a whole period. A stronger reverse match means scroll-up.
        int repeated = overlap + reverse - tail.Length;
        if ((repeated > 0 && Varied(tail[..repeated])) || Varied(head[..alternate]) ||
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
        var tail = tile.HashRows(a, a.PixelHeight - count, count);
        int minimum = Math.Max(12, count / 8);
        int overlap = count == b.PixelHeight && tail.AsSpan().SequenceEqual(head)
            ? count : Locate(tail, head, minimum);
        if (overlap == 0) throw new OverlapException();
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

    private static int Match(ReadOnlySpan<int> tail, ReadOnlySpan<int> head, int[] prefix, out int alternate)
    {
        int count = head.Length;
        // KMP finds a suffix of the existing image that is also a prefix of the new
        // frame. Reject repeated patterns rather than dropping uncertain content.
        static int Advance(int length, int row, int[] prefix, ReadOnlySpan<int> head)
        {
            while (length > 0 && head[length] != row) length = prefix[length - 1];
            return head[length] == row ? length + 1 : 0;
        }
        prefix[0] = 0;
        for (int i = 1; i < count; i++) prefix[i] = Advance(prefix[i - 1], head[i], prefix, head);
        int overlap = 0;
        foreach (int row in tail) overlap = Advance(overlap, row, prefix, head);
        alternate = overlap == 0 ? 0 : prefix[overlap - 1];
        return overlap;
    }

    private static void Verify(BitmapSource a, BitmapSource b, Tile tile, Tile other,
        int from, int to, int overlap, int gutter = 0, bool allowHover = false)
    {
        // Row hashes only locate candidates. Verify all bytes before discarding any.
        int chunk = Math.Min(tile.Rows, other.Rows);
        int differences = 0, insetWidth = 0, widestChange = 0;
        int hoverRows = 0, bands = 0, previousRow = -2;
        for (int y = 0; y < overlap; y += chunk)
        {
            int n = Math.Min(chunk, overlap - y);
            var left = tile.Read(a, from + y, n);
            var right = other.Read(b, to + y, n);
            if (left.SequenceEqual(right)) continue;
            if (gutter == 0 && !allowHover) throw new OverlapException();
            for (int i = 0; i < n; i++)
            {
                int offset = i * tile.Stride, width = tile.Stride - gutter;
                var oldBody = left.Slice(offset, width);
                var newBody = right.Slice(offset, width);
                if (!oldBody.SequenceEqual(newBody))
                {
                    if (!allowHover || !HoverRow(oldBody, newBody) || ++hoverRows > Math.Min(192, overlap * 2 / 5))
                        throw new OverlapException();
                    if (previousRow + 1 != y + i && ++bands > 2) throw new OverlapException();
                    previousRow = y + i;
                    continue;
                }
                var aEdge = left.Slice(offset + width, gutter);
                var bEdge = right.Slice(offset + width, gutter);
                int changed = aEdge.CommonPrefixLength(bEdge);
                if (changed == gutter) continue;
                // Permit a solid scrollbar touching the right edge, never
                // arbitrary text, a cursor or a badge inside the strip.
                int first = changed - changed % 3;
                widestChange = Math.Max(widestChange, gutter - first);
                if (!aEdge[first..^3].SequenceEqual(aEdge[(first + 3)..]) ||
                    !bEdge[first..^3].SequenceEqual(bEdge[(first + 3)..]))
                {
                    if (insetWidth != 0 && insetWidth != gutter - first) throw new OverlapException();
                    insetWidth = gutter - first;
                }
                differences++;
            }
        }
        if (allowHover && hoverRows == 0) throw new OverlapException();
        if (from != to && differences is > 0 and < 4 && insetWidth == 0) throw new OverlapException();
        if (insetWidth != 0)
        {
            if (widestChange != insetWidth) throw new OverlapException();
            var before = InsetThumb(a, tile, insetWidth);
            var after = InsetThumb(b, other, insetWidth);
            // A one-pixel movement can leave the whole thumb at its old
            // integer position. Both complete shapes must still match.
            if (after.Top < before.Top || after.Height != before.Height || after.Margin != before.Margin ||
                after.Track != before.Track || after.Thumb != before.Thumb) throw new OverlapException();
        }
    }

    // Hover tints change a broad area in one direction, not an isolated
    // pixel, badge or glyph. Allow trailing action icons only on such rows.
    private static bool HoverRow(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        int pixels = a.Length / 3;
        if (pixels < 64) return false;
        int brighter = 0, darker = 0;
        for (int x = 0; x < pixels - Math.Min(96, pixels / 5); x++)
        {
            int i = 3 * x;
            int blue = b[i] - a[i], green = b[i + 1] - a[i + 1], red = b[i + 2] - a[i + 2];
            if (Math.Abs(blue) > 56 || Math.Abs(green) > 56 || Math.Abs(red) > 56) return false;
            if (blue > 0 && green > 0 && red > 0) brighter++;
            if (blue < 0 && green < 0 && red < 0) darker++;
        }
        return Math.Max(brighter, darker) >= pixels / 3;
    }

    // A slim scrollbar can have a few pixels of track on its right. Require a single
    // solid rectangle moving down a uniform track in both complete views, including
    // rows outside the overlap. Changes to edge text or transient overlays must fail.
    private static (int Top, int Height, int Margin, int Track, int Thumb) InsetThumb(BitmapSource image, Tile tile, int width)
    {
        static int Pixel(ReadOnlySpan<byte> p) => p[0] | p[1] << 8 | p[2] << 16;
        int top = -1, height = 0, margin = 0, track = -1, thumb = -1;
        for (int y = 0; y < image.PixelHeight; y += tile.Rows)
        {
            int n = Math.Min(tile.Rows, image.PixelHeight - y);
            var pixels = tile.Read(image, y, n);
            for (int i = 0; i < n; i++)
            {
                var row = pixels.Slice((i + 1) * tile.Stride - width, width);
                if (track < 0) track = Pixel(row[^3..]);
                int end = width;
                while (end > 0 && Pixel(row[(end - 3)..]) == track) end -= 3;
                if (end == 0) continue;
                if (end < 9 || width - end is < 3 or > 9 || !row[..(end - 3)].SequenceEqual(row[3..end]))
                    throw new OverlapException();
                if (top < 0) { top = y + i; margin = width - end; thumb = Pixel(row); }
                if (top + height != y + i || width - end != margin || Pixel(row) != thumb) throw new OverlapException();
                height++;
            }
        }
        if (height < 8) throw new OverlapException();
        return (top, height, margin, track, thumb);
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
        result.Lock();
        try
        {
            Copy(result, a, 0, 0, 0);
            Copy(result, b, skip, vertical ? 0 : a.PixelWidth, vertical ? a.PixelHeight : 0);
            result.AddDirtyRect(new Int32Rect(0, 0, width, height));
        }
        finally { result.Unlock(); }
        result.Freeze();
        return result;
    }

    // The caller locks once for the complete composite. Copy directly into
    // the aligned back buffer, including odd-width Bgr24 strips.
    private static void Copy(WriteableBitmap result, BitmapSource source, int start, int left, int top)
    {
        int stride = result.BackBufferStride;
        int offset = top * stride + left * (result.Format.BitsPerPixel / 8);
        source.CopyPixels(new Int32Rect(0, start, source.PixelWidth, source.PixelHeight - start),
            result.BackBuffer + offset, stride * result.PixelHeight - offset, stride);
    }

    // Keep scratch space independent of the long image's total height.
    private sealed class Tile
    {
        internal readonly int Stride;
        internal readonly int Rows;
        private readonly byte[] Bytes;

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

        internal int[] HashColumns(BitmapSource source, int top, int end, int offset, int bytes)
        {
            var result = new int[end - top];
            for (int y = top; y < end; y += Rows)
            {
                int count = Math.Min(Rows, end - y);
                var pixels = Read(source, y, count);
                for (int i = 0; i < count; ++i)
                {
                    var hash = new HashCode();
                    hash.AddBytes(pixels.Slice(i * Stride + offset, bytes));
                    result[y + i - top] = hash.ToHashCode();
                }
            }
            return result;
        }

        internal int[] HashRows(BitmapSource source, int start, int count, int gutter = 0, int[]? body = null,
            int[]? hashes = null, int skip = 0)
        {
            hashes ??= new int[count];
            for (int y = skip; y < count; y += Rows)
            {
                int n = Math.Min(Rows, count - y);
                var pixels = Read(source, start + y, n);
                for (int i = 0; i < n; i++)
                {
                    var hash = new HashCode();
                    var row = pixels.Slice(i * Stride, Stride - gutter);
                    // Independent CRC chains keep hardware hashing pipelined.
                    // Include all remaining bytes, then verify candidate seams
                    // against the original pixels regardless of the hash path.
                    if (Sse42.X64.IsSupported && row.Length >= 64)
                    {
                        uint a = 0, b = 0, c = 0, d = 0;
                        var words = MemoryMarshal.Cast<byte, ulong>(row);
                        int j = 0;
                        for (; j + 3 < words.Length; j += 4)
                        {
                            a = BitOperations.Crc32C(a, words[j]);
                            b = BitOperations.Crc32C(b, words[j + 1]);
                            c = BitOperations.Crc32C(c, words[j + 2]);
                            d = BitOperations.Crc32C(d, words[j + 3]);
                        }
                        hash.Add(a);
                        hash.Add(b);
                        hash.Add(c);
                        hash.Add(d);
                        row = row[(j * 8)..];
                    }
                    hash.AddBytes(row);
                    if (body != null) body[y + i] = hash.ToHashCode();
                    if (gutter != 0) hash.AddBytes(pixels.Slice((i + 1) * Stride - gutter, gutter));
                    hashes[y + i] = hash.ToHashCode();
                }
            }
            return hashes;
        }
    }
}
