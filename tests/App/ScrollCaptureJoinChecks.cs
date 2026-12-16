using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class ScrollCaptureJoinChecks
{
    internal static void Run()
    {
        const int w = 168, h = 152, top = 18, bottom = 14;
        static BitmapSource View(int start, bool repeat = false, bool cursor = false, bool badge = false)
        {
            var pixels = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int row = y < top || y >= h - bottom ? y + 8000 : (start + y) % (repeat ? 100 : 8000);
                if (!repeat && x >= w - 8)
                {
                    int thumb = 8 + start / 8;
                    row = x < w - 2 && y >= thumb && y < thumb + 32 ? 9000 : 10000;
                    if (badge && y is >= 90 and < 99 && x < w - 2) row = 11000;
                }
                int at = (y * w + x) * 3;
                pixels[at] = (byte)row;
                pixels[at + 1] = (byte)(row >> 8);
                if (cursor && y == 42 && x == 40) pixels[at + 2] = 128;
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
        CheckLastByte(Reject);
        CheckRowHashes();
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
