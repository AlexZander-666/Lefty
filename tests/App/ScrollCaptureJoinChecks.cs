using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class ScrollCaptureJoinChecks
{
    internal static void Run()
    {
        const int w = 168, h = 152, top = 18, bottom = 14;
        static BitmapSource View(int start, bool repeat = false, bool cursor = false, bool badge = false,
            int thumbStep = 0, bool subtle = false)
        {
            var pixels = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int row = y < top || y >= h - bottom ? y + 8000 : (start + y) % (repeat ? 100 : 8000);
                if (!repeat && x >= w - 8)
                {
                    int thumb = 8 + start / 8 + thumbStep;
                    row = x < w - 2 && y >= thumb && y < thumb + 32 ? 9000 : 10000;
                    if (badge && y is >= 90 and < 99 && x < w - 2) row = 11000;
                }
                int at = (y * w + x) * 3;
                pixels[at] = (byte)row;
                pixels[at + 1] = (byte)(row >> 8);
                if (cursor && y == 42 && x == 40) pixels[at + 2] = 128;
                if (subtle && y == 8 && x == 40) pixels[at + 2] = 1;
            }
            var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, pixels, w * 3);
            image.Freeze();
            return image;
        }
        static void Reject(ScrollCapture.Sequence pages, BitmapSource frame)
        {
            int before = pages.Height;
            try { pages.Append(frame); }
            catch (InvalidOperationException) when (pages.Height == before) { return; }
            throw new InvalidOperationException("Skipped a period or accepted changed pixels.");
        }
        // The forward match covers 95 rows, the reverse only 45. Their shared 20 rows prove repetition.
        Reject(new ScrollCapture.Sequence(View(0, repeat: true)), View(125, repeat: true));
        var sequence = new ScrollCapture.Sequence(View(0));
        var singleStep = new ScrollCapture.Sequence(View(0));
        if (!singleStep.Append(View(1)) || singleStep.Height != h + 1)
            throw new InvalidOperationException("A quantized scrollbar blocked a one-pixel scroll.");
        // The compositor can present a one-pixel thumb advance before moving
        // the document. Neither change the reference nor invent a new strip.
        var original = View(0);
        var delayed = new ScrollCapture.Sequence(original);
        Reject(delayed, View(0, thumbStep: -1));
        Reject(delayed, View(0, thumbStep: 1, subtle: true));
        Reject(delayed, View(0, badge: true, thumbStep: 1));
        Reject(new ScrollCapture.Sequence(View(0, badge: true)), View(0, badge: true, thumbStep: 1));
        if (delayed.Append(View(0, thumbStep: 1)) || delayed.Build() != original ||
            delayed.LatestStrip != null || !delayed.Append(View(8)) || delayed.Height != h + 8)
            throw new InvalidOperationException("A thumb-only refresh lost the next eight document rows.");
        Reject(sequence, View(47, cursor: true));
        Reject(sequence, View(47, badge: true));
        for (int i = 1; i <= 16; i++)
        {
            // Reject a different candidate while both row buffers are in use.
            // Retrying the exact prior frame must still identify a duplicate.
            Reject(sequence, View(47 * i, cursor: true));
            if (sequence.Append(View(47 * (i - 1))))
                throw new InvalidOperationException("A failed append changed the previous row hashes.");
            if (!sequence.Append(View(47 * i)) || sequence.Height != h + 47 * i ||
                sequence.LatestStrip?.PixelHeight != 47 + (i == 1 ? top : 0) || sequence.LastStart != top)
                throw new InvalidOperationException("Expected one continuous strip per view.");
        }
        var result = sequence.Build();
        var bytes = new byte[result.PixelHeight * w * 3];
        result.CopyPixels(bytes, w * 3, 0);
        for (int y = 0; y < result.PixelHeight; y++)
        for (int x = 0; x < w - 8; x++)
        {
            int expected = y < top ? y + 8000 : y >= result.PixelHeight - bottom ? y - 47 * 16 + 8000 : y;
            int at = (y * w + x) * 3;
            if (bytes[at] + bytes[at + 1] * 256 != expected || bytes[at + 2] != 0)
                throw new InvalidOperationException("A fixed bar or document pixel changed across a seam.");
        }
        HoverList(Reject);
        ReadingPane(Reject);
        CompositedText(Reject);
        CheckLastByte(Reject);
        CheckRowHashes();
    }

    private static void CompositedText(Action<ScrollCapture.Sequence, BitmapSource> reject)
    {
        // A real 150% WPF text raster, never a desktop read. Frame positions
        // are in eighths of a physical pixel, as in native/core/tests/scroll_layout.cpp.
        const int width = 610, height = 440, header = 42, footer = 26, left = 132, body = 372;
        const int stride = width * 3;
        var doc = new RenderTargetBitmap(body, 2400, 144, 144, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, body, 2400));
            var face = new Typeface("Segoe UI, Microsoft YaHei UI");
            for (int i = 0; i < 72; i++)
            {
                string line = i % 2 == 0 ? $"Section {i + 1} · Daily notes" : $"第 {i + 1} 节，核对日期与内容";
                dc.DrawText(new FormattedText(line, System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, face, 14, Brushes.Black, 1.5), new Point(4 + i * 17 % 51, i * 23));
            }
        }
        doc.Render(visual);
        var raster = new FormatConvertedBitmap(doc, PixelFormats.Bgr24, null, 0);
        var source = new byte[body * 3 * doc.PixelHeight];
        raster.CopyPixels(source, body * 3, 0);
        BitmapSource View(int phase, int time, bool noise = true, bool repeated = false, bool inset = false, bool caret = false)
        {
            int start = phase / 8, blend = phase % 8;
            var bytes = new byte[stride * height];
            for (int y = 0; y < height; ++y)
            {
                int row = repeated ? (start + y) % 69 : start + y;
                var dest = bytes.AsSpan(y * stride, stride);
                dest.Fill((byte)(70 + y * 37 % 135)); // fixed rails
                if (y >= header && y < height - footer)
                {
                    for (int i = 0; i < body * 3; ++i)
                    {
                        int p = row * body * 3 + i;
                        int value = (source[p] * (8 - blend) + source[p + body * 3] * blend + 4) / 8;
                        if (noise && value > 2 && value < 238) value += (time + i * 7 + y * 11) % 5 - 2;
                        dest[left * 3 + i] = (byte)value;
                    }
                }
                if (y is >= 11 and < 24) dest.Slice(245 * 3, 46 * 3).Fill((byte)(90 + time % 90));
                if (caret && y is >= 185 and < 208) dest.Slice(310 * 3, 2 * 3).Fill(14);
                int rail = inset ? left + 203 : width - 16;
                if (inset) dest.Slice(rail * 3, 16 * 3).Fill(246);
                int distance = Math.Abs(y - 96 - start / 10);
                if (distance < 35)
                {
                    int trim = Math.Max(0, distance - 31);
                    dest.Slice((rail + 4 + trim) * 3, (9 - 2 * trim) * 3).Fill((byte)(145 + time % 30));
                }
            }
            var frame = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, bytes, stride);
            frame.Freeze();
            return frame;
        }
        var pages = new ScrollCapture.Sequence(View(0, 0));
        if (pages.Append(View(0, 1)) || pages.Append(View(0, 26)) || pages.Append(View(0, 0, caret: true)) ||
            pages.Height != height) throw new InvalidOperationException("A stationary clock, thumb or caret moved the page.");
        reject(pages, View(501, 0, caret: true));
        var embedded = new ScrollCapture.Sequence(View(0, 0, inset: true));
        if (!embedded.Append(View(97 * 8, 12, inset: true)) || embedded.Height != height + 97)
            throw new InvalidOperationException("An embedded rounded scrollbar blocked a valid match.");
        int position = 0;
        foreach (int step in new[] { 501, 853, 363, 1349, 19, 872, 946, 121, 1708, 357, 278, 744 })
        {
            position += step;
            var frame = View(position, step);
            if (!pages.Append(frame) || Math.Abs(pages.Height - height - position / 8d) > 1 || pages.Append(frame))
                throw new InvalidOperationException($"Smooth text scroll drifted at {position}/8, height {pages.Height}.");
        }
        reject(pages, View(position - 563, 13));
        reject(pages, View(position + height * 8, 63));
        reject(new ScrollCapture.Sequence(View(0, 0, repeated: true)), View(635, 42, repeated: true));
        var exact = new ScrollCapture.Sequence(View(0, 0, false));
        foreach (int advance in new[] { 97, 147, 239, 369 })
            if (!exact.Append(View(advance * 8, advance, false)) || exact.Height != height + advance)
                throw new InvalidOperationException("A changing thumb blocked the text pane.");
        var result = new byte[stride * exact.Height];
        exact.Build().CopyPixels(result, stride, 0);
        for (int y = header; y < exact.Height - footer; ++y)
            if (!result.AsSpan(y * stride + left * 3, body * 3).SequenceEqual(source.AsSpan(y * body * 3, body * 3)))
                throw new InvalidOperationException($"Text changed at a seam on row {y}.");
    }

    private static void ReadingPane(Action<ScrollCapture.Sequence, BitmapSource> reject)
    {
        const int width = 417, height = 260, left = 180, right = 252, header = 33, footer = 14;
        static BitmapSource Page(int start, int clock, bool competing = false, bool corrupt = false)
        {
            var data = new byte[width * height * 3];
            for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
            {
                bool article = x >= left && x < right && y >= header && y < height - footer;
                int row = article ? y + start : (competing && x < left ? y + start / 2 : y) + 2000;
                if (y is >= 6 and < 17 && x is >= 194 and < 230) row = clock;
                if (corrupt && y == 65 && x == 213) row++;
                int i = (y * width + x) * 3;
                data[i] = (byte)row;
                data[i + 1] = (byte)(row >> 8);
                data[i + 2] = (byte)(17 * x + row);
            }
            var page = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, data, width * 3);
            page.Freeze();
            return page;
        }
        var sequence = new ScrollCapture.Sequence(Page(0, 1));
        if (sequence.Append(Page(0, 2))) throw new InvalidOperationException("Clock advanced the document.");
        reject(sequence, Page(66, 3, competing: true));
        reject(sequence, Page(66, 3, corrupt: true));
        foreach (int shift in new[] { 66, 67, 185, 251 })
        {
            if (!sequence.Append(Page(shift, shift)) || sequence.Height != height + shift)
                throw new InvalidOperationException("Narrow document lost between stationary sidebars.");
            reject(sequence, Page(shift - 5, shift + 1));
        }
        var image = sequence.Build();
        var pixels = new byte[image.PixelHeight * width * 3];
        image.CopyPixels(pixels, width * 3, 0);
        for (int y = header; y < image.PixelHeight - footer; ++y)
        for (int x = left; x < right; ++x)
        {
            int i = (y * width + x) * 3;
            if (pixels[i] + pixels[i + 1] * 256 != y || pixels[i + 2] != (byte)(17 * x + y))
                throw new InvalidOperationException("Torn article seam.");
        }
    }

    private static void CheckRowHashes()
    {
        // A single changing channel must locate a seam, even in the partial
        // last word of an odd-width row or in the second hardware hash lane.
        const int width = 355, height = 170, stride = width * 3, shift = 71;
        foreach (int column in new[] { 0, 8, 15, 63, stride - 73, stride - 1 })
        {
            BitmapSource Frame(int start)
            {
                var data = new byte[stride * height];
                for (int y = 0; y < height; y++) data[y * stride + column] = (byte)(start + y);
                var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, data, stride);
                image.Freeze();
                return image;
            }
            var image = ScrollCapture.JoinOverlap(Frame(0), Frame(shift));
            var result = new byte[stride * (height + shift)];
            image.CopyPixels(result, stride, 0);
            for (int y = 0; y < height + shift; y++)
                if (result[y * stride + column] != y)
                    throw new InvalidOperationException("Lost a row identified by a single channel.");
        }
    }

    private static void CheckLastByte(Action<ScrollCapture.Sequence, BitmapSource> reject)
    {
        // Odd stride, multiple scratch tiles, only the final channel differs.
        const int width = 1001, height = 143;
        var data = new byte[width * 3 * height];
        new Random(438).NextBytes(data);
        BitmapSource Frame()
        {
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, data, width * 3);
            image.Freeze();
            return image;
        }
        var original = Frame();
        var pages = new ScrollCapture.Sequence(original);
        if (pages.Append(Frame())) throw new InvalidOperationException("An identical snapshot advanced the page.");
        data[^1] ^= 1;
        reject(pages, Frame());
        data[^1] ^= 1;
        if (pages.Append(Frame()) || pages.Build() != original)
            throw new InvalidOperationException("A rejected final tile replaced the accepted view.");
    }

    private static void HoverList(Action<ScrollCapture.Sequence, BitmapSource> reject)
    {
        // A dark sidebar with sparse, distinct text, fixed bars and a hover
        // highlight under a stationary pointer. The hovered item changes
        // when a different line arrives at the same screen position.
        const int width = 297, height = 414, header = 20, footer = 12, line = 36;
        static bool Ink(int x, int row)
        {
            int dy = row % line - 10;
            if (dy is < 0 or >= 15 || x is < 14 or >= 159) return false;
            int block = (x - 14) / 13;
            return (x - 14) % 13 < 9 && ((row * (block + 11) * 37) % 119 < 37);
        }
        static BitmapSource List(int start, int pointer, bool corrupt = false, bool repeat = false)
        {
            var bytes = new byte[width * height * 3];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int row = start + y;
                bool hover = pointer >= 0 && row / line == (start + pointer) / line;
                bool text = Ink(x, repeat ? row % line : row);
                bool action = hover && x is > 251 and < 264 && row % line is > 11 and < 24;
                int value = y < header || y >= height - footer ? 22 :
                    text || action ? 222 : hover && x is >= 4 and < 288 ? 66 : 39;
                if (corrupt && x == 52 && y == pointer) value = 245;
                bytes.AsSpan((y * width + x) * 3, 3).Fill((byte)value);
            }
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, bytes, width * 3);
            image.Freeze();
            return image;
        }
        var list = new ScrollCapture.Sequence(List(0, -1));
        foreach (int position in new[] { 37, 39, 54, 139, 298, 342, 596, 597 })
        {
            if (!list.Append(List(position, 210)) || list.Height != height + position)
                throw new InvalidOperationException("A hovered list failed to advance by the exact scroll distance.");
        }
        if (list.Append(List(597, -1)) || list.Append(List(597, 137)))
            throw new InvalidOperationException("Moving the pointer alone advanced the list.");
        reject(list, List(557, 210));
        reject(list, List(670, 210, corrupt: true));
        reject(list, List(1100, 210));
        reject(new ScrollCapture.Sequence(List(0, -1, repeat: true)), List(71, 210, repeat: true));
        var result = list.Build();
        var pixels = new byte[result.PixelHeight * width * 3];
        result.CopyPixels(pixels, width * 3, 0);
        for (int y = 0; y < result.PixelHeight; y++)
        for (int x = 0; x < 210; x++)
        {
            int value = pixels[(y * width + x) * 3];
            bool fixedRow = y < header || y >= result.PixelHeight - footer;
            if (fixedRow ? value != 22 : (value == 222) != Ink(x, y))
                throw new InvalidOperationException("Missing or repeated text across a hover transition.");
        }
    }
}
