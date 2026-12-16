using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Luobi;

internal static class Silhouette
{
    private const int MaxPoints = 1024;
    private const int Grid = 256;

    internal static Point[] Normalize(IEnumerable<Point> points)
    {
        const int limit = 65536;
        var samples = points?.Take(limit + 1).ToArray();
        if (samples == null || samples.Length < 3) throw new InvalidDataException("请画出完整的轮廓。");
        if (samples.Length > limit) throw new InvalidDataException("轮廓过于复杂，请减少细节。");
        ScaleToUnit(samples);

        // Closed Douglas-Peucker. Split the most significant bend first so even
        // a very detailed sketch stays within the saved contour point budget.
        var keep = new bool[samples.Length];
        var bends = new PriorityQueue<(int Start, int Mid, int End), double>();
        void Measure(int start, int end)
        {
            var a = samples[start];
            var axis = samples[end % samples.Length] - a;
            double length = axis.LengthSquared, largest = .002 * .002;
            int mid = -1;
            for (int i = start + 1; i < end; ++i)
            {
                var v = samples[i] - a;
                double t = length == 0 ? 0 : Math.Clamp(v * axis / length, 0, 1);
                double error = (v - axis * t).LengthSquared;
                if (error > largest) { mid = i; largest = error; }
            }
            if (mid >= 0) bends.Enqueue((start, mid, end), -largest);
        }
        keep[0] = true;
        Measure(0, samples.Length);
        for (int count = 1; count < MaxPoints && bends.TryDequeue(out var bend, out _); ++count)
        {
            keep[bend.Mid] = true;
            Measure(bend.Start, bend.Mid);
            Measure(bend.Mid, bend.End);
        }
        var result = samples.Where((_, i) => keep[i]).ToArray();
        if (result.Length < 3 || result.Skip(2).All(p =>
                Math.Abs(Vector.CrossProduct(result[1] - result[0], p - result[0])) < 1e-12))
            throw new InvalidDataException("轮廓太窄，请画出有面积的形状。");
        ScaleToUnit(result);
        return result;
    }

    private static void ScaleToUnit(Point[] points)
    {
        double left = points.Min(p => p.X), top = points.Min(p => p.Y);
        double width = points.Max(p => p.X) - left, height = points.Max(p => p.Y) - top;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new InvalidDataException("请画出有宽度和高度的轮廓。");
        for (int i = 0; i < points.Length; i++)
            points[i] = new Point((points[i].X - left) / width, (points[i].Y - top) / height);
    }

    private static void Validate(Point[] points)
    {
        if (points == null || points.Length is < 3 or > MaxPoints ||
            points.Any(p => !(p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1)))
            throw new InvalidDataException("轮廓数据无效，请重新绘制或导入。");
    }

    internal static Geometry GeometryFor(Point[] points, double width, double height)
    {
        Validate(points);
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new InvalidDataException("窗口尺寸无效。");
        Point Scaled(Point p) => new(p.X * width, p.Y * height);
        var path = new StreamGeometry { FillRule = FillRule.EvenOdd };
        using (var context = path.Open())
        {
            context.BeginFigure(Scaled(points[0]), true, true);
            for (int i = 1; i < points.Length; ++i) context.LineTo(Scaled(points[i]), true, false);
        }
        path.Freeze();
        return path;
    }

    internal static Rect Interior(Point[] points, double aspect)
    {
        Validate(points);
        if (!double.IsFinite(aspect) || aspect <= 0) throw new InvalidDataException("窗口比例无效。");
        var contour = points.Select(p => new Point(p.X * Grid, p.Y * Grid)).ToArray();
        var heights = new int[Grid + 1];
        var stack = new int[Grid];
        var blocked = new int[Grid + 1];
        var crossing = new bool[Grid + 1];
        var best = Rect.Empty;
        double bestArea = 0, bestOffset = double.PositiveInfinity;

        void Consider(int left, int right, int bottom, int height)
        {
            const double minimum = Grid * .05;
            const double center = Grid * .5;
            int width = right - left;
            if (Math.Min(width, height) < minimum) return;
            double w = Math.Clamp(height * aspect, minimum, width);
            double h = Math.Clamp(width / aspect, minimum, height);
            double area = w * h;
            if (area < bestArea) return;
            double cx = Math.Clamp(center, left + w / 2, right - w / 2);
            double cy = Math.Clamp(center, bottom - height + h / 2, bottom - h / 2);
            double offset = (cx - center) * (cx - center) + (cy - center) * (cy - center);
            if (area == bestArea && offset >= bestOffset) return;
            bestArea = area;
            bestOffset = offset;
            best = new Rect((cx - w / 2) / Grid, (cy - h / 2) / Grid, w / Grid, h / Grid);
        }

        for (int row = 0; row < Grid; row++)
        {
            MarkEdges(contour, row, blocked, crossing);
            int edges = 0, count = 0;
            bool inside = false;
            for (int x = 0; x <= Grid; ++x)
            {
                inside ^= crossing[x];
                edges += blocked[x];
                heights[x] = x < Grid && inside && edges == 0 ? heights[x] + 1 : 0;

                // Increasing histogram stack enumerates every maximal interior
                // rectangle ending on this row. A final zero flushes the stack.
                while (count > 0 && heights[stack[count - 1]] > heights[x])
                {
                    int h = heights[stack[--count]];
                    int left = count == 0 ? 0 : stack[count - 1] + 1;
                    Consider(left, x, row + 1, h);
                }
                if (x < Grid) stack[count++] = x;
            }
        }
        if (best.IsEmpty) throw new InvalidDataException("轮廓内空间太小，请留出一块较宽的书写区域。");
        return best;
    }

    // Even-odd scanline at the cell center plus a conservative boundary mask.
    // Mark the full projection of each segment within the row: even a hairline
    // notch between sample centers cannot intersect the returned rectangle.
    private static void MarkEdges(Point[] points, int row, int[] blocked, bool[] crossing)
    {
        Array.Clear(blocked);
        Array.Clear(crossing);
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            if (a.Y > b.Y) (a, b) = (b, a);
            if (a.Y > row + 1 || b.Y < row) continue;
            double At(double y) => a.X + (b.X - a.X) * ((y - a.Y) / (b.Y - a.Y));
            double x1 = a.Y >= row ? a.X : At(row);
            double x2 = b.Y <= row + 1 ? b.X : At(row + 1);
            int start = Math.Max(0, (int)Math.Ceiling(Math.Min(x1, x2)) - 1);
            int end = Math.Min(Grid, (int)Math.Floor(Math.Max(x1, x2)) + 1);
            blocked[start]++;
            blocked[end]--;
            if (a.Y <= row + .5 && b.Y > row + .5)
                crossing[(int)At(row + .5)] ^= true;
        }
    }
}
