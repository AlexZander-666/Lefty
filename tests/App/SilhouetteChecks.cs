using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Luobi;

internal static partial class Checks
{
    private static void SilhouetteChecks()
    {
        static bool Rejected(Action action)
        {
            try { action(); return false; }
            catch (InvalidDataException) { return true; }
        }

        var box = Silhouette.Normalize(new Point[] {
            new(-70, 2), new(-70, 2), new(50, 2), new(130, 2), new(130, 3), new(-70, 3), new(-70, 2)
        });
        Expect(box.Length == 4 && box[0] == new Point(0, 0) && box[2] == new Point(1, 1),
            "normalize each axis and remove redundant samples");
        var wide = Silhouette.Interior(box, 2);
        Expect(wide.Width > .98 && wide.Height == wide.Width / 2 && Math.Abs(wide.Y + wide.Height / 2 - .5) < .01,
            "wide layout centered in a rectangular outline");

        var oval = Silhouette.Normalize(Enumerable.Range(0, 6001).Select(i =>
            new Point(200 * Math.Cos(Math.Tau * i / 6000), 70 * Math.Sin(Math.Tau * i / 6000))));
        var ovalSpace = Silhouette.Interior(oval, 1);
        Expect(oval.Length is >= 16 and <= 1024 && oval[0] != oval[^1] && ovalSpace.Width > .68 &&
            ovalSpace.Height == ovalSpace.Width, "dense oval is simplified while preserving its interior");

        // A notch much narrower than a grid cell can still cut through every toolbar row.
        Point[] notch = { new(0, 0), new(.5001, 0), new(.5001, .9), new(.5002, .9),
            new(.5002, 0), new(1, 0), new(1, 1), new(0, 1) };
        var safe = Silhouette.Interior(notch, .5);
        Expect(safe.Height > .95 && (safe.Right < .5001 || safe.Left > .5002),
            "subpixel notch cannot cross the content");
        Point[] heart = { new(0, .2), new(.25, 0), new(.5, .18), new(.75, 0), new(1, .2),
            new(.97, .45), new(.5, 1), new(.03, .45) };
        var core = Silhouette.Interior(heart, 1.5);
        var path = Silhouette.GeometryFor(heart, 800, 600);
        Expect(path.IsFrozen && path is StreamGeometry { FillRule: FillRule.EvenOdd } &&
            path.Bounds == new Rect(0, 0, 800, 600) && !path.FillContains(new Point(400, 20)),
            "preview and window use the same closed contour");
        Expect(core.Width > .57 && core.Top > .18 &&
            path.FillContains(new RectangleGeometry(new Rect(core.X * 800, core.Y * 600, core.Width * 800, core.Height * 600))),
            "heart leaves an unclipped editing surface");
        Point[] crossing = { new(0, 0), new(1, 1), new(0, 1), new(1, 0) };
        var lobe = Silhouette.Interior(crossing, 1);
        Expect(lobe.Width > .31 && (lobe.Bottom < .5 || lobe.Top > .5),
            "self-intersection uses one complete even-odd lobe");
        var complex = Enumerable.Range(0, 4096).Select(i => new Point(i % 2, i));
        Expect(Silhouette.Normalize(complex).Length == 1024 &&
            Rejected(() => Silhouette.Normalize(Enumerable.Repeat(new Point(), 65537))),
            "bounded drawing input and saved point count");
        Expect(Rejected(() => Silhouette.Normalize(new Point[] { new(0, 0), new(1, 1), new(2, 2) })) &&
            Rejected(() => Silhouette.Normalize(new Point[] { new(1, 1), new(2, 2), new(0, 0) })) &&
            Rejected(() => Silhouette.Normalize(new Point[] { new(0, 0), new(double.NaN, 1), new(1, 0) })),
            "invalid or collinear drawing rejected");
        Expect(Rejected(() => Silhouette.Interior(new Point[] { new(0, 0), new(1, .99), new(1, 1) }, 1)) &&
            Rejected(() => Silhouette.Interior(box, 0)) &&
            Rejected(() => Silhouette.GeometryFor(new Point[] { new(0, 0), new(1, 0), new(2, 1) }, 200, 200)),
            "thin outline, invalid aspect and corrupt coordinates rejected");
    }
}
