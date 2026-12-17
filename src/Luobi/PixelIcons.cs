using System.Windows;
using System.Windows.Media;

namespace Luobi;

// Lefty branding only. Each 11 × 11 grid sits one DIP inside the
// 24 × 24 view box. The caller's stroke supplies the ink in every theme.
internal static class PixelIcons
{
    internal static Geometry? Create(Feature feature)
    {
        var rows = Pattern(feature);
        if (rows == null) return null;
        var icon = new StreamGeometry();
        using (var path = icon.Open())
        {
            // Trace uninterrupted runs along both axes. Long verticals stay
            // solid even when a caller uses round line joins at high DPI.
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 11; x++)
            {
                if (rows[y][x] != '#') continue;
                if (x == 0 || rows[y][x - 1] == '.')
                {
                    int end = x;
                    while (end < 10 && rows[y][end + 1] == '#') end++;
                    if (end > x || (y == 0 || rows[y - 1][x] == '.') && (y == 10 || rows[y + 1][x] == '.'))
                        Bar(path, x, y, end, y);
                }
                if ((y == 0 || rows[y - 1][x] == '.') && y < 10 && rows[y + 1][x] == '#')
                {
                    int end = y + 1;
                    while (end < 10 && rows[end + 1][x] == '#') end++;
                    Bar(path, x, y, x, end);
                }
            }
        }
        icon.Freeze();
        return icon;
    }

    // A narrow closed loop also makes isolated dots visible under flat
    // line caps. Adjacent cells meet at the common 1.7–2.1 DIP pen widths.
    private static void Bar(StreamGeometryContext path, int x, int y, int endX, int endY)
    {
        double left = 2 * x + 1.75, right = 2 * endX + 2.25;
        double top = 2 * y + 1.75, bottom = 2 * endY + 2.25;
        path.BeginFigure(new Point(left, top), false, true);
        path.LineTo(new Point(right, top), true, false);
        path.LineTo(new Point(right, bottom), true, false);
        path.LineTo(new Point(left, bottom), true, false);
    }

    private static string[]? Pattern(Feature feature) => feature switch
    {
        Feature.Logo =>
        [
            "......#####",
            ".....#####.",
            "....#####..",
            "...#####...",
            "..#####....",
            ".##########",
            "##########.",
            "....#####..",
            "...####....",
            "..###......",
            ".##........"
        ],
        Feature.Avatar =>
        [
            "....#####..",
            "...##..##..",
            "...#..##...",
            "..##..#####",
            "..#.......#",
            ".#.......##",
            ".#.#..#..#.",
            "##.#..#.##.",
            "#.......#..",
            ".#######...",
            "..##..##..."
        ],
        _ => null
    };
}
