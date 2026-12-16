using System;
using System.Globalization;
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
    private static readonly Brush Jade = new SolidColorBrush(Color.FromRgb(26, 115, 101));
    private static readonly Brush Mint = new SolidColorBrush(Color.FromRgb(207, 242, 227));
    private static readonly Brush DarkPaper = new SolidColorBrush(Color.FromRgb(35, 35, 35));
    private static readonly Brush Rust = new SolidColorBrush(Color.FromRgb(174, 82, 47));
    private TourPage page;
    private bool english, removed;
    private KeyMap map = KeyMap.Default;

    public TourScene() { }
    internal bool ShowsHeaderIcon(Feature feature) =>
        (feature != Feature.Translate || Features.TranslationAvailable) && map.Enabled(feature);

    internal double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set { Stop(); SetValue(ProgressProperty, value); }
    }

    internal void ShowStep(TourPage current, bool inEnglish, KeyMap keys, bool motion, bool missingTool)
    {
        page = current;
        english = inEnglish;
        removed = missingTool;
        map = keys;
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
            TourPage.Capture => 8,
            TourPage.Arrange or TourPage.Scroll => 6,
            TourPage.VoiceModels or TourPage.Recording or TourPage.Uninstall => 5,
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
        double Text(string value, double x, double y, Brush color, double size = 15, bool centered = false)
        {
            var label = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                type, size, color, dpi);
            dc.DrawText(label, new Point(centered ? x - label.Width / 2 : x, y - label.Height / 2));
            return label.WidthIncludingTrailingWhitespace;
        }
        void Type(string value, double x, double y, double amount)
        {
            int n = (int)(value.Length * amount);
            double w = Text(value[..n], x, y, ink, 18);
            Box(x + w + 2, y-11, 2, 22, Jade, 1);
        }
        void Label(string caption, double x, double y, double width, bool active)
        {
            Box(x - width/2, y-15, width, 30, active ? Jade : paper, 8, active ? null : new Pen(line,1));
            Text(caption, x, y, active ? Brushes.White : ink, 14, true);
        }
        void Icon(Feature command, double x, double y, Brush color)
        {
            dc.PushTransform(new TranslateTransform(x-10,y-10));
            dc.PushTransform(new ScaleTransform(20d/24,20d/24));
            dc.DrawGeometry(null, new Pen(color,1.8) { LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, FeatureIcons.For(command));
            dc.Pop();
            dc.Pop();
        }
        void HomeHeader()
        {
            Card(31,12,404,150);
            dc.DrawImage(Wordmark.Bolt,new Rect(48,25,21,21));
            dc.PushOpacityMask(Wordmark.Mask);
            Box(74,24,51,22,ink,0);
            dc.Pop();
            double left = 148;
            foreach (var f in new[] { Feature.FileSearch, Feature.Appearance, Feature.Pin, Feature.Translate })
            {
                if (!ShowsHeaderIcon(f)) continue;
                Icon(f,left,36,ink);
                left += 34;
            }
            if (map.Enabled(Feature.StartTyping) && map.Enabled(Feature.Simulate)) Icon(Feature.StartTyping,336,36,ink);
            Icon(Feature.More,370,36,ink);
            Box(398,35,15,2,ink);
            Box(49,113,366,1,line);
        }
        void Check(double x, double y, string name, bool selected)
        {
            Box(x,y-8,16,16,selected ? Jade : paper,4,new Pen(selected ? Jade : muted,1));
            if (selected)
            {
                var stroke = new Pen(Brushes.White,2);
                dc.DrawLine(stroke,new Point(x+3,y),new Point(x+7,y+4));
                dc.DrawLine(stroke,new Point(x+7,y+4),new Point(x+13,y-4));
            }
            Text(name,x+25,y,ink,14);
        }
        void PointerAt(double x, double y, bool pressed = false)
        {
            dc.PushTransform(new TranslateTransform(x,y));
            if (pressed) dc.DrawEllipse(null,new Pen(Sky,1.5),default,8,8);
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
            dc.DrawEllipse(null, new Pen(Jade, 2), default, ripple*21, ripple*21);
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
                HomeHeader();
                Type(note,54,84,Phase(.02,.38));
                double pos = 61;
                double slide = Ease(.56,.81);
                bool moving = map.Enabled(Feature.Favorites);
                foreach (var f in new[] { Feature.Voice, Feature.Scan, Feature.Entry, Feature.Recent, Feature.Search, Feature.Shortcuts })
                {
                    if (!map.Enabled(f) && !(f == Feature.Scan && (map.Enabled(Feature.Record) || map.Enabled(Feature.Scroll)))) continue;
                    Icon(f,pos + (moving ? slide*34 : 0),137,ink);
                    pos += 34;
                }
                if (moving)
                {
                    double x = pos + (61-pos)*slide, y = 137 - 19*Math.Sin(Math.PI*slide);
                    if (time >= .48) Box(x-15,y-15,30,30,Mint);
                    Icon(Feature.Favorites,x,y,time >= .48 ? Jade : ink);
                    PointAt(x+3,y+3,.48);
                }
                break;
            case TourPage.Arrange:
            {
                HomeHeader();
                Text(note,54,83,ink,16);
                if (map.Enabled(Feature.Voice)) Icon(Feature.Voice,61,137,ink);
                if (map.Enabled(Feature.Scan)) Icon(Feature.Scan,95,137,ink);
                bool open = time is >= .10 and < .24 or >= .88;
                bool home = time is >= .44 and < .61;
                bool draggingOut = time is >= .24 and < .44;
                bool draggingBack = time is >= .61 and < .82;
                bool target = open || time is >= .74 and < .87;
                if (target)
                {
                    Box(355,21,30,30,Mint,8,new Pen(Jade,1));
                    Icon(Feature.More,370,36,Jade);
                }
                if (open)
                {
                    Card(255,54,164,81);
                    Box(262,61,150,33,Mint,7);
                    Icon(Feature.Simulate,280,77,Jade);
                    Text(NameOf(Feature.Simulate),300,77,Jade,14);
                    if (map.Enabled(Feature.Tutorial))
                    {
                        Icon(Feature.Tutorial,280,111,ink);
                        Text(NameOf(Feature.Tutorial),300,111,ink,14);
                    }
                }
                if (home || draggingOut || draggingBack)
                {
                    double outward = Ease(.24,.44), back = Ease(.61,.82);
                    double x = 280 - 151*outward + 241*back;
                    double y = 77 + 60*outward - 101*back - (Math.Sin(Math.PI*outward) + Math.Sin(Math.PI*back))*9;
                    if (draggingOut) Box(114,122,30,30,Mint,8,new Pen(Jade,1));
                    Box(x-15,y-15,30,30,Mint,8,new Pen(Jade,1));
                    Icon(Feature.Simulate,x,y,Jade);
                    PointerAt(x+4,y+3,!home);
                }
                else if (open)
                {
                    double toItem = time < .24 ? Ease(.1,.2) : Ease(.88,.98);
                    PointerAt(370 - 86*toItem,36 + 44*toItem);
                }
                else PointerAt(370,36,time is > .07 and < .10 or > .85 and < .88);
                break;
            }
            case TourPage.QuickNote:
                double rise = Ease(.65,.82);
                Card(49,43-rise*8,368,60);
                Type(note, 75,73-rise*8, Phase(.06,.55));
                Label(map.Save.Valid ? map.Save.ToString() : NameOf(Feature.Save), 233,134,210,time >= .62);
                if (!map.Save.Valid) PointAt(263,134,.62);
                dc.PushOpacity(rise);
                Text(L("已复制", "Copied"), 377,65,muted,14,true);
                dc.Pop();
                break;
            case TourPage.Recent:
                Card(60,17,346,140);
                Text(NameOf(Feature.Recent),82,42,muted,14);
                Box(71,59 + 40*Ease(.12,.38),324,39,Mint);
                Text(location,86,78,time < .27 ? Jade : ink);
                Text(note,86,119,time >= .27 ? Jade : ink);
                Label(time < .64 ? "Enter" : L("已复制", "Copied"),347,119,78,time >= .64);
                PointAt(244,122,.64);
                break;
            case TourPage.VoiceModels:
                Card(41,11,384,151);
                Icon(Feature.VoiceSettings,69,36,ink);
                Text(Features.Name(Feature.VoiceSettings,english),90,36,ink);
                Text(english ? "English" : "中文",368,36,muted,14,true);
                Box(59,56,348,35,Mint);
                dc.DrawEllipse(null,new Pen(Jade,1.5),new Point(76,73),7,7);
                dc.DrawEllipse(Jade,null,new Point(76,73),4,4);
                Text(english ? "Transcribe 2 Nano Q8" : "Qwen3-ASR 0.6B Q4",94,73,Jade,15);
                Text(L("导入", "Import"),374,73,Jade,13,true);
                double progress = Phase(.28,.76);
                Box(61,101,344,5,line,2);
                Box(61,101,344*progress,5,Jade,2);
                Text(progress == 1 ? L("已安装", "Installed") : L("共享引擎 + 模型", "Engine + model"),62,132,muted,14);
                Label(progress is > 0 and < 1 ? L("暂停", "Pause") : L("下载", "Download"),260,132,106,progress == 0);
                Label(L("应用", "Apply"),365,132,82,progress == 1);
                PointAt(267,130,.28);
                PointAt(372,130,.88);
                break;
            case TourPage.Dictation:
                Card(51,16,364,144);
                bool recording = time >= .1 && time < .43;
                dc.DrawEllipse(recording ? Rust : Jade, null, new Point(372,47), 17,17);
                Box(368,37,8,13,Brushes.White,4);
                dc.DrawGeometry(null,new Pen(Brushes.White,1.7),MicStand);
                if (recording)
                {
                    for (int i = 0; i < 24; i++)
                    {
                        double height = 4 + 21 * Math.Abs(Math.Sin(time * 32 + i * .6) * Math.Sin(i * .4));
                        Box(76 + i * 7,47 - height / 2,4,height,Rust,2);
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
                Box(35,20,396*select,78*select,Brushes.Transparent,0,new Pen(Sky,2));
                if (time < .17)
                {
                    PointerAt(corner.X,corner.Y,true);
                    break;
                }
                for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    if (i != 1 || j != 1)
                        dc.DrawEllipse(Sky,new Pen(Brushes.White,1.3),new Point(35+198*i,20+39*j),3,3);
                var bar = CaptureTools(dc,time);
                Point from = new(220,68), to = new(english ? 179 : 135,42), label = new(232,42);
                Point patchStart = new(309,64), patchEnd = new(405,88);
                Point Travel(Point a, Point b, double start, double end) => a + (b-a)*Ease(start,end);
                if (time >= .32)
                    new CaptureMark(MarkKind.Arrow,Color.FromRgb(238,66,64),2.6,
                        new[] { from,Travel(from,to,.32,.40) },"").Draw(dc);
                if (time >= .53)
                {
                    string annotation = L("这里见", "Meet here");
                    Text(annotation[..(int)(annotation.Length*Phase(.53,.61))],label.X,label.Y,Scarlet,17);
                }
                if (time is >= .75 and < .84)
                    dc.DrawRectangle(null,new Pen(Scarlet,2),new Rect(patchStart,Travel(patchStart,patchEnd,.75,.84)));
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
                    Text("Ctrl+S   ·   PNG",bar.Save.X-15,114.5,Brushes.White,13,true);
                }
                var mouse = time switch
                {
                    < .25 => Travel(corner,bar.Arrow,.17,.25),
                    < .32 => Travel(bar.Arrow,from,.26,.32),
                    < .40 => Travel(from,to,.32,.40),
                    < .47 => Travel(to,bar.Text,.40,.47),
                    < .61 => Travel(bar.Text,label,.48,.53),
                    < .69 => Travel(label,bar.Mosaic,.61,.69),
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
                double distance = 48 * (Ease(.16,.32) + Ease(.40,.56) + Ease(.64,.80));
                Text(L("在选区内向下滚动","Scroll down inside the frame"),139,19,ink,14,true);
                dc.PushClip(new RectangleGeometry(new Rect(19,38,240,96)));
                dc.PushTransform(new TranslateTransform(19,38-distance));
                dc.DrawDrawing(document);
                dc.Pop();
                dc.Pop();
                dc.DrawRectangle(null,new Pen(Sky,2),new Rect(19,38,240,96));
                Text(L("Enter 完成     Esc 取消","Enter to finish     Esc to cancel"),139,155,muted,13,true);
                double wheel = Phase(.16,.32) + Phase(.40,.56) + Phase(.64,.80);
                PointerAt(194,75);
                if (time is >= .16 and < .8)
                {
                    double y = 88 + 12*(wheel%1);
                    var arrow = new Pen(Sky,2);
                    dc.DrawLine(arrow,new Point(225,y-16),new Point(225,y));
                    dc.DrawLine(arrow,new Point(220,y-5),new Point(225,y));
                    dc.DrawLine(arrow,new Point(230,y-5),new Point(225,y));
                }
                if (time < .08) break;
                const double ratio = .65;
                double captured = (96 + distance)*ratio;
                var thumbnail = new Rect(289,11,240*ratio,captured);
                dc.PushClip(new RectangleGeometry(thumbnail));
                dc.PushTransform(new TranslateTransform(289,11));
                dc.PushTransform(new ScaleTransform(ratio,ratio));
                dc.DrawDrawing(document);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.DrawRectangle(null,new Pen(Sky,2),thumbnail);
                if (distance > 0)
                    dc.DrawRectangle(null,new Pen(Latest,2),new Rect(290,12+distance*ratio,240*ratio-2,96*ratio-2));
                break;
            }
            case TourPage.Recording:
                Card(23,12,420,151);
                double region = Ease(.27,.53);
                Box(46,28,196*region,75*region,Mint,0,new Pen(Sky,2));
                Text(location,58,54,region > .85 ? Jade : ink,17);
                Box(59,78,143,5,region > .85 ? Jade : line,2);
                if (time < .54)
                {
                    double start = 392;
                    if (map.Enabled(Feature.Scan)) start -= 32;
                    if (map.Enabled(Feature.Scroll)) start -= 32;
                    Box(start-17,121,435-start+17,32,DarkPaper,8);
                    if (map.Enabled(Feature.Scan)) { Icon(Feature.Scan,start,137,Brushes.White); start += 32; }
                    if (map.Enabled(Feature.Scroll)) Icon(Feature.Scroll,start,137,Brushes.White);
                    Icon(Feature.Record,392,137,time >= .24 ? Sky : Brushes.White);
                    Text("×",420,137,Brushes.White,22,true);
                    PointAt(392,136,.24);
                }
                dc.PushOpacity(Ease(.54,.62));
                Card(255,24,174,85);
                Icon(Feature.Record,279,47,ink);
                Text("MP4",298,47,ink,14);
                if (time < .86)
                {
                    int seconds = Math.Clamp((int)Math.Ceiling((.86-time)*12),1,3);
                    Text(L($"{seconds} 秒后录制", $"Starting in {seconds}"),342,80,muted,15,true);
                }
                else
                {
                    dc.DrawEllipse(Rust,null,new Point(394,47),5,5);
                    Label(L("停止并保存","Stop and save"),342,81,144,true);
                }
                dc.Pop();
                break;
            case TourPage.Translation:
                Card(43,14,380,150);
                Type(note,65,44,Phase(.05,.36));
                dc.PushOpacity(Ease(.44,.55));
                Box(58,73,350,77,Mint);
                Text(L("中文 → 英文", "English → Chinese"),72,93,Jade,13);
                Text(L("Meet tomorrow at 3", "明天下午三点见"),72,125,Jade,17);
                Label(L("复制译文", "Copy"),354,96,86,time >= .8);
                PointAt(373,96,.8);
                dc.Pop();
                break;
            case TourPage.Typing:
                Icon(Feature.Simulate,131,30,ink);
                Text(NameOf(Feature.Simulate),151,30,ink,15);
                if (map.Simulate.Valid) Text(L("30 秒内确认","Confirm within 30s"),321,30,muted,14,true);
                Card(51,53,364,55);
                if (map.Simulate.Valid)
                {
                    if (time < .25) Text(L("点选目标文本框", "Focus the target field"),76,80,muted,15);
                    else Type(revised,76,80,Phase(.42,.87));
                    PointAt(98,80,.24);
                    Label(map.Simulate.ToString(),233,141,210,time >= .40);
                }
                else
                {
                    Text(L("请先设置确认键", "Set a confirmation key first"),233,80,ink,16,true);
                    Label(NameOf(Feature.Shortcuts),233,141,175,time >= .28);
                }
                break;
            case TourPage.Uninstall:
                Card(40,11,386,151);
                Icon(Feature.Uninstall,69,36,ink);
                Text(Features.Name(Feature.Uninstall,english),91,36,ink);
                Text(L("示例应用", "Sample app"),355,36,muted,14,true);
                if (time < .33)
                {
                    Box(59,56,348,40,Mint);
                    dc.DrawEllipse(Jade,null,new Point(77,76),5,5);
                    Text("Sample Notes",94,76,Jade);
                    Label(L("卸载…","Uninstall…"),332,130,145,true);
                    PointAt(331,130,.26);
                }
                else
                {
                    Check(63,67,L("示例文件夹","Sample folder"),true);
                    Check(63,96,L("示例注册表项","Sample registry key"),time < .69);
                    Text(time < .69 ? L("将永久删除 2 项","2 for permanent deletion")
                        : L("将永久删除 1 项","1 for permanent deletion"),63,133,ink,13);
                    Label(L("确认卸载","Confirm uninstall"),333,133,148,false);
                    PointAt(71,94,.69);
                }
                break;
            case TourPage.Appearance:
                bool dark = time >= .55;
                Box(92,26,282,82,dark ? DarkPaper : Brushes.White,15,new Pen(line,1));
                Text(revised,233,67,dark ? Brushes.White : DarkPaper,17,true);
                Label(L("明亮", "Light"),137,145,88,!dark);
                Label(L("暗黑", "Dark"),233,145,88,dark);
                Label(L("米白", "Ivory"),329,145,88,false);
                PointAt(233,145,.55);
                break;
        }
        dc.Pop();
        dc.Pop();
    }
}
