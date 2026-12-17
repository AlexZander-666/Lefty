using System;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class ScrollCapture
{
    // Same registration strategy as native/core/scroll.cpp: choose columns
    // by motion, check both directions, then require distributed support.
    // All scratch storage belongs to this session, never to a process pool.
    private sealed class Motion(int width, int height)
    {
        private const int Probes = 64;
        private readonly int[] strength = new int[width * 3], hits = new int[width], active = new int[width];
        private readonly int[] edges = new int[width];
        private readonly byte[] column = new byte[height * 3];
        private readonly byte[] old = new byte[height * Probes], page = new byte[height * Probes];
        private readonly byte[] smoothOld = new byte[height * Probes], smoothPage = new byte[height * Probes];
        private readonly int[] energy = new int[height];
        private readonly double[] scores = new double[2 * height + 1];
        private int first, last, columns;

        internal (int Added, int Seam, double Fraction) Align(BitmapSource before, BitmapSource after,
            Tile a, Tile b, int previousSeam, double fraction)
        {
            if (width < 64 || height < 64) throw new OverlapException();
            if (!Measure(before, after, a, b)) return default;
            int radius = last - first - Math.Max(48, height / 8);
            if (radius < 1) throw new OverlapException();
            double best = 2;
            for (int d = -radius; d <= radius; ++d)
                best = Math.Min(best, scores[d + radius] = Score(d));
            if (best > .64) throw new OverlapException();
            int shift = 0, attempts = 0, seam = 0;
            double phase = 0;
            for (int d = -radius; d <= radius; ++d)
            {
                int i = d + radius;
                if (scores[i] > best * 1.15 + .045 || (d > -radius && scores[i] > scores[i - 1]) ||
                    (d < radius && scores[i] >= scores[i + 1])) continue;
                if (++attempts > 6) throw new OverlapException();
                if (!Confirm(d, previousSeam, out int cut, out double subpixel, out int begin, out int end)) continue;
                bool sparse = end - begin < (last - first - Math.Abs(d)) / 3;
                if (sparse)
                {
                    // A short chat bubble may occupy the only textured rows
                    // amid large blank gaps. Verify the entire overlap to
                    // within two color levels instead of trimming its margins.
                    if (scores[i] > .01 || subpixel != 0 || end - begin < 32) continue;
                    begin = first + Math.Max(-d, 0);
                    end = last - Math.Max(d, 0);
                }
                if (!CheckPixels(before, after, a, b, d, subpixel, begin, end, sparse)) continue;
                if (d <= 0 || shift != 0) throw new OverlapException();
                (shift, seam, phase) = (d, cut, subpixel);
            }
            if (shift == 0) throw new OverlapException();
            double distance = shift + phase + fraction;
            int added = (int)Math.Round(distance, MidpointRounding.AwayFromZero);
            if (added <= 0) return default;
            seam = Math.Max(seam, previousSeam - added + 1);
            if (seam + added >= last) throw new OverlapException();
            return (added, seam, distance - added);
        }

        // A fixed frame, a stationary sidebar or a scrollbar must not vote
        // for zero travel. Use the strongest channel of each moving column.
        private bool Measure(BitmapSource before, BitmapSource after, Tile a, Tile b)
        {
            Array.Clear(strength);
            Array.Clear(hits);
            Array.Clear(edges);
            int body = width - Math.Min(24, width / 14);
            int changed = 0, substantial = 0, rows = 0, firstRow = height, lastRow = 0;
            int minX = width, maxX = -1;
            int edgeTop = height, edgeBottom = -1, edgeLeft = width, edgeRight = -1, edgePixels = 0;
            for (int y = 0; y < height; y += a.Rows)
            {
                int n = Math.Min(a.Rows, height - y);
                var left = a.Read(before, y, n);
                var right = b.Read(after, y, n);
                for (int j = 0; j < n; j++)
                {
                    var u = left.Slice(j * a.Stride, a.Stride);
                    var v = right.Slice(j * a.Stride, a.Stride);
                    int start = u.CommonPrefixLength(v) / 3;
                    if (start == width) continue;
                    int prior = substantial;
                    ++rows;
                    for (int x = start; x < width; ++x)
                    {
                        int k = x * 3;
                        int db = Math.Abs(u[k] - v[k]), dg = Math.Abs(u[k + 1] - v[k + 1]), dr = Math.Abs(u[k + 2] - v[k + 2]);
                        if ((db | dg | dr) == 0) continue;
                        ++changed;
                        if (Math.Max(db, Math.Max(dg, dr)) < 6) continue;
                        if (x >= body)
                        {
                            edgeTop = Math.Min(edgeTop, y + j);
                            edgeBottom = y + j;
                            edgeLeft = Math.Min(edgeLeft, x);
                            edgeRight = Math.Max(edgeRight, x);
                            ++edgePixels;
                            continue;
                        }
                        ++substantial;
                        minX = Math.Min(minX, x);
                        maxX = Math.Max(maxX, x);
                        ++hits[x];
                        if (j > 0 && (Math.Abs(u[k + 1] - left[(j - 1) * a.Stride + k + 1]) > 8 ||
                            Math.Abs(v[k + 1] - right[(j - 1) * a.Stride + k + 1]) > 8 ||
                            Math.Abs(u[k + 2] - left[(j - 1) * a.Stride + k + 2]) > 8 ||
                            Math.Abs(u[k] - left[(j - 1) * a.Stride + k]) > 8)) ++edges[x];
                        strength[k] += db;
                        strength[k + 1] += dg;
                        strength[k + 2] += dr;
                    }
                    if (substantial > prior) { firstRow = Math.Min(firstRow, y + j); lastRow = y + j; }
                }
            }
            // A fading thumb or low-amplitude antialiasing refresh is not a
            // failed scroll. Keep the original reference untouched.
            int edgeWidth = edgeRight - edgeLeft + 1, edgeHeight = edgeBottom - edgeTop + 1;
            // A one-pixel thumb step changes only its two end rows. Count all
            // changed pixels, even sub-threshold ones, then verify the complete
            // track in both frames before treating this as stationary content.
            if (rows == 2 && changed == edgePixels && edgeWidth >= 3 && edgePixels == 2 * edgeWidth &&
                edgeHeight >= 9 && width - edgeRight - 1 is >= 1 and <= 3)
            {
                int bytes = (width - edgeLeft) * 3;
                var priorThumb = InsetThumb(before, a, bytes);
                var nextThumb = InsetThumb(after, b, bytes);
                if (nextThumb == (priorThumb.Top + 1, priorThumb.Height, priorThumb.Margin,
                    priorThumb.Track, priorThumb.Thumb)) return false;
            }
            bool quietEdge = edgePixels == 0 || (edgeWidth >= 2 && edgeHeight >= 3 * edgeWidth &&
                edgePixels >= edgeWidth * edgeHeight / 2);
            if (quietEdge && rows >= 4 && changed >= 24 && substantial == 0) return false;
            // A blinking insertion caret is a single, continuous thin line.
            // Never extend this exception to a shifted or otherwise changed page.
            int dx = maxX - minX + 1, dy = lastRow - firstRow + 1;
            if (dx is >= 1 and <= 3 && dy is >= 8 and <= 80 && changed == dx * dy && changed == substantial)
                return false;
            if (quietEdge && substantial >= 24 && lastRow - firstRow >= 3 &&
                ((lastRow < height / 5 && maxX - minX is >= 5 && maxX - minX < width / 3) ||
                (minX > width / 2 && ThumbEnd(before, after, ref minX) > maxX))) return false;
            if (lastRow - firstRow < height / 4) throw new OverlapException();
            void SelectColumns(int required)
            {
                columns = 0;
                for (int x = 0; x < body; ++x)
                {
                    if (hits[x] < required || edges[x] < 5) continue;
                    int k = 3 * x, best = strength[k] > strength[k + 1] ? k : k + 1;
                    if (strength[k + 2] > strength[best]) best = k + 2;
                    active[columns++] = best;
                }
            }
            SelectColumns(Math.Max(5, height / 32));
            // One-pixel steps move only thin contours on a sparse document.
            if (columns < 24) SelectColumns(Math.Max(5, height / 80));
            if (columns < 24 || active[columns - 1] - active[0] < 3 * 40) throw new OverlapException();
            Span<int> offsets = stackalloc int[Probes];
            for (int i = 0; i < Probes; ++i)
            {
                int lo = i * columns / Probes, hi = (i + 1) * columns / Probes;
                int best = active[lo];
                for (int j = lo + 1; j < hi; ++j)
                    if (strength[active[j]] > strength[best]) best = active[j];
                offsets[i] = best;
            }
            for (int y = 0; y < height; y += a.Rows)
            {
                int n = Math.Min(a.Rows, height - y);
                var left = a.Read(before, y, n);
                var right = b.Read(after, y, n);
                for (int j = 0; j < n; ++j)
                for (int i = 0; i < Probes; ++i)
                {
                    int x = j * a.Stride + offsets[i], k = (y + j) * Probes + i;
                    old[k] = left[x];
                    page[k] = right[x];
                }
            }
            first = height;
            last = 0;
            int coverage = 0;
            for (int y = 1; y < height - 1; ++y)
            {
                int p = y * Probes;
                // A narrow changing clock must not extend the estimate into
                // the sticky header. Require activity across the document.
                uint groups = 0;
                for (int i = 0; i < Probes; ++i)
                    if (Math.Abs(old[p + i] - page[p + i]) > 10) groups |= 1u << (i / 8);
                if (BitOperations.PopCount(groups) >= 4 && Distance(old, page, p, p) >= 5 * Probes)
                {
                    first = Math.Min(first, y);
                    last = y + 1;
                    ++coverage;
                }
                for (int k = p; k < p + Probes; ++k)
                {
                    smoothOld[k] = (byte)((old[k - Probes] + 2 * old[k] + old[k + Probes] + 2) / 4);
                    smoothPage[k] = (byte)((page[k - Probes] + 2 * page[k] + page[k + Probes] + 2) / 4);
                }
                energy[y] = Distance(smoothOld, smoothPage, p, p);
            }
            if (coverage < 16 || last - first < Math.Max(48, height / 4)) throw new OverlapException();
            return true;
        }

        private static int Distance(byte[] a, byte[] b, int p, int q)
        {
            if (Sse2.IsSupported)
            {
                var total = Vector128<ushort>.Zero;
                for (int i = 0; i < Probes; i += 16)
                    total = Sse2.Add(total, Sse2.SumAbsoluteDifferences(
                        Vector128.LoadUnsafe(ref a[p + i]), Vector128.LoadUnsafe(ref b[q + i])));
                return total.GetElement(0) + total.GetElement(4);
            }
            int sum = 0;
            for (int i = 0; i < Probes; ++i) sum += Math.Abs(a[p + i] - b[q + i]);
            return sum;
        }

        private double Score(int delta)
        {
            int begin = first + Math.Max(0, -delta), end = last - Math.Max(0, delta);
            int step = 1 + (end - begin) / 180, signal = 0, error = 0, count = 0;
            for (int y = begin; y < end; y += step)
            {
                int activity = energy[y] + energy[y + delta];
                if (activity < 4 * Probes) continue;
                signal += Math.Min(activity, 160 * Probes);
                error += Math.Min(80 * Probes, Distance(smoothOld, smoothPage, (y + delta) * Probes, y * Probes));
                count++;
            }
            return count < 10 || signal < 200 * Probes ? 2 : 2d * error / signal;
        }

        private struct Cell
        {
            internal int Energy, Error, Texture;
            internal long Prev, Here, Next;
        }

        // A good total score is not enough. Require the same motion across
        // distinct horizontal and vertical regions, then cut in a quiet gap.
        private bool Confirm(int d, int previousSeam, out int seam, out double phase, out int firstMatch, out int lastMatch)
        {
            phase = 0;
            seam = -1;
            int start = first + Math.Max(0, -d), end = last - Math.Max(d, 0);
            int band = Math.Clamp((end - start) / 14, 8, 32);
            int groups = 0;
            firstMatch = end;
            lastMatch = start;
            uint support = 0;
            long signal = 0, accepted = 0, prev = 0, here = 0, next = 0, texture = 0;
            double best = double.MaxValue;
            Span<Cell> cells = stackalloc Cell[8];
            for (int y = start + 1; y < end - 1; y += band)
            {
                cells.Clear();
                int finish = Math.Min(y + band, end - 1);
                for (int r = y; r < finish; ++r)
                {
                    int cost = 0;
                    for (int x = 0; x < Probes; ++x)
                    {
                        int a = (r + d) * Probes + x, b = r * Probes + x;
                        int diff = Math.Abs(old[a] - page[b]);
                        int gradient = Math.Abs(old[a] - old[a - Probes]) + Math.Abs(page[b] - page[b - Probes]);
                        cost += diff * 8 + gradient;
                        ref Cell cell = ref cells[x / 8];
                        cell.Energy += Math.Abs(old[b] - page[b]) + Math.Abs(old[a] - page[a]);
                        cell.Error += diff;
                        cell.Texture += gradient;
                        int low = smoothOld[a - Probes] - smoothPage[b], high = smoothOld[a + Probes] - smoothPage[b];
                        int center = smoothOld[a] - smoothPage[b];
                        cell.Prev += low * low;
                        cell.Next += high * high;
                        cell.Here += center * center;
                    }
                    if (r < firstMatch + 4 || r + d <= previousSeam || r > end - 5) continue;
                    double rank = cost + (r - start) * .5;
                    if (rank < best) { best = rank; seam = r; }
                }
                bool good = false;
                for (int c = 0; c < cells.Length; ++c)
                {
                    ref Cell cell = ref cells[c];
                    if (cell.Energy < 200 || cell.Texture < 40 * (finish - y)) continue;
                    signal += cell.Energy;
                    if (cell.Error > .34 * cell.Energy || cell.Error > .44 * cell.Texture) continue;
                    good = true;
                    support |= 1u << c;
                    accepted += cell.Energy;
                    texture += cell.Texture;
                    prev += cell.Prev;
                    next += cell.Next;
                    here += cell.Here;
                }
                if (good) { groups++; firstMatch = Math.Min(firstMatch, y); lastMatch = finish; }
            }
            if (groups < 3 || BitOperations.PopCount(support) < 3 ||
                accepted < 10000 || accepted < .83 * signal || texture < 6000 || seam < 0) return false;
            if (lastMatch - firstMatch < (end - start) / 3 &&
                (BitOperations.PopCount(support) < 4 || accepted < .98 * signal || texture < 24000)) return false;
            // Interpolate the minimum of the three local squared costs.
            double curvature = prev + next - 2d * here;
            if (curvature > 0) phase = Math.Clamp(.5 * (prev - next) / curvature, -.65, .65);
            if (Math.Abs(phase) < .025) phase = 0;
            return true;
        }

        private bool CheckPixels(BitmapSource before, BitmapSource after, Tile a, Tile b, int delta, double phase,
            int start, int end, bool sparse)
        {
            int changes = 0, alteredRows = 0, thumbLeft = -1, thumbEnd = -1, peak = 0;
            int tolerance = Math.Max(68, (int)(255 * Math.Abs(phase) + 38));
            int padding = sparse ? 0 : Math.Clamp((end - start) / 12, 8, 32);
            // Keep both neighbors for checking phase-dependent changes.
            int batch = a.Rows - 2;
            if (batch < 1) return false;
            for (int y = start + padding; y < end - padding; y += batch)
            {
                int count = Math.Min(batch, end - padding - y);
                var left = a.Read(before, y + delta - 1, count + 2);
                var right = b.Read(after, y - 1, count + 2);
                for (int j = 1; j <= count; ++j)
                {
                    int prior = changes;
                    for (int x = active[0] / 3; x <= active[columns - 1] / 3; x++)
                    {
                        int p = j * a.Stride + x * 3;
                        int value = Math.Max(Math.Abs(left[p] - right[p]), Math.Max(
                            Math.Abs(left[p + 1] - right[p + 1]), Math.Abs(left[p + 2] - right[p + 2])));
                        if (value == 0) continue;
                        if (value > 68 && (value > tolerance || !Interpolated(left, right, p, a.Stride)))
                        {
                            if (thumbLeft < 0)
                            {
                                thumbLeft = x;
                                thumbEnd = ThumbEnd(before, after, ref thumbLeft);
                            }
                            if (x < thumbLeft || x >= thumbEnd) return false;
                            x = thumbEnd - 1;
                            continue;
                        }
                        peak = Math.Max(peak, value);
                        changes++;
                    }
                    if (prior != changes) alteredRows++;
                }
            }
            if (sparse && peak > 2) return false;
            return changes == 0 || (alteredRows > 3 && changes > 6) || (changes >= 24 && peak <= 2);
        }

        private static bool Interpolated(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, int p, int stride)
        {
            // A gray edge can lie between two neighboring intensity levels.
            // A new opaque badge in a blank gap cannot be explained by either view.
            static bool Outside(ReadOnlySpan<byte> row, int k, int stride, int value) =>
                value + 40 < Math.Min(row[k], Math.Min(row[k - stride], row[k + stride])) ||
                value - 40 > Math.Max(row[k], Math.Max(row[k - stride], row[k + stride]));
            for (int k = p; k < p + 3; k++)
                if (Outside(a, k, stride, b[k]) && Outside(b, k, stride, a[k])) return false;
            return true;
        }

        // An embedded scrollbar need not touch the selection's edge. Require
        // the full rail in both views, a single solid thumb moving downward
        // and the same track on both sides. Never ignore an arbitrary margin.
        private int ThumbEnd(BitmapSource before, BitmapSource after, ref int x)
        {
            if (x < 1 || x >= width - 3) return -1;
            (int Track, int Top, int Bottom) Scan(BitmapSource image, int pos)
            {
                image.CopyPixels(new System.Windows.Int32Rect(pos, 0, 1, height), column, 3, 0);
                int Pixel(int y) => column[3 * y] | column[3 * y + 1] << 8 | column[3 * y + 2] << 16;
                int track = Pixel(0), top = 1;
                while (top < height && Pixel(top) == track) top++;
                if (top == height) return (track, height, height);
                int bottom = top + 1, thumb = Pixel(top);
                while (bottom < height && Pixel(bottom) == thumb) bottom++;
                for (int y = bottom; y < height; y++)
                    if (Pixel(y) != track) return (-1, 0, 0);
                return (track, top, bottom);
            }
            int limit = Math.Min(64, width / 14);
            // Rounded ends can expose the middle columns first.
            int original = x;
            while (x > 1 && original - x < limit && Scan(before, x - 1).Top < height) x--;
            var margin = Scan(before, x - 1);
            if (margin.Top != height || margin != Scan(after, x - 1)) return -1;
            int start = -1, length = 0;
            for (int i = x; i < width && i - x <= limit; i++)
            {
                var a = Scan(before, i);
                var b = Scan(after, i);
                if (a == margin && b == margin) return i - x >= 3 ? i : -1;
                if (a.Track != margin.Track || b.Track != margin.Track || a.Bottom - a.Top < 8 ||
                    b.Top < a.Top || b.Bottom - b.Top != a.Bottom - a.Top) return -1;
                if (start < 0) { start = a.Top; length = a.Bottom - a.Top; }
                if (Math.Abs(start - a.Top) > 6 || Math.Abs(a.Bottom - a.Top - length) > 12) return -1;
            }
            return -1;
        }
    }
}
