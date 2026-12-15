using System;
using System.IO;
using System.Linq;
using System.Windows;
using D = System.Drawing;
using System.Drawing.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void SketchChecks()
    {
        string file = Path.Combine(Path.GetTempPath(), $"luobi-{Guid.NewGuid():N}.png");
        bool Rejected()
        {
            try { SketchTrace.Load(file, out _); return false; }
            catch (InvalidDataException e) { return e.Message.Length > 0 && !e.Message.Contains(file); }
        }

        try
        {
            var outline = new D.Point[]
            {
                new(20, 20), new(80, 20), new(80, 60), new(130, 60),
                new(130, 20), new(190, 20), new(190, 120), new(20, 120)
            };
            foreach (var format in new[] { ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.Bmp })
            {
                using var bitmap = new D.Bitmap(240, 140);
                using (var graphics = D.Graphics.FromImage(bitmap))
                {
                    if (format == ImageFormat.Png)
                    {
                        graphics.Clear(D.Color.Transparent);
                        graphics.FillPolygon(D.Brushes.White, outline);
                    }
                    else
                    {
                        var paper = format == ImageFormat.Jpeg ? D.Color.WhiteSmoke : D.Color.Black;
                        graphics.Clear(paper);
                        using var pencil = new D.Pen(format == ImageFormat.Jpeg ? D.Color.Gray : D.Color.White, 2);
                        graphics.DrawPolygon(pencil, outline);
                        graphics.DrawEllipse(pencil, 40, 72, 113, 36);
                        using var eraser = new D.SolidBrush(paper);
                        graphics.FillRectangle(eraser, 70, 116, 2, 8);
                    }
                    graphics.FillEllipse(format == ImageFormat.Jpeg ? D.Brushes.Black : D.Brushes.White, 205, 5, 25, 25);
                }
                bitmap.Save(file, format);
                Point[] shape = SketchTrace.Load(file, out double aspect);
                var bounds = Rect.Empty;
                foreach (Point point in shape) bounds.Union(point);
                Expect(shape.Length is >= 8 and <= 1024 && shape.First() != shape.Last() &&
                    bounds == new Rect(0, 0, 1, 1) && Math.Abs(aspect - 1.7) < .05,
                    format + " largest contour, normalized coordinates and original proportions");
                Expect(shape.Any(p => p.X is > .25 and < .75 && p.Y is > .3 and < .5) &&
                    !shape.Any(p => p.X is > .1 and < .9 && p.Y is > .5 and < .95),
                    format + " keeps the notch, ignores interior lines and small gaps");
            }

            using (var image = new D.Bitmap(128, 128))
            {
                using var g = D.Graphics.FromImage(image);
                g.FillEllipse(D.Brushes.White, 0, 0, 128, 128);
                image.Save(file, ImageFormat.Png);
                var oval = SketchTrace.Load(file, out _);
                Expect(oval.Length is >= 16 and < 128, "smooth small silhouette without pixel staircases");
                g.FillRectangle(D.Brushes.White, 0, 10, 128, 108);
                g.FillRectangle(D.Brushes.White, 10, 0, 108, 128);
                image.Save(file, ImageFormat.Png);
                var cropped = SketchTrace.Load(file, out _);
                Expect(cropped.Length >= 8 && !cropped.Contains(new Point(0, 0)), "transparent image touching all edges");
            }
            using (var image = new D.Bitmap(100, 100)) image.Save(file, ImageFormat.Png);
            Expect(Rejected(), "empty sketch rejected");
            using (var wide = new D.Bitmap(9000, 20)) wide.Save(file, ImageFormat.Png);
            Expect(Rejected(), "oversized sketch rejected");
            File.WriteAllBytes(file, new byte[] { 137, 80, 78, 71 });
            Expect(Rejected(), "corrupt image rejected without exposing path");
        }
        finally { File.Delete(file); }
    }
}
