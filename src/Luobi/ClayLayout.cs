using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Luobi;

internal readonly record struct ClayPlace(double X, double Y, double Scale)
{
    internal bool Valid => X is >= 0 and <= 1 && Y is >= 0 and <= 1 && Scale is >= .55 and <= 1.9;
}

internal sealed record ClayCell(Feature Feature, Geometry Shape, Point Center, double Radius, double Scale);

internal static class ClayLayout
{
    internal static Point[] DefaultOutline()
    {
        static double Curve(double n) => Math.CopySign(Math.Pow(Math.Abs(n), .53), n);
        return Enumerable.Range(0, 112).Select(i => new Point(
            .5 + .5 * Curve(Math.Cos(Math.Tau * i / 112)), .5 + .5 * Curve(Math.Sin(Math.Tau * i / 112)))).ToArray();
    }

    internal static Rect WritingArea(Rect safe, Appearance style, double width, double height)
    {
        var place = style.Places?.GetValueOrDefault(Feature.Desk) ?? default;
        if (!place.Valid) place = new(.5, .5, 1);
        double w = Math.Min(safe.Width, Math.Max(320, safe.Width * .68 * place.Scale));
        double h = Math.Min(safe.Height, Math.Max(148, safe.Height * .62 * place.Scale));
        double x = Math.Clamp(place.X * width - w / 2, safe.Left, safe.Right - w);
        double y = Math.Clamp(place.Y * height - h / 2, safe.Top, safe.Bottom - h);
        return new Rect(x, y, w, h);
    }

    // Sample the available space once. A two-pass distance transform keeps
    // button labels away from narrow notches, holes and the writing surface.
    private sealed class Site(Point center, double room)
    {
        internal Point Center => center;
        internal double Room => room;
        internal double Nearest = double.PositiveInfinity;
    }

    private static List<Site> Candidates(Point[] outline, double w, double h, Rect reserved)
    {
        const int step = 6;
        int cols = (int)Math.Ceiling(w / step) + 1, rows = (int)Math.Ceiling(h / step) + 1;
        var room = new double[cols, rows];
        List<double> cuts = new();
        for (int j = 1; j < rows - 1; j++)
        {
            cuts.Clear();
            double y = j * step / h;
            var a = outline[^1];
            foreach (var b in outline)
            {
                if ((a.Y > y) != (b.Y > y)) cuts.Add((a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y)) * w);
                a = b;
            }
            cuts.Sort();
            int edge = 0;
            for (int i = 1; i < cols - 1; i++)
            {
                while (edge < cuts.Count && cuts[edge] < i * step) edge++;
                if ((edge & 1) == 0 || reserved.Contains(i * step, j * step)) continue;
                room[i, j] = Math.Min(Math.Min(room[i-1,j], room[i,j-1]) + step,
                    Math.Min(room[i-1,j-1], room[i+1,j-1]) + 1.414 * step);
            }
        }
        var result = new List<Site>();
        for (int j = rows - 2; j > 0; j--)
        for (int i = cols - 2; i > 0; i--)
        {
            double d = room[i,j] = Math.Min(room[i,j], Math.Min(Math.Min(room[i+1,j], room[i,j+1]) + step,
                Math.Min(room[i+1,j+1], room[i-1,j+1]) + 1.414 * step));
            if (d >= 30) result.Add(new Site(new Point(i * step, j * step), d - 5));
        }
        return result;
    }

    // Split a convex polygon along the size-adjusted perpendicular bisector.
    // Both neighbors use the same boundary with a small gutter on either side.
    private static List<Point> Cut(List<Point> polygon, Point p, Point q, double scale, double other)
    {
        Vector axis = q - p;
        double length = axis.Length;
        axis /= length;
        double offset = Math.Clamp(length * scale / (scale + other), 28, length - 28) - 2;
        double Distance(Point v) => (v - p) * axis - offset;
        var clipped = new List<Point>();
        var a = polygon[^1];
        double da = Distance(a);
        foreach (var b in polygon)
        {
            double db = Distance(b);
            if ((da <= 0) != (db <= 0)) clipped.Add(a + (b - a) * (da / (da - db)));
            if (db <= 0) clipped.Add(b);
            a = b;
            da = db;
        }
        return clipped;
    }

    private static Geometry Rounded(List<Point> polygon)
    {
        var path = new StreamGeometry();
        using var ctx = path.Open();
        for (int i = 0; i < polygon.Count; i++)
        {
            var point = polygon[i];
            Point Toward(int index)
            {
                Vector v = polygon[(index + polygon.Count) % polygon.Count] - point;
                return point + v * Math.Min(.38, 23 / Math.Max(.01, v.Length));
            }
            if (i == 0) ctx.BeginFigure(Toward(i-1), true, true);
            else ctx.LineTo(Toward(i-1), true, true);
            ctx.QuadraticBezierTo(point, Toward(i+1), true, true);
        }
        return path;
    }

    internal static Feature[] Actions(KeyMap map)
    {
        var actions = map.Pins.Where(f => Features.OnBar(f) && f != Feature.Drag).ToList();
        if (map.Enabled(Feature.Pick) && !actions.Contains(Feature.Pick)) actions.Add(Feature.Pick);
        return actions.ToArray();
    }

    internal static List<ClayCell> Cells(Appearance style, KeyMap map, ShapeLayout layout)
    {
        var (w, h, safe) = layout;
        var sites = Candidates(style.Outline, w, h, safe);
        var seeds = new List<(Feature Action, Site Site, double Scale)>();
        var actions = Actions(map);
        foreach (var f in actions.OrderByDescending(f => style.Places?.ContainsKey(f) == true)
            .ThenByDescending(f => f == Feature.Pick))
        {
            var place = style.Places?.GetValueOrDefault(f) ?? default;
            var wish = new Point(place.X * w, place.Y * h);
            Site? best = null;
            double score = double.NegativeInfinity;
            foreach (var s in sites)
            {
                if (s.Nearest < 68) continue;
                double value = place.Valid ? -(wish - s.Center).LengthSquared :
                    Math.Min(s.Room, 100) + .34 * Math.Min(s.Nearest, 420) + .05 * Math.Min(s.Room, 180);
                if (value > score) { best = s; score = value; }
            }
            if (best == null) break;
            seeds.Add((f, best, place.Valid ? place.Scale : 1));
            foreach (var site in sites) site.Nearest = Math.Min(site.Nearest, (site.Center - best.Center).Length);
        }
        var outline = Silhouette.GeometryFor(style.Outline, w, h);
        var mask = Geometry.Combine(outline, new RectangleGeometry(safe, 20, 20), GeometryCombineMode.Exclude, null);
        var cells = new List<ClayCell>();
        foreach (var (action, site, scale) in seeds)
        {
            List<Point> polygon = [new(0,0), new(w,0), new(w,h), new(0,h)];
            double radius = site.Room;
            foreach (var (_, other, otherScale) in seeds)
            {
                if (other == site) continue;
                double distance = (other.Center - site.Center).Length;
                radius = Math.Min(radius, Math.Clamp(distance * scale / (scale + otherScale), 28, distance - 28) - 3);
                polygon = Cut(polygon, site.Center, other.Center, scale, otherScale);
            }
            var region = Geometry.Combine(mask, Rounded(polygon), GeometryCombineMode.Intersect, null);
            if (!region.FillContains(new EllipseGeometry(site.Center, 19, 19))) continue;
            region.Freeze();
            cells.Add(new(action, region, site.Center, radius, scale));
        }
        return cells.OrderBy(c => Array.IndexOf(actions, c.Feature)).ToList();
    }

    private static readonly Color[] Tones =
    [
        Color.FromRgb(104, 190, 170), Color.FromRgb(140, 158, 222), Color.FromRgb(230, 149, 127),
        Color.FromRgb(196, 152, 217), Color.FromRgb(232, 184, 103), Color.FromRgb(128, 190, 221)
    ];
    internal static Brush Fill(Appearance style, int index)
    {
        var tint = Tones[index % Tones.Length];
        var paper = style.Dark ? Color.FromRgb(25, 27, 32) : style.Ivory ? Color.FromRgb(255, 242, 217) : Colors.White;
        var accent = Palette.Accent(style);
        double mix = style.Accent == "#202020" ? 0 : .35;
        Color Blend(double strength)
        {
            byte Channel(byte bg, byte source, byte color) =>
                (byte)Math.Round(bg * (1 - strength) + (source * (1 - mix) + color * mix) * strength);
            return Color.FromRgb(Channel(paper.R, tint.R, accent.R), Channel(paper.G, tint.G, accent.G), Channel(paper.B, tint.B, accent.B));
        }
        var brush = new RadialGradientBrush(Blend(style.Dark ? .45 : .29), Blend(style.Dark ? .22 : .66))
        {
            GradientOrigin = new Point(.27, .12), Center = new Point(.42, .38), RadiusX = .83, RadiusY = .86
        };
        brush.Freeze();
        return brush;
    }

    internal static Rect Preview(Canvas layer, Appearance style, KeyMap map, double width, double height)
    {
        layer.Children.Clear();
        var layout = ShapeLayout.Fit(style, new Size(1270, 800));
        var scale = new ScaleTransform(width / layout.Width, height / layout.Height);
        var cells = Cells(style, map, layout);
        for (int i = 0; i < cells.Count; ++i)
        {
            var cell = cells[i];
            var path = new Path { Data = cell.Shape, Fill = Fill(style, i), RenderTransform = scale };
            layer.Children.Add(path);
            var dot = new Path { Width = 24, Height = 24, Data = FeatureIcons.For(cell.Feature),
                Stroke = style.Dark ? Brushes.White : Brushes.Black, StrokeThickness = 2.1,
                RenderTransform = new ScaleTransform(.55, .55) };
            var center = scale.Transform(cell.Center);
            Canvas.SetLeft(dot, center.X - 6.6);
            Canvas.SetTop(dot, center.Y - 6.6);
            layer.Children.Add(dot);
        }
        return scale.TransformBounds(layout.Content);
    }
}
