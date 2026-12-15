using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class SketchTrace
{
    internal static Point[] Load(string path, out double aspect)
    {
        try
        {
            byte[] pixels = Read(path, out int width, out int height);
            byte[] contrast = Contrast(pixels, width, height);
            int cutoff = Threshold(contrast);

            // Bridge small gaps between pencil strokes. Leave an empty frame for the edge walk.
            int radius = Math.Max(width, height) >= 480 ? 2 : 1;
            int pad = radius + 1, stride = width + 2 * pad;
            var ink = new bool[stride * (height + 2 * pad)];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (contrast[y * width + x] <= cutoff) continue;
                for (int row = y + 1; row <= y + 1 + 2 * radius; row++)
                    Array.Fill(ink, true, row * stride + x + 1, 2 * radius + 1);
            }

            var outline = LargestOutline(ink, stride);
            var bounds = Rect.Empty;
            foreach (var point in outline) bounds.Union(point);
            double w = bounds.Width - 2 * radius, h = bounds.Height - 2 * radius;
            if (w < 10 || h < 10)
                throw new InvalidDataException("未识别到清晰的外形。请用纯色背景、闭合线条或透明底剪影。");
            aspect = w / h;
            return Silhouette.Normalize(Smooth(outline));
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or NotSupportedException or FormatException or OverflowException
            or System.Runtime.InteropServices.COMException)
        {
            throw new InvalidDataException("无法读取素描。请检查图片后重试，支持 PNG、JPG 和 BMP。", ex);
        }
    }

    private static byte[] Read(string path, out int width, out int height)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 16 * 1024 * 1024)
            throw new InvalidDataException("图片过大，请选择不超过 16 MB 的素描。");
        // Inspect dimensions before decoding pixels. Never trust the filename extension.
        int first = stream.ReadByte(), second = stream.ReadByte();
        stream.Position = 0;
        const BitmapCreateOptions options = BitmapCreateOptions.IgnoreColorProfile;
        const BitmapCacheOption cache = BitmapCacheOption.None;
        BitmapDecoder decoder = (first, second) switch
        {
            (137, 80) => new PngBitmapDecoder(stream, options, cache),
            (255, 216) => new JpegBitmapDecoder(stream, options, cache),
            (66, 77) => new BmpBitmapDecoder(stream, options, cache),
            _ => throw new InvalidDataException("请选择 PNG、JPG 或 BMP 图片。")
        };
        BitmapSource source = decoder.Frames[0];
        int side = Math.Max(source.PixelWidth, source.PixelHeight);
        if (side > 8192 || (long)source.PixelWidth * source.PixelHeight > 24_000_000)
            throw new InvalidDataException("请缩小图片，最长边不超过 8192 像素，总计不超过 2400 万像素。");
        if (side > 768)
            source = new TransformedBitmap(source, new ScaleTransform(768.0 / side, 768.0 / side));
        width = source.PixelWidth;
        height = source.PixelHeight;
        var pixels = new byte[width * height * 4];
        new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    private static byte[] Contrast(byte[] pixels, int width, int height)
    {
        // On a transparent canvas the silhouette is in alpha. On paper compare
        // against the median border luminance so both polarities work.
        var border = new List<byte>();
        var score = new byte[width * height];
        int transparent = 0;
        for (int i = 0; i < score.Length; i++)
        {
            int p = i * 4;
            score[i] = (byte)((29 * pixels[p] + 150 * pixels[p + 1] + 77 * pixels[p + 2]) >> 8);
            if (i / width != 0 && i / width != height - 1 && i % width != 0 && i % width != width - 1)
                continue;
            border.Add(score[i]);
            if (pixels[p + 3] < 32) transparent++;
        }
        border.Sort();
        int paper = border[border.Count / 2];
        for (int i = 0; i < score.Length; i++)
        {
            byte alpha = pixels[i * 4 + 3];
            score[i] = transparent > border.Count / 50 ? alpha : (byte)(Math.Abs(score[i] - paper) * alpha / 255);
        }
        return score;
    }

    // Otsu's split separates background noise from strokes without requiring black ink.
    private static int Threshold(byte[] values)
    {
        var histogram = new int[256];
        double sum = 0;
        foreach (byte value in values) { histogram[value]++; sum += value; }
        double best = 0, lowSum = 0;
        int split = 0, lowCount = 0;
        for (int i = 0; i < histogram.Length; i++)
        {
            lowCount += histogram[i];
            lowSum += i * histogram[i];
            int highCount = values.Length - lowCount;
            if (lowCount == 0 || highCount == 0) continue;
            double difference = lowSum / lowCount - (sum - lowSum) / highCount;
            double variance = difference * difference * lowCount * highCount;
            if (variance > best) { best = variance; split = i; }
        }
        return Math.Max(16, split);
    }

    private static List<Point> LargestOutline(bool[] ink, int stride)
    {
        // Walk clockwise around each connected component, keeping ink to our right.
        // The area enclosed by the outer edge ignores all internal pencil details.
        int[] step = { 1, stride, -1, -stride };
        int[] rightPixel = { 0, -1, -stride - 1, -stride };
        var pending = new Stack<int>();
        var best = new List<Point>();
        int largest = 0;
        for (int seed = 0; seed < ink.Length; seed++)
        {
            if (!ink[seed]) continue;
            var edge = new List<Point>();
            int vertex = seed, direction = 0, area = 0;
            do
            {
                vertex += step[direction];
                int x = vertex % stride;
                if (direction == 1) area += x;
                if (direction == 3) area -= x;
                int next = direction;
                if (!ink[vertex + rightPixel[direction]]) next = (direction + 1) % 4;
                else if (ink[vertex + rightPixel[(direction + 3) % 4]]) next = (direction + 3) % 4;
                edge.Add(new Point(x, vertex / stride));
                direction = next;
            } while (vertex != seed);
            if (area > largest) { best = edge; largest = area; }

            pending.Push(seed);
            ink[seed] = false;
            while (pending.TryPop(out int i))
            foreach (int offset in step)
            {
                if (!ink[i + offset]) continue;
                ink[i + offset] = false;
                pending.Push(i + offset);
            }
        }
        return best;
    }

    // Average equally spaced perimeter samples before simplification so that
    // enlarging a small sketch does not also enlarge the pixel staircase.
    private static IEnumerable<Point> Smooth(List<Point> edge)
    {
        const int radius = 3;
        int n = edge.Count;
        Vector sum = default;
        for (int i = n - radius; i < n + radius; i++) sum += (Vector)edge[i % n];
        for (int i = 0; i < n; i++)
        {
            sum += (Vector)edge[(i + radius) % n];
            yield return (Point)(sum / (2 * radius + 1));
            sum -= (Vector)edge[(i + n - radius) % n];
        }
    }
}
