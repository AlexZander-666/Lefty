using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Luobi;

// All scenes use synthetic data and drawing primitives, never live commands.
internal sealed class TourScene : FrameworkElement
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
    private static readonly ImageBrush Mark = new(new BitmapImage(new Uri("pack://application:,,,/Mark.png")));
    private TourPage page;
    private bool english, removed;
    private KeyMap map = KeyMap.Default;

    public TourScene() { }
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
        double duration = page is TourPage.VoiceModels or TourPage.Recording or TourPage.Uninstall ? 5 : 3.6;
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
        double Phase(double start, double end) => Math.Clamp((time - start) / (end - start), 0, 1);
        double Ease(double start, double end)
        {
            double v = Phase(start, end);
            return v * v * (3 - 2 * v);
        }
        void Box(double x, double y, double w, double h, Brush fill, double r = 9, Pen? outline = null) =>
            dc.DrawRoundedRectangle(fill, outline, new Rect(x,y,w,h), r,r);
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
        void Tool(ref double right, double y, Feature f, string name, double width, bool active)
        {
            if (!map.Enabled(f)) return;
            right -= width;
            Box(right,y-17,width,34,DarkPaper,7);
            if (active) Box(right+3,y-14,width-6,28,Brushes.White,5);
            Brush fg = active ? DarkPaper : Brushes.White;
            Icon(f,right+18,y,fg);
            Text(name,right+33,y,fg,13);
            right -= 3;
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
        void Modes(bool recording)
        {
            double right = 440;
            if (page == TourPage.Capture)
            {
                Box(331,119,109,34,DarkPaper,7);
                Text(L("隐藏左助 B","Hide Lefty B"),385,136,Brushes.White,13,true);
                right = 328;
            }
            Tool(ref right,136,Feature.Record,L("录屏 R","Record R"),105,recording);
            Tool(ref right,136,Feature.Scroll,L("长截图 S","Scroll S"),103,false);
            Tool(ref right,136,Feature.Scan,L("截图 A","Capture A"),111,!recording);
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
            Label(L("更多 → 常用功能", "More → Favorites"),233,106,190,true);
        }
        else switch (page)
        {
            case TourPage.Workspace:
                Card(31,12,404,150);
                dc.PushOpacityMask(Mark);
                Box(48,25,21,21,ink,0);
                dc.Pop();
                double left = 92;
                foreach (var f in new[] { Feature.Appearance, Feature.Pin, Feature.Translate })
                {
                    if (!map.Enabled(f)) continue;
                    Icon(f,left,36,ink);
                    left += 34;
                }
                if (map.Enabled(Feature.StartTyping) && map.Enabled(Feature.Simulate)) Icon(Feature.StartTyping,336,36,ink);
                Box(355,21,30,30,time < .5 ? paper : Mint);
                Icon(Feature.More,370,36,time < .5 ? ink : Jade);
                Box(398,35,15,2,ink);
                Type(note,54,84,Phase(.02,.38));
                Box(49,113,366,1,line);
                double pos = 61;
                foreach (var f in new[] { Feature.Voice, Feature.Scan, Feature.Entry, Feature.Recent, Feature.Copy, Feature.Follow })
                {
                    if (!map.Enabled(f) && !(f == Feature.Scan && (map.Enabled(Feature.Record) || map.Enabled(Feature.Scroll)))) continue;
                    Icon(f,pos,137,ink);
                    pos += 34;
                }
                dc.PushOpacity(Ease(.5,.61));
                Card(249,54,163,96);
                Box(256,61,149,39,Mint);
                Icon(Feature.Favorites,278,80,Jade);
                Text(Features.Name(Feature.Favorites,english),298,80,Jade,14);
                Icon(Feature.Shortcuts,278,122,ink);
                Text(Features.Name(Feature.Shortcuts,english),298,122,ink,14);
                dc.Pop();
                PointAt(371,37,.5);
                break;
            case TourPage.QuickNote:
                double rise = Ease(.65,.82);
                Card(49,43-rise*8,368,60);
                Type(note, 75,73-rise*8, Phase(.06,.55));
                Label(map.Save.Valid ? map.Save.ToString() : L("保存", "Save"), 233,134,210,time >= .62);
                if (!map.Save.Valid) PointAt(263,134,.62);
                dc.PushOpacity(rise);
                Text(L("已复制", "Copied"), 377,65,muted,14,true);
                dc.Pop();
                break;
            case TourPage.Recent:
                Card(60,17,346,140);
                Text(L("最近记录", "Recent"),82,42,muted,14);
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
                Text(progress == 1 ? L("已就绪", "Ready") : L("共享引擎 + 模型", "Engine + model"),62,132,muted,14);
                Label(progress is > 0 and < 1 ? L("暂停", "Pause") : L("下载所选", "Download"),260,132,106,progress == 0);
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
                else if (time < .1) Text(L("点击听写", "Dictate"),73,47,muted);
                else Text(L("听写完成", "Transcribed"),73,47,muted);
                PointAt(372,47,.43);
                Box(72,72,322,1,line);
                dc.PushOpacity(Ease(.43,.52));
                Type(note,77,107,Phase(.45,.8));
                dc.Pop();
                break;
            case TourPage.Capture:
                Card(21,12,424,94);
                Box(43,29,162,5,line,2);
                Box(43,84,321,5,line,2);
                double select = Ease(.06,.43);
                Box(39,40,388*select,36*select,Mint,3,new Pen(Jade,1.5));
                Text(location,52,58,select > .85 ? Jade : ink,17);
                dc.DrawEllipse(Jade,null,new Point(39+388*select,40+36*select),4,4);
                if (time < .43)
                {
                    Modes(false);
                    break;
                }
                dc.PushOpacity(Ease(.43,.54));
                double right = 450;
                Tool(ref right,133,Feature.CopyFull,L("复制识别全文 X","Copy recognized text X"),english ? 177 : 137,false);
                double ocr = right-38;
                Tool(ref right,133,Feature.Scan,L("取词 O","OCR O"),84,time >= .75);
                Tool(ref right,133,Feature.PinCapture,L("贴图 P","Pin P"),80,false);
                Tool(ref right,133,Feature.CopyCapture,L("复制 C","Copy C"),86,false);
                PointAt(ocr,132,.75);
                dc.Pop();
                break;
            case TourPage.Recording:
                Card(23,12,420,151);
                double region = Ease(.27,.53);
                Box(46,28,196*region,75*region,Mint,5,new Pen(Jade,1.5));
                Text(location,58,54,region > .85 ? Jade : ink,17);
                Box(59,78,143,5,region > .85 ? Jade : line,2);
                Modes(time >= .24 || (!map.Enabled(Feature.Scan) && !map.Enabled(Feature.Scroll)));
                PointAt(388,134,.24);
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
                Text(L("模拟手动输入", "Simulate typing"),233,31,muted,15,true);
                Card(51,53,364,55);
                if (map.Simulate.Valid)
                {
                    Type(revised,76,80,Phase(.32,.87));
                    Label(map.Simulate.ToString(),233,141,210,time >= .28);
                }
                else
                {
                    Text(L("请先设置确认键", "Set a confirmation key first"),233,80,ink,16,true);
                    Label(L("快捷键", "Shortcuts"),233,141,175,time >= .28);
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
