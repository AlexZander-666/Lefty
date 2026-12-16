using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Luobi;

internal sealed partial class TourScene
{
    private static readonly Brush Sky = new SolidColorBrush(Color.FromRgb(79,223,255));
    private static readonly Brush Latest = new SolidColorBrush(Color.FromRgb(194,248,155));
    private static readonly Brush Selected = new SolidColorBrush(Color.FromRgb(43,85,101));
    private static readonly Brush Scarlet = new SolidColorBrush(Color.FromRgb(238,66,64));
    private static readonly Geometry Redo = Geometry.Parse("M15 14L20 9L15 4M20 9H10A5 5 0 0 0 10 19H13");
    private static readonly Geometry Cancel = Geometry.Parse("M5 5L19 19M19 5L5 19");
    private static readonly Geometry ReadText = Geometry.Parse("M3 8V4H7M17 4H21V8M21 16V20H17M7 20H3V16M7 17L12 6L17 17M9 13H15");
    private static readonly MarkKind[] Kinds = [MarkKind.Rectangle, MarkKind.Ellipse, MarkKind.Pen,
        MarkKind.Arrow, MarkKind.Text, MarkKind.Number, MarkKind.Highlight, MarkKind.Mosaic, MarkKind.Mask];
    private static readonly Geometry[] Glyphs = Array.ConvertAll(Kinds,Snip.MarkIcon);
    private static readonly Feature[] Outputs = [Feature.Scroll, Feature.Record, Feature.Scan, Feature.CopyFull, Feature.PinCapture];
    private DrawingGroup? rows;
    private bool rowsEnglish;

    // Reuse the selector's geometries. Return the actual target centers so
    // removing a shortcut or tool cannot shift the simulated click off target.
    private (Point Arrow, Point Text, Point Mosaic, Point Save) CaptureTools(DrawingContext dc, double time)
    {
        int count = Kinds.Length + 5 + (map.Enabled(Feature.CopyCapture) ? 1 : 0);
        foreach (Feature f in Outputs) if (map.Enabled(f)) ++count;
        double width = count*21 + 22, x = (466 - width)/2 + 16;
        const double y = 146;
        dc.DrawRoundedRectangle(DarkPaper,null,new Rect((466-width)/2,y-16,width,32),8,8);
        void Draw(Geometry glyph, bool active = false, bool enabled = true, bool fill = false)
        {
            Brush brush = active ? Sky : enabled ? Brushes.White : Brushes.DimGray;
            if (active) dc.DrawRoundedRectangle(Selected,null,new Rect(x-10,y-11,20,22),5,5);
            dc.PushTransform(new TranslateTransform(x-8,y-8));
            dc.PushTransform(new ScaleTransform(2d/3,2d/3));
            dc.DrawGeometry(fill ? brush : null,new Pen(brush,2.1) { LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },glyph);
            dc.Pop();
            dc.Pop();
            x += 21;
        }
        void Divider()
        {
            dc.DrawLine(new Pen(Brushes.DimGray,1),new Point(x-8,y-7),new Point(x-8,y+7));
            x += 5;
        }
        MarkKind? active = time switch
        {
            < .25 => null, < .47 => MarkKind.Arrow, < .69 => MarkKind.Text, _ => MarkKind.Mosaic
        };
        Point arrow = default, label = default, mosaic = default;
        for (int i = 0; i < Kinds.Length; i++)
        {
            if (Kinds[i] == MarkKind.Arrow) arrow = new Point(x,y);
            if (Kinds[i] == MarkKind.Text) label = new Point(x,y);
            if (Kinds[i] == MarkKind.Mosaic) mosaic = new Point(x,y);
            Draw(Glyphs[i],Kinds[i] == active,fill: Kinds[i] == MarkKind.Mosaic);
        }
        dc.DrawEllipse(Scarlet,new Pen(Brushes.White,1),new Point(x,y),5,5);
        x += 21;
        Draw(FeatureIcons.For(Feature.Undo),enabled: time >= .40);
        Draw(Redo,enabled:false);
        Divider();
        foreach (Feature f in Outputs)
        {
            if (!map.Enabled(f)) continue;
            var geometry = f == Feature.Scan ? ReadText : FeatureIcons.For(f == Feature.PinCapture ? Feature.Pin : f);
            Draw(geometry,enabled:time < .40 || f is not (Feature.Scroll or Feature.Record));
        }
        var save = new Point(x,y);
        Draw(FeatureIcons.For(Feature.SaveImage),time >= .91);
        Divider();
        Draw(Cancel);
        if (map.Enabled(Feature.CopyCapture)) Draw(FeatureIcons.For(Feature.CopyCapture));
        return (arrow,label,mosaic,save);
    }

    // The scrolling content and its thumbnail are two clipped views of a
    // single synthetic document. No capture session or input events are used.
    private DrawingGroup ScrollRows()
    {
        if (rows != null && rowsEnglish == english) return rows;
        string[] titles = english
            ? ["Project notes","Design review","Team meeting","New ideas","Field notes",
                "Reading list","Book club","Photo walk","Weekend plans","Travel journal"]
            : ["项目笔记","设计评审","小组会议","灵感收集","调研记录","阅读清单","读书会","摄影散步","周末计划","旅行手记"];
        var type = new Typeface(english ? "Segoe UI" : "Microsoft YaHei UI");
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(DarkPaper,null,new Rect(0,0,240,titles.Length*24));
            for (int i = 0; i < titles.Length; i++)
            {
                var title = new FormattedText($"{i+1:00}     {titles[i]}",CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,type,15,Brushes.White,1);
                dc.DrawText(title,new Point(13,12 + i*24 - title.Height/2));
            }
        }
        group.Freeze();
        rowsEnglish = english;
        return rows = group;
    }
}
