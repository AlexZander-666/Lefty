using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal sealed class CaptureEditor : Window
{
    private enum Mode { Draw, Crop, Sample, SplitAcross, SplitDown }
    private readonly bool english;
    private readonly CaptureHistory history;
    private readonly Dictionary<Button, (Mode, MarkKind)> modes = new();
    private readonly List<Point> points = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6,4,6,6) };
    private readonly TextBox label = new() { Width = 170, MaxLength = 256, Margin = new Thickness(4,2,4,2), Visibility = Visibility.Collapsed };
    private readonly Slider size = new() { Width = 86, Minimum = 1, Maximum = 12, Value = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border swatch = new() { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(6,4,6,4) };
    private readonly Image picture = new() { Stretch = Stretch.Fill };
    private readonly Preview preview = new() { IsHitTestVisible = false };
    private readonly Grid surface = new() { Background = Brushes.White, ClipToBounds = true, Cursor = Cursors.Cross, Focusable = true };
    private readonly ScrollViewer viewport = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Button undo, redo;
    private readonly CommittedMarks overlay;
    internal BitmapSource BaseImage => history.BaseImage;
    internal Button Zoom { get; }
    private Mode mode;
    private MarkKind kind = MarkKind.Arrow;
    private Color ink = Color.FromRgb(226,54,53);
    private bool actual;
    internal BitmapSource? Output { get; private set; }
    internal bool PinOutput { get; private set; }
    internal Rect ImageBounds => surface.TransformToAncestor(this).TransformBounds(new Rect(surface.RenderSize));

    private sealed class Preview : FrameworkElement
    {
        public CaptureMark? Mark;
        protected override void OnRender(DrawingContext dc) => Mark?.Draw(dc,true);
    }

    // Keep settled marks separate from the active stroke. Only raster tools
    // and output operations need a full-resolution composite.
    private sealed class CommittedMarks(CaptureHistory history) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => history.DrawMarks(dc);
    }

    private string L(string zh, string en) => english ? en : zh;
    private Brush Tone(string key) => (Brush)Resources[key];

    internal CaptureEditor(Desk owner, BitmapSource source, Appearance style, bool board = false)
    {
        Owner = owner;
        english = style.English;
        history = new(source);
        overlay = new CommittedMarks(history) { IsHitTestVisible = false };
        Title = L("左助 · 图片标注","Lefty · Annotate");
        var work = ShapeLayout.WorkArea(owner);
        Width = Math.Min(1100,work.Width*.94);
        Height = Math.Min(790,work.Height*.92);
        MinWidth = Math.Min(460,Width);
        MinHeight = Math.Min(420,Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (board) { WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
        ShowInTaskbar = false;
        Resources[typeof(Button)] = owner.Resources[typeof(Button)];
        Resources[typeof(TextBox)] = owner.Resources[typeof(TextBox)];
        var root = new DockPanel { Margin = new Thickness(10) };
        var tools = new WrapPanel();
        var settings = new WrapPanel { Margin = new Thickness(0,3,0,7) };
        var footer = new WrapPanel { Margin = new Thickness(0,6,0,0) };
        var info = new DockPanel();
        var top = new StackPanel { Children = { tools,settings } };
        var scrollTools = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = top, MaxHeight = 222 };
        // Wrapped tools must leave room for the canvas on compact displays.
        root.SizeChanged += (_, e) => scrollTools.MaxHeight = Math.Min(222, e.NewSize.Height * .36);
        DockPanel.SetDock(scrollTools,Dock.Top);
        DockPanel.SetDock(footer,Dock.Bottom);
        DockPanel.SetDock(info,Dock.Bottom);
        surface.Children.Add(picture);
        surface.Children.Add(overlay);
        surface.Children.Add(preview);
        viewport.Content = surface;
        root.Children.Add(scrollTools);
        root.Children.Add(footer);
        root.Children.Add(info);
        root.Children.Add(viewport);
        Content = root;
        Background = Brushes.White;
        settings.Children.Add(label);
        Palette.Apply(this,style);
        Background = Tone("Paper");
        Foreground = Tone("Ink");
        viewport.Background = Tone("Stage");
        status.Foreground = Tone("Secondary");
        FontSize = 13;

        void Tool(string zh,string en,MarkKind type = MarkKind.Rectangle, Mode action = Mode.Draw)
        {
            var button = Add(tools,L(zh,en),() => Select(action,type));
            modes[button] = (action,type);
        }
        Tool("箭头","Arrow",MarkKind.Arrow);
        Tool("画笔","Pen",MarkKind.Pen);
        Tool("矩形","Box");
        Tool("椭圆","Ellipse",MarkKind.Ellipse);
        Tool("文字","Text",MarkKind.Text);
        Tool("序号","Step",MarkKind.Number);
        Tool("高亮","Highlight",MarkKind.Highlight);
        Tool("遮挡","Redact",MarkKind.Mask);
        Tool("马赛克","Mosaic",MarkKind.Mosaic);
        Tool("模糊","Blur",MarkKind.Blur);
        Tool("取色","Picker",action:Mode.Sample);
        Tool("裁切","Crop",action:Mode.Crop);
        Tool("上下分割","Split rows",action:Mode.SplitAcross);
        Tool("左右分割","Split columns",action:Mode.SplitDown);
        label.ToolTip = L("输入文字后点图放置","Type a label, then click to place");
        AutomationProperties.SetName(label,(string)label.ToolTip);
        swatch.BorderBrush = Tone("Secondary");
        settings.Children.Add(swatch);
        SetColor(ink);
        foreach (Color c in new[] { ink, Colors.Orange, Colors.Gold, Colors.SeaGreen, Colors.DodgerBlue, Colors.Black, Colors.White })
        {
            string hex = Hex(c);
            var color = Add(settings,hex,() => SetColor(c));
            color.Content = new Border { Width = 17, Height = 17, Background = new SolidColorBrush(c),
                CornerRadius = new CornerRadius(5), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(1) };
            color.Padding = new Thickness(4);
            color.ToolTip = hex;
            AutomationProperties.SetName(color,hex);
        }
        size.ToolTip = L("线宽与字号","Stroke and text size");
        AutomationProperties.SetName(size,(string)size.ToolTip);
        settings.Children.Add(size);
        undo = Add(settings,L("撤销","Undo"),() => { history.Undo(); UpdateImage(); });
        redo = Add(settings,L("重做","Redo"),() => { history.Redo(); UpdateImage(); });
        // Keep zoom reachable even when the drawing tools need to scroll.
        Zoom = Add(info,L("适应 / 原大","Fit / 1:1"),() => { actual = !actual; ResizeImage(); });
        DockPanel.SetDock(Zoom,Dock.Right);
        status.VerticalAlignment = VerticalAlignment.Center;
        info.Children.Add(status);
        Add(settings,L("向下拼接","Join below"),() => Join(true));
        Add(settings,L("向右拼接","Join right"),() => Join(false));
        Add(footer,L("应用并取词","Apply & OCR"),() => Finish(false),true);
        Add(footer,L("置顶成图","Pin result"),() => Finish(true));
        Add(footer,L("复制成图","Copy"),Copy);
        Add(footer,L("保存 PNG","Save PNG"),() => { if (CaptureFiles.Save(this,history.Render())) status.Text = L("已保存","Saved"); });
        Add(footer,L("取消","Cancel"),Close);
        surface.MouseLeftButtonDown += Down;
        surface.MouseMove += Move;
        surface.MouseLeftButtonUp += Up;
        surface.LostMouseCapture += (_,_) => ClearStroke();
        viewport.SizeChanged += (_,_) => ResizeImage();
        PreviewKeyDown += KeyPress;
        Select(Mode.Draw,board ? MarkKind.Pen : MarkKind.Arrow);
        UpdateImage();
    }

    private Button Add(Panel panel, string title, Action action, bool primary = false)
    {
        var button = new Button { Content = title, Margin = new Thickness(1), Padding = new Thickness(9,4,9,4) };
        if (primary) { button.Background = Tone("Accent"); button.Foreground = Tone("OnAccent"); }
        button.Click += (_,_) => Attempt(action);
        panel.Children.Add(button);
        return button;
    }

    private void Attempt(Action action)
    {
        try { action(); }
        catch (Exception) { status.Text = L("操作失败，请检查图片尺寸、文件或剪贴板。","Check image size, file access or clipboard and try again."); }
    }

    private void Join(bool vertical)
    {
        if (CaptureFiles.Open(this) is not { } other) return;
        history.Replace(ScrollCapture.Join(history.Render(),other,vertical));
        UpdateImage();
    }

    private void Finish(bool pin)
    {
        Output = history.Render();
        PinOutput = pin;
        Close();
    }

    private void Copy()
    {
        Clipboard.SetImage(history.Render());
        status.Text = L("已复制合成图","Copied the flattened image");
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private void SetColor(Color c)
    {
        ink = c;
        swatch.Background = new SolidColorBrush(c);
        swatch.ToolTip = Hex(c);
    }

    private void Select(Mode next, MarkKind type)
    {
        mode = next;
        kind = type;
        foreach (var (button,pair) in modes)
        {
            bool selected = pair == (mode,kind);
            button.Background = Tone(selected ? "Accent" : "Layer");
            button.Foreground = Tone(selected ? "OnAccent" : "Ink");
        }
        bool text = kind == MarkKind.Text;
        label.Visibility = text ? Visibility.Visible : Visibility.Collapsed;
        if (text) label.Focus();
        if (kind == MarkKind.Highlight) SetColor(Colors.Gold);
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        string hint = mode switch
        {
            Mode.Crop => L("拖动保留区域，可撤销。","Drag to keep an area. Undo to restore."),
            Mode.Sample => L("点击取色并显示 HEX 色值。","Click a pixel to sample its hex color."),
            Mode.SplitDown or Mode.SplitAcross => L("点击分割位置，另存两张 PNG 到 ZIP。","Click the cut position to save two PNGs in a ZIP."),
            _ when kind == MarkKind.Text => (string)label.ToolTip,
            _ when kind == MarkKind.Number => L("点击放置序号","Click to place a numbered step"),
            _ when kind is MarkKind.Mosaic or MarkKind.Blur => L("敏感信息请用实色遮挡。","For sensitive details, use Redact."),
            _ => L("拖动绘制","Drag to draw")
        };
        status.ToolTip = hint;
        status.Text = kind is MarkKind.Mosaic or MarkKind.Blur ? hint : $"{BaseImage.PixelWidth} × {BaseImage.PixelHeight}";
    }

    private void ResizeImage()
    {
        var image = BaseImage;
        viewport.HorizontalScrollBarVisibility = viewport.VerticalScrollBarVisibility =
            actual ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        double factor = actual ? 1 : Math.Min((viewport.ActualWidth-6)/image.PixelWidth,(viewport.ActualHeight-6)/image.PixelHeight);
        if (factor <= 0) return;
        surface.Width = image.PixelWidth;
        surface.Height = image.PixelHeight;
        surface.LayoutTransform = new ScaleTransform(factor,factor);
    }

    private void UpdateImage()
    {
        picture.Source = BaseImage;
        overlay.InvalidateVisual();
        undo.IsEnabled = history.CanUndo;
        redo.IsEnabled = history.CanRedo;
        ResizeImage();
        RefreshStatus();
    }

    private void KeyPress(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
            else Close();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control || label.IsKeyboardFocused || surface.IsMouseCaptured) return;
        if (e.Key == Key.Z) { history.Undo(); Attempt(UpdateImage); }
        else if (e.Key == Key.Y) { history.Redo(); Attempt(UpdateImage); }
        else if (e.Key == Key.C) Attempt(Copy);
        else if (e.Key == Key.S) Attempt(() => CaptureFiles.Save(this,history.Render()));
        else return;
        e.Handled = true;
    }

    private Point Local(MouseEventArgs e)
    {
        var p = e.GetPosition(surface);
        return new Point(Math.Clamp(p.X,0,BaseImage.PixelWidth),Math.Clamp(p.Y,0,BaseImage.PixelHeight));
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        surface.Focus();
        var p = Local(e);
        if (mode == Mode.Sample)
        {
            Attempt(() =>
            {
                var image = history.Render();
                SetColor(PictureTools.ColorAt(image,Math.Min((int)p.X,image.PixelWidth-1),Math.Min((int)p.Y,image.PixelHeight-1)));
                status.Text = Hex(ink);
            });
            return;
        }
        if (mode is Mode.SplitAcross or Mode.SplitDown) { Attempt(() => Split(p)); return; }
        if (kind == MarkKind.Text && string.IsNullOrWhiteSpace(label.Text)) { label.Focus(); return; }
        if (surface.CaptureMouse()) points.Add(p);
    }

    private void Split(Point p)
    {
        int w = BaseImage.PixelWidth, h = BaseImage.PixelHeight;
        int x = mode == Mode.SplitDown ? (int)p.X : 0, y = mode == Mode.SplitAcross ? (int)p.Y : 0;
        if (x+y < 1 || x >= w || y >= h) return;
        var image = history.Render();
        var first = new CroppedBitmap(image,new Int32Rect(0,0,x == 0 ? w : x,y == 0 ? h : y));
        var second = new CroppedBitmap(image,new Int32Rect(x,y,w-x,h-y));
        if (CaptureFiles.Save(this,first,second)) status.Text = L("已保存两张图","Saved two images");
    }

    private CaptureMark Shape(Point p, bool live = false)
    {
        if (kind == MarkKind.Pen)
        {
            if (points.Count < 8192 && p != points[^1]) points.Add(p);
            else if (points.Count >= 8192) points[^1] = p;
        }
        // The dispatcher renders the live list directly. Take one snapshot
        // on mouse-up, before releasing capture clears the list.
        IList<Point> path = kind != MarkKind.Pen ? new[] { points[0],p } : live ? points : points.ToArray();
        return new CaptureMark(kind,ink,size.Value,path,
            kind == MarkKind.Number ? history.NextNumber.ToString() : label.Text);
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (!surface.IsMouseCaptured || points.Count == 0) return;
        preview.Mark = Shape(Local(e),live:true);
        preview.InvalidateVisual();
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (!surface.IsMouseCaptured || points.Count == 0) return;
        var mark = Shape(Local(e));
        var box = new Rect(points[0],mark.Points[^1]);
        surface.ReleaseMouseCapture();
        Attempt(() =>
        {
            if (mode == Mode.Crop || kind is MarkKind.Mosaic or MarkKind.Blur)
                if (box.Width < 1 || box.Height < 1) return;
            if (mode == Mode.Crop)
            {
                history.Replace(PictureTools.Crop(history.Render(),box));
                UpdateImage();
            }
            else Commit(mark);
        });
    }

    internal void Commit(CaptureMark mark)
    {
        history.Mark(mark);
        UpdateImage();
    }

    private void ClearStroke()
    {
        points.Clear();
        preview.Mark = null;
        preview.InvalidateVisual();
    }
}
