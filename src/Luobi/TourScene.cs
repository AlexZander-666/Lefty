using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Luobi;

// Inert example. No access to live fields, the microphone, OCR or the clipboard.
internal sealed class TourScene : FrameworkElement
{
    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(TourScene),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly Geometry Pointer = Geometry.Parse("M0,0 L2,21 L7,16 L12,25 L16,23 L11,14 L19,13 Z");
    private static readonly Geometry MicStand = Geometry.Parse(
        "M365,45 C365,56 379,56 379,45 M372,53 V57 M368,57 H376");
    private static readonly Geometry Bubble = Geometry.Parse(
        "M116,26 H350 Q374,26 374,50 V84 Q374,108 350,108 H172 L145,125 L149,108 H116 Q92,108 92,84 V50 Q92,26 116,26 Z");
    private static readonly Brush Jade = new SolidColorBrush(Color.FromRgb(26, 115, 101));
    private static readonly Brush Mint = new SolidColorBrush(Color.FromRgb(207, 242, 227));
    private static readonly Brush Plum = new SolidColorBrush(Color.FromRgb(114, 86, 156));
    private static readonly Brush Rust = new SolidColorBrush(Color.FromRgb(174, 82, 47));
    private int step;
    private bool english;
    private KeyMap map = KeyMap.Default;

    public TourScene() { }
    internal double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set { Stop(); SetValue(ProgressProperty, value); }
    }

    internal void ShowStep(int index, bool inEnglish, KeyMap keys, bool motion)
    {
        step = index;
        english = inEnglish;
        map = keys;
        Progress = 1;
        InvalidateVisual();
        if (motion) Play();
    }

    internal void Stop() => BeginAnimation(ProgressProperty, null);
    internal void Play()
    {
        SetValue(ProgressProperty, 1d);
        var run = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(3.6)) { FillBehavior = FillBehavior.Stop };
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
        void PointAt(double x, double y, double click)
        {
            double travel = Ease(click-.32,click);
            double ripple = Phase(click,click+.22);
            dc.PushTransform(new TranslateTransform(x + 45*(1-travel), y + 24*(1-travel)));
            dc.PushOpacity(travel * (1 - Ease(click+.17,click+.32)));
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
        switch (step)
        {
            case 0:
                double rise = Ease(.65,.82);
                Card(49,43-rise*8,368,60);
                Type(note, 75,73-rise*8, Phase(.06,.55));
                Label(map.Save.ToString(), 233,134,168,time >= .62);
                dc.PushOpacity(rise);
                Text(L("已暂存", "Saved"), 387,65,muted,14,true);
                dc.Pop();
                break;
            case 1:
                Card(60,17,346,140);
                Text(L("最近记录", "Recent"),82,42,muted,14);
                Box(71,59 + 40*Ease(.12,.38),324,39,Mint);
                Text(location,86,78,time < .27 ? Jade : ink);
                Text(note,86,119,time >= .27 ? Jade : ink);
                Label(time < .64 ? "Enter" : L("已复制", "Copied"),347,119,78,time >= .64);
                PointAt(244,122,.64);
                break;
            case 2:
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
                else Text(time < .83 ? note : revised,73,47,ink,18);
                PointAt(372,47,.43);
                Box(72,72,322,1,line);
                dc.PushOpacity(Ease(.43,.52));
                Text(L("三点", "3"),113,95,muted,15,true);
                Text("→",188,95,muted,17,true);
                Type(L("四点", "4"),227,95,Phase(.5,.65));
                dc.Pop();
                dc.PushOpacity(Ease(.63,.72));
                Box(70,115,326,34,Mint);
                Text(revised,84,132,Jade);
                PointAt(268,132,.83);
                dc.Pop();
                break;
            case 3:
                Card(56,14,354,83);
                Box(82,29,198,5,line);
                Box(82,79,263,5,line);
                double select = Ease(.07,.41);
                Box(77,40,163*select,33*select,Mint,3,new Pen(Jade,1.5));
                Text(location,85,56,select > .85 ? Jade : ink,17);
                dc.DrawEllipse(Jade,null,new Point(77+163*select,40+33*select),4,4);
                dc.PushOpacity(Ease(.43,.57));
                Label(location,233,134,200,time >= .73);
                PointAt(283,138,.73);
                dc.Pop();
                break;
            case 4:
                Card(43,19,380,62);
                Text(L("落点", "Target"),61,50,muted,14);
                Text(L("记事本 · 正文", "Notepad · Text"),125,50,ink);
                Label(L("写入", "Insert"),361,50,84,time >= .48);
                Card(64,102,338,54);
                if (time < .48) Text(L("等待写入", "Ready to insert"),85,129,muted);
                else Type(revised,85,129,1);
                PointAt(377,54,.48);
                break;
            case 5:
                Text(L("模拟键盘输入", "Simulate typing"),233,31,muted,15,true);
                Card(51,53,364,55);
                Type(revised,76,80,Phase(.32,.87));
                Label(map.Simulate.ToString(),233,141,175,time >= .28);
                break;
            case 6:
                dc.DrawGeometry(paper,new Pen(time < .55 ? line : Jade,2),Bubble);
                Text(revised,233,67,ink,17,true);
                Brush[] swatches = { ink, Jade, Plum, Rust };
                for (int i = 0; i < swatches.Length; i++)
                {
                    var center = new Point(176+38*i,145);
                    if (i == (time < .55 ? 0 : 1))
                        dc.DrawEllipse(null,new Pen(swatches[i],1.5),center,14,14);
                    dc.DrawEllipse(swatches[i],null,center,10,10);
                }
                PointAt(216,145,.55);
                break;
        }
        dc.Pop();
        dc.Pop();
    }
}
