using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Luobi;

internal sealed partial class TypingAvatar
{
    internal enum Outfit { None, Santa, Spring, Scarf, Detective, Scholar, Night, Crown, Headphones }
    private Outfit costume;
    internal Outfit Costume
    {
        get => costume;
        set
        {
            if (costume == value) return;
            costume = value;
            Array.Clear(layers);
            InvalidateVisual();
        }
    }

    private static readonly Brush Shadow = Paint(200,200,200), Mid = Paint(126,126,126);
    private static readonly Brush Red = Paint(198,48,47), Gold = Paint(247,195,73);
    private Brush shade = Shadow;
    internal Rect SpriteBounds { get; private set; }

    private void SetPalette(Color tint)
    {
        Array.Clear(layers);
        byte gray = Math.Max((byte)100,tint.R);
        accent = gray == 255 ? Light : Paint(gray,gray,gray);
        byte dark = (byte)(gray*200/255);
        shade = dark == 200 ? Shadow : Paint(dark,dark,dark);
    }

    // Hand-traced steps in reference coordinates. 1080 × 900 is only a
    // coordinate system. Each block snaps to physical pixels, with no image
    // buffer, enlarged bitmap, decoder or frame sequence on disk.
    private readonly struct Blocks(DrawingContext dc, Rect area, DpiScale dpi, int bob = 0, Layers? layers = null)
    {
        private double X(int x) => Math.Round((area.X + (x-84)*area.Width/1080)*dpi.DpiScaleX)/dpi.DpiScaleX;
        private double Y(int y) => Math.Round((area.Y + (y+bob-150)*area.Height/900)*dpi.DpiScaleY)/dpi.DpiScaleY;
        internal void Box(int x1,int y1,int x2,int y2,Brush color)
        {
            double left = X(x1), right = X(x2), top = Y(y1), bottom = Y(y2);
            if (left == right || top == bottom) return;
            var box = new Rect(new Point(left,top),new Point(right,bottom));
            if (layers == null) dc.DrawRectangle(color,null,box);
            else layers.Add(color,box);
        }
        internal void Stamp(int x,int y,int cell,ReadOnlySpan<string> rows)
        {
            foreach (string row in rows)
            {
                for (int i = 0; i < row.Length;)
                {
                    int start = i;
                    char pixel = row[i++];
                    while (i < row.Length && row[i] == pixel) i++;
                    Brush? color = pixel switch
                    {
                        '#' => Ink, 'W' => Light, 's' => Shadow, 'm' => Mid, 'B' => Brushes.Black,
                        'r' => Red, 'g' => Gold, _ => null
                    };
                    if (color != null) Box(x+start*cell,y,x+i*cell,y+cell,color);
                }
                y += cell;
            }
        }
    }

    private readonly record struct Pose(IdleMove Move,int Frame,int Lift,int Bob,int LookX,int LookY,
        bool Blink,int Heart,int Rise,int Left,int Right,int Accessory);
    private Pose painted;

    internal static DrawingGroup Emblem(bool blink)
    {
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            var area = new Rect(0,3,184,153);
            var dpi = new DpiScale(1,1);
            using (var colors = new Layers(dc))
                Bolt(new Blocks(dc,area,dpi,layers:colors),Light,Shadow,true);
            Eyes(new Blocks(dc,area,dpi),default(Pose) with { Blink = blink });
        }
        art.Freeze();
        return art;
    }

    private Pose CurrentPose()
    {
        var action = IdleAction;
        int lift = action == IdleMove.None ? 0 :
            (int)Math.Round(3 * Ease(moveAge/.65) * (1-Ease((moveAge-3.35)/.65)));
        int frame = action switch
        {
            IdleMove.Ride or IdleMove.Skate or IdleMove.Flip or IdleMove.Headstand => (int)(moveAge*30),
            IdleMove.Box or IdleMove.Sneeze or IdleMove.Battery or IdleMove.Fly => (int)(moveAge*18),
            _ => lift == 0 ? 0 : (int)(moveAge*5)
        };
        if (action == IdleMove.Extra && extra != null) frame = (int)(moveAge*extra.Fps) % extra.Frames.Length;
        int heart = delight > .25 ? 1+(int)(petAge*7) : 0;
        int bob = action switch
        {
            IdleMove.Nap => 5*lift,
            IdleMove.Stretch => -5*lift,
            IdleMove.Hop => HopOffset(moveAge/4),
            IdleMove.Spark => frame%2 == 0 ? 0 : -10,
            _ => heart > 0 ? -14 : (int)(12*Math.Max(left,right))
        };
        return new Pose(action,frame,lift,bob,(int)Math.Round(gaze.X)*12,(int)Math.Round(gaze.Y)*9,
            blinkOpen < .4,heart,typingBlend > .07 ? (int)Math.Round((1-typingBlend)*160) : -1,
            (int)Math.Round(left*84),(int)Math.Round(right*84),
            accessory == null ? 0 : (int)(costumeAge*accessory.Fps) % accessory.Frames.Length);
    }

    // The window owns desktop travel. Compress the stance on the ground
    // and lift the feet slightly in flight, leaving room for a tall hat.
    private static int HopOffset(double t)
    {
        static int Arc(double f) => -(int)Math.Round(Math.Sin(f*Math.PI)*15);
        if (t < .1) return (int)(t*160);
        if (t <= .4) return Arc((t-.1)/.30);
        if (t < .46) return 17;
        if (t <= .68) return Arc((t-.46)/.22);
        if (t < .74) return 12;
        if (t <= .94) return Arc((t-.74)/.20);
        return (int)((1-t)*150);
    }

    private void DrawLefty(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth/1080,ActualHeight/900);
        if (scale <= 0) return;
        SpriteBounds = new Rect((ActualWidth-1080*scale)/2,(ActualHeight-900*scale)/2,1080*scale,900*scale);
        var dpi = VisualTreeHelper.GetDpi(this);
        var pose = painted = CurrentPose();
        var stage = new Blocks(dc,SpriteBounds,dpi);
        if (pose.Move == IdleMove.Extra && extra != null)
        {
            stage.Stamp(84,150,30,extra.Frames[pose.Frame]);
            return;
        }
        if (pose.Move is IdleMove.Flip or IdleMove.Headstand or IdleMove.Box or IdleMove.Sneeze or IdleMove.Battery)
        {
            PlayTrick(dc,stage,pose,dpi);
            return;
        }
        if (pose.Move is IdleMove.Ride or IdleMove.Fly or IdleMove.Skate)
        {
            TravelPose(dc,stage,pose,dpi);
            return;
        }
        var body = new Blocks(dc,SpriteBounds,dpi,pose.Bob);
        // Draw the first frame and each resize directly. Only build retained
        // paths when another frame actually needs the same pixel grid.
        bool resized = layerBounds != SpriteBounds || layerDpi.DpiScaleX != dpi.DpiScaleX ||
            layerDpi.DpiScaleY != dpi.DpiScaleY;
        if (resized)
        {
            Array.Clear(layers);
            layerBounds = SpriteBounds;
            layerDpi = dpi;
        }
        if (!resized && (uint)pose.Bob < layers.Length)
        {
            ref var layer = ref layers[pose.Bob];
            dc.DrawDrawing(layer.Body ??= Layer(dpi,pose.Bob,false));
            Eyes(body,pose);
            if (accessory != null) Dress(body);
            else if (Costume != Outfit.None) dc.DrawDrawing(layer.Outfit ??= Layer(dpi,pose.Bob,true));
        }
        else
        {
            Bolt(body);
            Eyes(body,pose);
            Dress(body);
        }
        if (pose.Rise >= 0) DrawKeys(stage,pose);
        else if (pose.Lift > 0) Gesture(stage,pose);
        if (pose.Heart > 0) stage.Stamp(204,370-16*pose.Heart,24,Heart);
    }

    // The bolt is ink, fill, then shade. Built-in outfit cells are disjoint.
    // Keep that order and join overlapping bands with a nonzero winding rule.
    private sealed class Layers(DrawingContext dc) : IDisposable
    {
        private readonly List<(Brush Color, StreamGeometry Geometry, StreamGeometryContext Path)> paths = new(4);
        private StreamGeometryContext Path(Brush color)
        {
            foreach (var layer in paths)
                if (layer.Color == color) return layer.Path;
            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
            var path = geometry.Open();
            paths.Add((color,geometry,path));
            return path;
        }
        internal void Add(Brush color, Rect box)
        {
            var path = Path(color);
            path.BeginFigure(box.TopLeft,true,true);
            path.LineTo(box.TopRight,false,false);
            path.LineTo(box.BottomRight,false,false);
            path.LineTo(box.BottomLeft,false,false);
        }
        public void Dispose()
        {
            foreach (var (color,geometry,path) in paths)
            {
                path.Close();
                geometry.Freeze();
                dc.DrawGeometry(color,null,geometry);
            }
        }
    }

    private DrawingGroup Layer(DpiScale dpi,int bob,bool outfit)
    {
        var art = new DrawingGroup();
        using (var dc = art.Open())
        using (var layers = new Layers(dc))
        {
            var grid = new Blocks(dc,SpriteBounds,dpi,bob,layers);
            if (outfit) Dress(grid); else Bolt(grid);
        }
        art.Freeze();
        return art;
    }

    // A keystroke has 13 vertical offsets. Keep only the current size, DPI,
    // tint and outfit. Eyes, hands and downloaded frames remain independent.
    private readonly (DrawingGroup? Body, DrawingGroup? Outfit)[] layers = new (DrawingGroup?,DrawingGroup?)[13];
    private Rect layerBounds;
    private DpiScale layerDpi;

    private void Bolt(Blocks d, bool feet = true) => Bolt(d,accent,shade,feet);

    private static void Bolt(Blocks d, Brush accent, Brush shade, bool feet)
    {
        // Outside contour, in stepped bands from the flat top to the feet.
        d.Box(563,303,860,341,Ink);
        d.Box(522,338,890,415,Ink);
        d.Box(482,398,853,459,Ink);
        d.Box(443,451,815,499,Ink);
        d.Box(443,492,786,536,Ink);
        d.Box(404,508,750,566,Ink);
        d.Box(365,560,735,604,Ink);
        d.Box(365,566,978,663,Ink);
        d.Box(329,603,1013,663,Ink);
        d.Box(295,652,977,707,Ink);
        d.Box(263,707,942,745,Ink);
        d.Box(263,745,904,789,Ink);
        d.Box(232,762,865,827,Ink);
        d.Box(266,826,830,860,Ink);
        d.Box(371,846,830,871,Ink);
        d.Box(371,868,788,908,Ink);
        d.Box(338,897,747,943,Ink);
        d.Box(371,934,708,967,Ink);


        d.Box(574,341,851,413,accent);
        d.Box(547,381,810,455,accent);
        d.Box(523,417,774,492,accent);
        d.Box(485,453,745,533,accent);
        d.Box(449,509,706,599,accent);
        d.Box(410,562,706,604,accent);
        d.Box(410,599,971,659,accent);
        d.Box(372,604,933,703,accent);
        d.Box(335,653,902,741,accent);
        d.Box(304,709,861,785,accent);
        d.Box(275,759,820,827,accent);
        d.Box(418,823,786,866,accent);
        d.Box(418,857,745,900,accent);
        d.Box(385,893,702,937,accent);
        d.Box(275,797,445,826,shade);
        d.Box(418,823,445,845,shade);
        d.Box(385,904,702,937,shade);
        if (!feet) return;
        d.Box(406,956,516,1022,Ink);
        d.Box(600,956,708,1022,Ink);
        d.Box(439,961,482,1000,accent);
        d.Box(632,961,675,1000,accent);
    }

    private static void Eyes(Blocks d,Pose pose)
    {
        bool peek = pose.Move == IdleMove.Peek && pose.Lift > 0;
        int dx = peek ? (pose.Frame%10 < 5 ? -12 : 12)*pose.Lift : pose.LookX;
        int dy = pose.Move is IdleMove.Read or IdleMove.Watch or IdleMove.Doodle ? 6*pose.Lift : pose.LookY;
        bool shut = pose.Blink || pose.Lift == 3 && pose.Move is IdleMove.Nap or IdleMove.Sip;
        for (int side = 0; side <= 1; ++side)
        {
            int x = 489 + side*205 + dx;
            if (pose.Heart > 0)
            {
                d.Box(x-18,699,x+2,722,Brushes.Black);
                d.Box(x+2,676,x+40,699,Brushes.Black);
                d.Box(x+40,699,x+60,722,Brushes.Black);
            }
            else if (shut || peek && pose.Frame%5 == 1 && side == 0)
                d.Box(x-14,703+dy,x+56,726+dy,Brushes.Black);
            else d.Box(x,652+dy,x+42,745+dy,Brushes.Black);
        }
    }

    private static readonly string[] Heart = [".##.##.","#WW#WW#","#WWWWW#",".#WWW#.","..#W#..","...#..."];

    private static readonly string[] Santa =
    [
        "........########....",
        "......##rrrrrrrr#...",
        ".....#rrrrrrrrrrr#..",
        "....#rrrrrrrrr##rr#.",
        "...#rrrrrrrrrr#.###.",
        "..#rrrrrrrrrrr##WWW#",
        ".###############WWW#",
        "#WWWWWWWWWWWWWW#sss#",
        "#ssssssssssssss####.",
        ".##############....."
    ];
    private static readonly string[] Spring =
    [
        ".......###.......",
        "......#ggg#......",
        "....#########....",
        "..##rr#rrr#rr##..",
        ".#rrr#rrrrr#rrr#.",
        ".#rrr#rrrrr#rrr#.",
        "#################",
        "#gggggg###gggggg#",
        "#rrrrr#ggg#rrrrr#",
        "#################"
    ];
    private static readonly string[] Knot =
    [
        "..g..",".rgr.","rg#gr",".rgr.","..g..",".r.r.",".r.r."
    ];
    private static readonly string[] Detective =
    [
        "......####......",
        "....##ssss##....",
        "...#mmWmmWmm#...",
        "..#WWmWWWWmWW#..",
        "..#mmWmmWmmWm#..",
        ".#sssWssWssWs#..",
        "################",
        "#mmmmmmmm#ssss#.",
        ".########.####.."
    ];
    private static readonly string[] Scholar =
    [
        ".........####.........",
        "......###mmmm###......",
        "...###mmmmmmmmmm###...",
        "###mmmmmmmWWmmmmmmm###",
        "..###mmmmmmmssssssss#.",
        "....###mmmmmm###....#.",
        ".....##########.....#.",
        ".....#mmmmmmmm#....###",
        ".....##########....#s#",
        "...................#s#"
    ];
    private static readonly string[] Night =
    [
        "....##########......",
        "...#ss#mmssmmm##....",
        "..#ss#mmssmmssmm#...",
        ".#ss#mmssmmss##mm#..",
        ".#s#mmssmmssm#.##m#.",
        "#s#mmssmmssmm#...##.",
        "###############..##.",
        "#WWWWWWWWWWWWW#.#WW#",
        "###############.#ss#",
        ".................##."
    ];
    private static readonly string[] Crown =
    [
        ".......##.......",
        "##....#WW#....##",
        "#W#...#WW#...#W#",
        "#WW#.#WWWW#.#WW#",
        "#WWW#WWWWWW#WWW#",
        ".#WWWWmmWWWWWW#.",
        ".#ssssmmssssss#.",
        ".##############."
    ];
    private static readonly string[] Scarf =
    [
        ".....###################",
        "....#msmmsmmsmmsmmsmmsm#",
        "....#msmmsmmsmmsmmsmmsm#",
        "...####################.",
        "..#msmm#................",
        ".#msmm#.................",
        "#msmm#..................",
        ".####..................."
    ];
    private static readonly string[] EarPad =
    [
        ".###.","#mmm#","#Wsm#","#Wsm#","#Wsm#","#mmm#",".###."
    ];

    private void Dress(Blocks d)
    {
        if (accessory != null)
        {
            d.Stamp(84,150,30,accessory.Frames[painted.Accessory]);
            return;
        }
        switch (Costume)
        {
            case Outfit.Santa: d.Stamp(535,175,18,Santa); break;
            case Outfit.Spring:
                d.Stamp(533,171,20,Spring);
                d.Stamp(808,359,14,Knot);
                break;
            case Outfit.Scarf: d.Stamp(272,798,22,Scarf); break;
            case Outfit.Detective: d.Stamp(471,177,22,Detective); break;
            case Outfit.Scholar: d.Stamp(466,181,22,Scholar); break;
            case Outfit.Night: d.Stamp(536,171,20,Night); break;
            case Outfit.Crown: d.Stamp(535,178,22,Crown); break;
            case Outfit.Headphones:
                d.Box(506,232,857,269,Ink);
                d.Box(450,267,526,306,Ink);
                d.Box(835,267,903,306,Ink);
                d.Box(416,305,458,382,Ink);
                d.Box(387,378,425,627,Ink);
                d.Box(896,301,932,631,Ink);
                d.Stamp(324,588,24,EarPad);
                d.Stamp(860,588,24,EarPad);
                break;
        }
    }

    private void Hand(Blocks d,int x,int y)
    {
        d.Box(x-53,y-49,x+53,y+49,Ink);
        d.Box(x-30,y-26,x+30,y+26,accent);
    }

    private void DrawKeys(Blocks d,Pose pose)
    {
        int y = 870 + pose.Rise;
        d.Box(240,y,1016,y+158,Ink);
        d.Box(262,y+120,994,y+136,Mid);
        for (int i = 0; i < 6; i++)
        {
            int x = 328 + 120*i;
            bool down = i == 1 && pose.Left > 42 || i == 4 && pose.Right > 42;
            int top = y+(down ? 55 : 32);
            d.Box(x-47,top,x+47,top+53,down ? Light : Shadow);
        }
        Hand(d,448-pose.Rise,835+pose.Left);
        Hand(d,808+pose.Rise,835+pose.Right);
    }

    private static readonly string[] Zed = ["#######","#WWWWW#","####W##","..#W#..",".#W###.","#WWWWW#","#######"];
    private static readonly string[] Flash = ["...##..","..#W#..",".#WW#..","#WWWWW#","..#WW#.","..#W#..","..##..."];
    private static readonly string[] Flake = ["..#..",".#W#.","#WWW#",".#W#.","..#.."];

    private void Gesture(Blocks d,Pose pose)
    {
        int lift = pose.Lift, frame = pose.Frame;
        int pulse = frame%3;
        switch (pose.Move)
        {
            case IdleMove.Nap:
                d.Stamp(246,383-22*(frame/2%4),20,Zed);
                if (frame%8 >= 4) d.Stamp(151,248,12,Zed);
                break;
            case IdleMove.Sip:
            {
                int top = 886-30*lift;
                d.Box(240,top,428,top+188,Ink);
                d.Box(266,top+21,402,top+165,Light);
                d.Box(266,top+65,402,top+165,Mid);
                d.Box(222,top,446,top+24,Ink);
                d.Box(358,top-26,380,top+38,Ink);
                d.Box(358,top-26,590,top-7,Ink);
                if (lift == 3) d.Box(309,top+125-22*pulse,332,top+143-22*pulse,Light);
                Hand(d,247,top+94);
                break;
            }
            case IdleMove.Peek:
            {
                int edge = 136+46*lift;
                d.Box(119,498,edge,1022,Ink);
                d.Box(143,519,edge-21,1000,Shadow);
                Hand(d,edge,729+12*pulse);
                break;
            }
            case IdleMove.Doodle:
            {
                d.Box(330,871,923,1020,Ink);
                d.Box(353,893,900,999,Light);
                int strokes = Math.Clamp(frame-3,0,12);
                for (int i = 0; i <= strokes; i++)
                {
                    int y = 923+(i/2%2)*23;
                    d.Box(401+28*i,y,429+28*i,y+23,Mid);
                }
                int x = 401+28*strokes, tip = 923+(strokes/2%2)*23 - (3-lift)*12;
                for (int j = 0; j < 5; j++)
                {
                    d.Box(x+j*21,tip-j*21,x+41+j*21,tip+42-j*21,Ink);
                    d.Box(x+10+j*21,tip+9-j*21,x+31+j*21,tip+30-j*21,Shadow);
                }
                d.Box(x,tip,x+23,tip+23,Brushes.Black);
                Hand(d,x+101,tip-82);
                break;
            }
            case IdleMove.Read:
            {
                int y = 872-22*lift;
                d.Box(331,y,875,y+198,Ink);
                d.Box(354,y+22,589,y+170,Light);
                d.Box(615,y+22,852,y+170,Light);
                for (int i = 0; i < 3; ++i)
                {
                    int row = y+48+i*36;
                    d.Box(377,row,538+(i%2)*23,row+15,Mid);
                    d.Box(642,row,791+(i%2)*23,row+15,Mid);
                }
                int page = 821-35*(frame%7);
                d.Box(page,y+18,page+20,y+167,Shadow);
                Hand(d,329,y+119);
                Hand(d,874,y+119);
                break;
            }
            case IdleMove.Spark:
                d.Stamp(195,435-40*pulse,15+pulse*2,Flash);
                d.Stamp(989,308+46*pulse,18,Flash);
                if (pulse != 1) d.Stamp(961,824,13,Flash);
                break;
            case IdleMove.Stretch:
            {
                int top = 637-80*lift+10*pulse;
                d.Box(231,top,272,731,Ink);
                d.Box(231,692,354,731,Ink);
                d.Box(1040,top,1081,647,Ink);
                d.Box(974,608,1080,647,Ink);
                Hand(d,251,top);
                Hand(d,1060,top);
                break;
            }
            case IdleMove.Snow:
                for (int i = 0; i < 5; ++i)
                    d.Stamp(i%2 == 0 ? 115+17*((frame+i)%4) : 1017,183+(i*149+29*frame)%716,16,Flake);
                break;
            case IdleMove.Watch:
            {
                int y = 972-32*lift;
                d.Box(602,y-42,898,y+55,Ink);
                d.Box(718,y-92,896,y+101,Ink);
                d.Box(740,y-70,874,y+78,Light);
                d.Box(795,y-52,817,y+14,Ink);
                if (pulse == 0) d.Box(757,y-8,810,y+14,Ink);
                else if (pulse == 1) d.Box(806,y-8,856,y+14,Ink);
                else d.Box(795,y+5,817,y+58,Ink);
                Hand(d,600,y);
                break;
            }
            case IdleMove.Hop:
                int width = 102+pose.Bob*2;
                d.Box(557-width,1024,557+width,1042,Mid);
                if (pose.Bob < 0)
                {
                    d.Box(296,876,312,952,Mid);
                    d.Box(837,874,854,941,Mid);
                }
                break;
        }
    }
}
