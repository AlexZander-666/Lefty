using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Luobi;

// All scenes use synthetic data and drawing primitives, never live commands.
internal sealed partial class TourScene : FrameworkElement
{
    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(TourScene),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Geometry Pointer = Geometry.Parse("M0,0 L2,21 L7,16 L12,25 L16,23 L11,14 L19,13 Z");
    private static readonly Geometry MicStand = Geometry.Parse(
        "M365,45 C365,56 379,56 379,45 M372,53 V57 M368,57 H376");
    private static readonly Geometry Heart = Geometry.Parse("M8 14C6 12 1 9 1 5.5C1 2 5 0 8 4C11 0 15 2 15 5.5C15 9 10 12 8 14Z");
    private static readonly Brush DarkPaper = new SolidColorBrush(Color.FromRgb(35, 35, 35));
    private static readonly Brush PreviewHint = new SolidColorBrush(Color.FromRgb(205, 205, 205));
    private static readonly System.Collections.Generic.Dictionary<string,Geometry> Symbols =
        new[] { "✓", "×", "…", "↓", "⛁", "⧉", "Ⅱ", "■", "☀", "☾", "◐" }
            .ToDictionary(key => key, key => SymbolButtons.GeometryFor(key)!);
    private TourPage page;
    private bool english, removed;
    private KeyMap map = KeyMap.Default;
    private Feature[] header = [], footer = [], menu = [];

    public TourScene() { }
    internal bool ShowsHeaderIcon(Feature feature) => header.Contains(feature);
    internal bool ShowsFooterIcon(Feature feature) => footer.Contains(feature);

    internal double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set { Stop(); SetValue(ProgressProperty, value); }
    }

    internal string ActionKey { get; private set; } = "";

    internal void ShowStep(TourPage current, bool inEnglish, KeyMap keys, bool motion, bool missingTool,
        Func<Feature, string>? shortcut = null)
    {
        page = current;
        english = inEnglish;
        removed = missingTool;
        map = keys;
        if (current is TourPage.Workspace or TourPage.Arrange)
        {
            // Illustrate the visible portion of each bar in its saved order.
            // Resolve placement once, outside the drawing loop.
            var home = keys.Pins.Union(Features.All).Where(keys.OnHome).ToArray();
            header = (keys.HeaderOrder ?? []).Intersect(home).Union(home).Where(keys.OnHeader).Take(8).ToArray();
            footer = (keys.HomeOrder ?? []).Intersect(home).Union(home).Where(f => !keys.OnHeader(f)).Take(11).ToArray();
            menu = keys.MenuFeatures().Take(2).ToArray();
        }
        // Resolve once per lesson, not on every animation frame. A cleared
        // or unavailable binding deliberately suppresses the keyboard hint.
        string KeyFor(Feature command) => shortcut?.Invoke(command) ?? keys.Hint(command);
        ActionKey = missingTool ? "" : current switch
        {
            TourPage.QuickNote => KeyFor(Feature.Save),
            TourPage.Recent => KeyFor(Feature.CopyNote),
            TourPage.Typing => KeyFor(Feature.Simulate),
            TourPage.Capture or TourPage.Scroll => shortcut?.Invoke(Feature.SaveImage) ?? "Ctrl+S",
            _ => ""
        };
        Progress = 1;
        InvalidateVisual();
        if (motion && !removed) Play();
    }

    internal void Stop() => BeginAnimation(ProgressProperty, null);
    internal void Play()
    {
        SetValue(ProgressProperty, 1d);
        double duration = page switch
        {
            TourPage.Capture or TourPage.VoiceModels or TourPage.Scroll => 8,
            TourPage.Arrange => 9,
            TourPage.Recording => 6,
            TourPage.Workspace => 5,
            _ => 3.6
        };
        var run = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(duration)) { FillBehavior = FillBehavior.Stop };
        Timeline.SetDesiredFrameRate(run, 30);
        BeginAnimation(ProgressProperty, run);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var paper = (Brush)FindResource("Paper");
        var ink = (Brush)FindResource("Ink");
        var muted = (Brush)FindResource("Secondary");
        var line = (Brush)FindResource("Edge");
        if (page is TourPage.Capture or TourPage.Recording)
        {
            // The fixture is a white document even when the surrounding tour
            // is dark or gray. Ink belongs to the document, not the controls.
            paper = Brushes.White;
            ink = Brushes.Black;
            muted = Brushes.DimGray;
            line = Brushes.LightGray;
        }
        var type = new Typeface(english ? "Segoe UI" : "Microsoft YaHei UI");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double time = Progress;
        string L(string zh, string en) => english ? en : zh;
        string NameOf(Feature feature) => Features.Name(feature, english);
        double Phase(double start, double end) => Math.Clamp((time - start) / (end - start), 0, 1);
        double Ease(double start, double end)
        {
            double v = Phase(start, end);
            return v * v * (3 - 2 * v);
        }
        void Box(double x, double y, double w, double h, Brush fill, double r = 9, Pen? outline = null) =>
            dc.DrawRoundedRectangle(fill, outline, new Rect(x,y,w,h), r, r);
        void Card(double x, double y, double w, double h)
        {
            dc.PushOpacity(.08);
            Box(x, y+4, w, h, Brushes.Black, 15);
            dc.Pop();
            Box(x,y,w,h,paper,15,new Pen(line,1));
        }
        double Text(string value, double x, double y, Brush color, double size = 15, bool centered = false,
            double maxWidth = double.PositiveInfinity)
        {
            var label = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                type, size, color, dpi);
            if (label.Width > maxWidth) label.SetFontSize(size * maxWidth / label.Width);
            dc.DrawText(label, new Point(centered ? x - label.Width / 2 : x, y - label.Height / 2));
            return label.WidthIncludingTrailingWhitespace;
        }
        void Type(string value, double x, double y, double amount)
        {
            int n = (int)(value.Length * amount);
            double w = Text(value[..n], x, y, ink, 18);
            Box(x + w + 2, y-11, 2, 22, ink, 1);
        }
        void Label(string caption, double x, double y, double width, bool active)
        {
            Box(x - width/2, y-15, width, 30, active ? ink : paper, 8, active ? null : new Pen(line,1));
            Text(caption, x, y, active ? paper : ink, 14, true, width - 12);
        }
        void DrawIcon(Geometry glyph, double x, double y, Brush color, bool fill = false, double thickness = 1.8)
        {
            dc.PushTransform(new TranslateTransform(x-10,y-10));
            dc.PushTransform(new ScaleTransform(20d/24,20d/24));
            dc.DrawGeometry(fill ? color : null, new Pen(color,thickness) { LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, glyph);
            dc.Pop();
            dc.Pop();
        }
        void Icon(Feature command, double x, double y, Brush color) =>
            DrawIcon(FeatureIcons.For(command),x,y,color);
        void Symbol(string glyph, double x, double y, Brush color) =>
            DrawIcon(Symbols[glyph],x,y,color,glyph is "Ⅱ" or "■",glyph == "…" ? 3.8 : 2);
        void ActionBadge(string glyph, double x, double y, bool active)
        {
            Box(x-21,y-15,42,30,active ? ink : paper,8,active ? null : new Pen(line,1));
            Symbol(glyph,x,y,active ? paper : ink);
        }
        void HomeHeader()
        {
            Card(31,12,404,150);
            dc.DrawImage(Wordmark.Bolt,new Rect(48,25,21,21));
            dc.PushOpacityMask(Wordmark.Mask);
            Box(74,24,51,22,ink,0);
            dc.Pop();
            double spacing = Math.Min(36,158d / Math.Max(1,header.Length-1));
            for (int i = 0; i < header.Length; i++) Icon(header[i],148+i*spacing,36,ink);
            dc.PushTransform(new TranslateTransform(330,28));
            var red = (Brush)FindResource("TipRed");
            dc.DrawGeometry(red,new Pen(red,1.4),Heart);
            dc.Pop();
            Icon(Feature.More,370,36,ink);
            Box(398,35,15,2,ink);
            Box(49,113,366,1,line);
        }
        void PointerAt(double x, double y, bool pressed = false)
        {
            dc.PushTransform(new TranslateTransform(x,y));
            if (pressed) dc.DrawEllipse(null,new Pen(Brushes.Gray,1.5),default,8,8);
            dc.PushTransform(new ScaleTransform(.75,.75));
            dc.DrawGeometry(Brushes.Black,new Pen(Brushes.White,1.8) { LineJoin = PenLineJoin.Round },Pointer);
            dc.Pop();
            dc.Pop();
        }
        void PointAt(double x, double y, double click)
        {
            double travel = Ease(click-.32,click);
            double ripple = Phase(click,click+.22);
            dc.PushTransform(new TranslateTransform(x + 45*(1-travel), y + 24*(1-travel)));
            dc.PushOpacity(travel * (1 - Ease(Math.Min(.9,click+.17),Math.Min(1,click+.32))));
            dc.PushOpacity(1-ripple);
            dc.DrawEllipse(null, new Pen(ink, 2), default, ripple*21, ripple*21);
            dc.Pop();
            dc.DrawGeometry(Brushes.Black, new Pen(Brushes.White, 1.6) { LineJoin = PenLineJoin.Round }, Pointer);
            dc.Pop();
            dc.Pop();
        }
        string note = L("明天下午三点见", "Meet tomorrow at 3");
        string revised = L("明天下午四点见", "Meet tomorrow at 4");
        string location = L("湖边书店", "Lakeside Books");
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize),16,16));
        dc.PushTransform(new ScaleTransform(ActualWidth/466, ActualHeight/178));
        if (removed)
        {
            Card(64,32,338,114);
            Text(L("恢复已移除的功能", "Restore removed tools"),233,64,ink,17,true);
            Label(L("托盘菜单 → ", "Tray menu → ") + NameOf(Feature.Favorites),233,106,224,true);
        }
        else switch (page)
        {
            case TourPage.Workspace:
            {
                HomeHeader();
                Type(note,54,84,Phase(.02,.22));
                int group = footer.Length >= 3 ? 2 : 1;
                int first = footer.Length-group;
                double slide = first > 0 ? Ease(.58,.84) : 0;
                for (int i = 0; i < first; i++)
                    Icon(footer[i],61 + (i+group*slide)*34,137,ink);
                if (footer.Length == 0) break;
                double x = 61 + first*34*(1-slide), y = 137-19*Math.Sin(Math.PI*slide);
                for (int i = 0; i < group; ++i)
                {
                    bool selected = time >= .42+i*.08 && first > 0;
                    if (selected) Box(x+i*34-15,y-15,30,30,Brushes.Gainsboro,7,new Pen(DarkPaper,1));
                    Icon(footer[first+i],x+i*34,y,selected ? DarkPaper : ink);
                }
                if (first > 0 && time is >= .24 and < .9)
                {
                    // At five seconds per loop, the initial press lasts 500 ms.
                    double across = Ease(.42,.50)*(group-1)*34;
                    PointerAt(x+across+4,y+4+18*(1-Ease(.24,.32)),time is >= .32 and < .51 or >= .58 and < .84);
                }
                break;
            }
            case TourPage.Arrange:
            {
                HomeHeader();
                int shown = Math.Min(2,footer.Length);
                for (int i = 0; i < shown; i++) Icon(footer[i],61+i*34,137,ink);
                if (menu.Length == 0)
                {
                    Icon(Feature.Favorites,233,83,ink);
                    PointAt(238,83,.48);
                    break;
                }
                bool open = time is >= .09 and < .34 or >= .88;
                bool home = time is >= .52 and < .72;
                bool draggingOut = time is >= .34 and < .52;
                bool draggingBack = time is >= .72 and < .88;
                bool starred = time is >= .52 and < .88;
                if (open || time is >= .80 and < .88)
                {
                    Box(355,21,30,30,Brushes.Gainsboro,8,new Pen(DarkPaper,1));
                    Icon(Feature.More,370,36,DarkPaper);
                }
                if (open) Card(255,54,164,menu.Length == 2 ? 81 : 47);
                for (int i = 0; i < menu.Length; ++i)
                {
                    double row = 77+i*34;
                    double status = menu.Length == 2 ? 69+i*28 : 83;
                    if (starred) Box(49,status-13,178,26,Brushes.Gainsboro,7);
                    Text(starred ? "★" : "☆",67,status,starred ? DarkPaper : muted,18,true);
                    Text(NameOf(menu[i]),86,status,starred ? DarkPaper : ink,14,false,135);
                    if (open)
                    {
                        bool selected = time >= .15+i*.08 && time < .34;
                        if (selected) Box(262,row-16,150,32,Brushes.Gainsboro,7);
                        Icon(menu[i],280,row,selected ? DarkPaper : ink);
                        Text(NameOf(menu[i]),300,row,selected ? DarkPaper : ink,14,false,108);
                    }
                    if (home || draggingOut || draggingBack)
                    {
                        double destination = 61+(shown+i)*34;
                        double outward = Ease(.34,.52), back = Ease(.72,.88);
                        double x = 280 + (destination-280)*outward + (370-(menu.Length-1-i)*34-destination)*back;
                        double y = row + (137-row)*outward - 101*back + Math.Sin(Math.PI*outward)*9;
                        if (draggingOut) Box(destination-15,122,30,30,Brushes.Gainsboro,8,new Pen(DarkPaper,1));
                        Box(x-15,y-15,30,30,Brushes.Gainsboro,8,new Pen(DarkPaper,1));
                        Icon(menu[i],x,y,DarkPaper);
                        if (i == menu.Length-1) PointerAt(x+4,y+3,!home);
                    }
                }
                if (time < .34)
                {
                    double approach = Ease(.09,.15);
                    double across = Ease(.15,.23)*(menu.Length-1)*34;
                    double grip = Ease(.26,.34);
                    PointerAt(370-58*approach-28*grip,36+44*approach+across,
                        time is >= .06 and < .09 or >= .15 and < .25 or >= .32);
                }
                else if (open) PointerAt(370,36);
                break;
            }
            case TourPage.QuickNote:
                double rise = Ease(.65,.82);
                Card(49,43-rise*8,368,60);
                Type(note, 75,73-rise*8, Phase(.06,.55));
                if (ActionKey.Length > 0) Label(ActionKey,233,134,210,time >= .62);
                else
                {
                    ActionBadge("⛁",233,134,time >= .62);
                    PointAt(235,134,.62);
                }
                dc.PushOpacity(rise);
                Text(L("已复制", "Copied"), 377,65,muted,14,true);
                dc.Pop();
                break;
            case TourPage.Recent:
                Card(60,17,346,140);
                Text(NameOf(Feature.Recent),82,42,muted,14);
                Box(71,59 + 40*Ease(.12,.38),324,39,Brushes.Gainsboro);
                Text(location,86,78,time < .27 ? DarkPaper : ink);
                Text(note,86,119,time >= .27 ? DarkPaper : ink);
                string copy = ActionKey.Length > 0 ? ActionKey : "Enter";
                double copyWidth = Math.Clamp(24 + copy.Length * 8, 78, 178);
                Label(time < .64 ? copy : L("已复制", "Copied"),386-copyWidth/2,40,copyWidth,time >= .64);
                PointAt(244,122,.64);
                break;
            case TourPage.VoiceModels:
            {
                Card(32,6,402,164);
                Icon(Feature.VoiceSettings,61,27,ink);
                Text(NameOf(Feature.VoiceSettings),81,27,ink);
                Box(52,43,361,1,line,0);
                Box(52,118,361,1,line,0);
                Text(L("CrispASR · 共享引擎","CrispASR · Shared engine"),58,61,ink,14);
                dc.DrawEllipse(null,new Pen(ink,1.5),new Point(64,99),7,7);
                dc.DrawEllipse(ink,null,new Point(64,99),4,4);
                Text(english ? "Transcribe 2 Nano Q8" : "Qwen3-ASR 0.6B Q4",80,99,ink,14);

                // Downloading a model also installs a missing shared engine
                // from the same source. The tour never contacts a provider.
                void Transfer(double y, double start, double finish)
                {
                    if (time < start)
                    {
                        ActionBadge("↓",369,y,true);
                        return;
                    }
                    double part = Phase(start,finish);
                    if (part == 1) { Text(L("已安装","Installed"),369,y,muted,14,true); return; }
                    Box(264,y+9,144,4,line,2);
                    Box(264,y+9,144*Math.Min(1,part/.45),4,ink,2);
                    Text(part < .45 ? L("下载中…","Downloading…") : part < .73
                        ? L("校验中…","Verifying…") : L("自动导入中…","Importing…"),336,y-5,muted,13,true);
                }
                Transfer(61,.46,.66);
                Transfer(99,.66,.90);
                ActionBadge("✓",369,141,time >= .90);
                const double open = .11, chosen = .46;
                if (time < open)
                    PointerAt(371 + 32*(1-Ease(open-.1,open)),99,time >= open-.025);
                else if (time < chosen)
                {
                    Box(32,6,402,164,new SolidColorBrush(Color.FromArgb(85,0,0,0)),15);
                    Card(72,22,322,132);
                    Text(L("选择下载来源","Download source"),233,44,ink,15,true);
                    Text(L("Qwen3-ASR + 共享引擎","Nano Q8 + shared engine"),233,68,muted,14,true);
                    bool selected = time >= .28;
                    Label(L("国内链接","China mirror"),159,106,136,selected && !english);
                    Label(L("国外链接","Original source"),307,106,136,selected && english);
                    Text(L("导入本地文件…","Import local file…"),233,137,muted,13,true);
                    double t = Ease(open,.28);
                    PointerAt(369 + ((english ? 307 : 159)-369)*t,99 + 7*t,time >= chosen-.03);
                }
                else if (time >= .90 && time < .99)
                    PointerAt(390 - 20*Ease(.90,.96),141,time >= .96);
                break;
            }
            case TourPage.Dictation:
                Card(51,16,364,144);
                bool recording = time >= .1 && time < .43;
                dc.DrawEllipse(recording ? Brushes.DimGray : Brushes.Black, null, new Point(372,47), 17,17);
                Box(368,37,8,13,Brushes.White,4);
                dc.DrawGeometry(null,new Pen(Brushes.White,1.7),MicStand);
                if (recording)
                {
                    for (int i = 0; i < 24; i++)
                    {
                        double height = 4 + 21 * Math.Abs(Math.Sin(time * 32 + i * .6) * Math.Sin(i * .4));
                        Box(76 + i * 7,47 - height / 2,4,height,muted,2);
                    }
                }
                else if (time < .1) Text(NameOf(Feature.Voice),73,47,muted);
                else Text(L("听写完成", "Transcribed"),73,47,muted);
                PointAt(372,47,.43);
                Box(72,72,322,1,line);
                dc.PushOpacity(Ease(.43,.52));
                Type(note,77,107,Phase(.45,.8));
                dc.Pop();
                break;
            case TourPage.Capture:
            {
                Card(21,8,424,102);
                Text(location,52,42,ink,17);
                Text(L("周六 15:00","Saturday, 3 PM"),52,76,muted,15);
                Text("1234 5678",315,76,muted,16);
                double select = Ease(.02,.17);
                var corner = new Point(35 + 396*select,20 + 78*select);
                Selection(dc,new Rect(new Point(35,20),corner),time >= .17);
                if (time < .17)
                {
                    PointerAt(corner.X,corner.Y,true);
                    break;
                }
                var bar = CaptureTools(dc,time);
                Point from = new(220,68), to = new(english ? 179 : 135,42), label = new(232,42);
                Point patchStart = new(309,64), patchEnd = new(405,88);
                Point Travel(Point a, Point b, double start, double end) => a + (b-a)*Ease(start,end);
                if (time >= .32)
                    new CaptureMark(MarkKind.Arrow,SnipMarkup.DefaultInk,2.6,
                        new[] { from,Travel(from,to,.32,.40) },"").Draw(dc);
                if (time >= .53)
                {
                    string annotation = L("这里见", "Meet here");
                    if (time < .66) TextFrame(dc,new Rect(label.X-5,label.Y-12,106,24));
                    Text(annotation[..(int)(annotation.Length*Phase(.53,.61))],label.X,label.Y,Brushes.DodgerBlue,17);
                }
                if (time is >= .75 and < .84)
                    Selection(dc,new Rect(patchStart,Travel(patchStart,patchEnd,.75,.84)));
                else if (time >= .84)
                {
                    Box(patchStart.X,patchStart.Y,96,24,paper,0);
                    for (int i = 0; i < 12; i++)
                    for (int j = 0; j < 3; j++)
                    {
                        dc.PushOpacity(.14 + ((i*3+j*7+i*j)%5)*.11);
                        Box(patchStart.X+8*i,patchStart.Y+8*j,8,8,ink,0);
                        dc.Pop();
                    }
                }
                if (time >= .91)
                {
                    Box(bar.Save.X-70,103,110,23,DarkPaper,6,new Pen(Brushes.DimGray,1));
                    Text(ActionKey.Length == 0 ? "PNG" : ActionKey + "   ·   PNG",
                        bar.Save.X-15,114.5,Brushes.White,13,true,100);
                }
                var mouse = time switch
                {
                    < .25 => Travel(corner,bar.Arrow,.17,.25),
                    < .32 => Travel(bar.Arrow,from,.26,.32),
                    < .40 => Travel(from,to,.32,.40),
                    < .47 => Travel(to,bar.Text,.40,.47),
                    < .61 => Travel(bar.Text,new Point(330,50),.48,.54),
                    < .69 => Travel(new Point(330,50),bar.Mosaic,.61,.69),
                    < .75 => Travel(bar.Mosaic,patchStart,.70,.75),
                    < .84 => Travel(patchStart,patchEnd,.75,.84),
                    _ => Travel(patchEnd,bar.Save,.84,.93)
                };
                if (time < .98)
                    PointerAt(mouse.X,mouse.Y,time is >= .32 and < .40 or >= .75 and < .84 or >= .93);
                break;
            }
            case TourPage.Scroll:
            {
                var document = ScrollRows();
                bool editing = time >= .85;
                double distance = 48 * (Ease(.16,.32) + Ease(.40,.56) + Ease(.64,.80));
                dc.PushClip(new RectangleGeometry(new Rect(19,38,240,96)));
                dc.PushTransform(new TranslateTransform(19,38-distance));
                ScrollDocument(dc,document,time);
                dc.Pop();
                dc.Pop();
                Selection(dc,new Rect(19,38,240,96));
                double wheel = Phase(.16,.32) + Phase(.40,.56) + Phase(.64,.80);
                if (!editing) PointerAt(194,75);
                if (time is >= .78 and < .85) Label("Enter",139,155,88,time >= .82);
                if (editing)
                {
                    Text(L("长图标注","Annotate the capture"),139,19,ink,15,true);
                    Label(ActionKey.Length == 0 ? "PNG" : ActionKey + "   ·   PNG",139,155,142,true);
                }
                if (time is >= .16 and < .8)
                {
                    double y = 88 + 12*(wheel%1);
                    var arrow = new Pen(Brushes.White,2);
                    dc.DrawLine(arrow,new Point(225,y-16),new Point(225,y));
                    dc.DrawLine(arrow,new Point(220,y-5),new Point(225,y));
                    dc.DrawLine(arrow,new Point(230,y-5),new Point(225,y));
                }
                if (time < .08) break;
                const double ratio = .55;
                double captured = (96 + distance)*ratio;
                var thumbnail = new Rect(295,11,240*ratio,captured);
                Box(267,5,188,captured+32,DarkPaper,10);
                dc.PushClip(new RectangleGeometry(thumbnail));
                dc.PushTransform(new TranslateTransform(thumbnail.Left,thumbnail.Top));
                dc.PushTransform(new ScaleTransform(ratio,ratio));
                ScrollDocument(dc,document,time);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.DrawRectangle(null,new Pen(Brushes.White,2),thumbnail);
                if (distance > 0)
                {
                    var viewport = new Rect(thumbnail.Left+2,thumbnail.Top+2+distance*ratio,240*ratio-4,96*ratio-4);
                    Selection(dc,viewport);
                    dc.DrawRectangle(null,new Pen(Brushes.Gray,1) { DashStyle = DashStyles.Dash },viewport);
                }
                Text(editing ? L("长图预览","Full preview") : L("ESC 取消     ENTER 确认","ESC Cancel     ENTER Confirm"),
                    361,thumbnail.Bottom+13,PreviewHint,12,true,176);
                break;
            }
            case TourPage.Recording:
            {
                Card(23,12,420,151);
                Text(location,58,54,ink,17);
                Box(59,78,143,5,line,2);
                if (time < .14)
                {
                    double start = 392;
                    if (map.Enabled(Feature.Scan)) start -= 32;
                    if (map.Enabled(Feature.Scroll)) start -= 32;
                    Box(start-17,121,435-start+17,32,DarkPaper,8);
                    if (map.Enabled(Feature.Scan)) { Icon(Feature.Scan,start,137,Brushes.White); start += 32; }
                    if (map.Enabled(Feature.Scroll)) Icon(Feature.Scroll,start,137,Brushes.White);
                    if (time >= .09) Box(379,124,26,26,Brushes.White,6);
                    Icon(Feature.Record,392,137,time >= .09 ? Brushes.Black : Brushes.White);
                    Symbol("×",420,137,Brushes.White);
                    PointerAt(393,137,time >= .09);
                    break;
                }
                double region = Ease(.14,.35);
                var area = new Rect(46,28,196*region,75*region);
                Selection(dc,area,time is >= .35 and < .64);
                if (time < .35)
                {
                    PointerAt(area.Right,area.Bottom,true);
                    break;
                }
                if (time < .64)
                {
                    // Options are a separate pointer action. The keycap floats
                    // outside the toolbar because Enter starts capture directly.
                    Box(166,115,76,34,DarkPaper,7);
                    Symbol("…",186,132,Brushes.White);
                    Symbol("×",222,132,Brushes.White);
                    Text(L("按一次","Press once"),338,42,muted,14,true);
                    bool pressed = time >= .57;
                    Box(291,61,94,35,pressed ? Brushes.Black : paper,7,new Pen(ink,1));
                    Text("Enter",338,78,pressed ? Brushes.White : ink,17,true);
                    break;
                }
                Box(47,115,194,35,DarkPaper,8);
                dc.DrawEllipse(Brushes.White,null,new Point(64,132),4,4);
                Text($"00:{(int)((time-.64)*6):00}",78,132,Brushes.White,15);
                Symbol("Ⅱ",151,132,Brushes.White);
                bool stop = time >= .9;
                if (stop) Box(169,119,26,26,Brushes.White,6);
                Symbol("■",182,132,stop ? Brushes.Black : Brushes.White);
                Text("MP4",220,132,Brushes.White,13,true);
                Text(L("录制中","Recording"),338,52,ink,17,true);
                Text(L("无声 MP4","Silent MP4"),338,79,muted,14,true);
                if (stop)
                {
                    Box(250,118,166,29,DarkPaper,6);
                    Text(L("停止并保存","Stop and save"),333,132,Brushes.White,14,true);
                }
                PointerAt(232-47*Ease(.79,.92),150-15*Ease(.79,.92));
                break;
            }
#if !LEFTY_LITE
            case TourPage.Translation:
                Card(43,14,380,150);
                Type(note,65,44,Phase(.05,.36));
                dc.PushOpacity(Ease(.44,.55));
                Box(58,73,350,77,Brushes.Gainsboro);
                Text(L("中文 → 英文", "English → Chinese"),72,93,DarkPaper,13);
                Text(L("Meet tomorrow at 3", "明天下午三点见"),72,125,DarkPaper,17);
                ActionBadge("⧉",354,96,time >= .8);
                PointAt(359,96,.8);
                dc.Pop();
                break;
#endif
            case TourPage.Typing:
                Icon(Feature.StartTyping,179,30,ink);
                Text(NameOf(Feature.StartTyping),199,30,ink,15);
                Card(51,53,364,55);
                if (ActionKey.Length > 0)
                {
                    if (time < .25) Text(L("点选目标文本框", "Focus the target field"),76,80,muted,15);
                    else Type(revised,76,80,Phase(.42,.87));
                    PointAt(98,80,.24);
                    Label(Tour.TypingPrompt(ActionKey,english),233,141,326,time >= .40);
                }
                else
                {
                    Text(L("请先设置确认键", "Set a confirmation key first"),233,80,ink,16,true);
                    Icon(Feature.Shortcuts,233,141,ink);
                }
                break;
            case TourPage.Appearance:
                bool dark = time is >= .35 and < .72;
                bool gray = time >= .72;
                Box(92,26,282,82,dark ? DarkPaper : gray ? Brushes.Gainsboro : Brushes.White,15,new Pen(line,1));
                Text(revised,233,67,dark ? Brushes.White : DarkPaper,17,true);
                ActionBadge("☀",168,145,!dark && !gray);
                ActionBadge("☾",233,145,dark);
                ActionBadge("◐",298,145,gray);
                if (time < .42) PointAt(233,145,.35);
                else PointAt(298,145,.72);
                break;
        }
        dc.Pop();
        dc.Pop();
    }
}
