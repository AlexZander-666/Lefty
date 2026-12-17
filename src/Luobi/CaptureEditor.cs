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
    private readonly bool longShot;
    private readonly bool canCopy;
    private double? manualZoom;
    private double overviewCenter;
    private readonly Func<BitmapSource, bool>? pinImage;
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
    internal Button? CopyButton { get; }
    internal Button? PinButton { get; }
    internal Button? RecognizeButton { get; }
    internal Button SaveButton { get; }
    internal SnipMarkup? Inline { get; }
    private Mode mode;
    private MarkKind kind = MarkKind.Arrow;
    private Color ink = SnipMarkup.DefaultInk, regularInk = SnipMarkup.DefaultInk, highlightInk = SnipMarkup.HighlightInk;
    private bool actual;
    internal BitmapSource? Output { get; private set; }
    internal bool PinOutput { get; private set; }
    internal Rect ImageBounds => surface.TransformToAncestor(this).TransformBounds(new Rect(surface.RenderSize));

    private sealed class Preview : FrameworkElement
    {
        public CaptureMark? Mark;
        protected override void OnRender(DrawingContext dc) => Mark?.Draw(dc,true,RenderSize);
    }

    // Keep settled marks separate from the active stroke. Only raster tools
    // and output operations need a full-resolution composite.
    private sealed class CommittedMarks(CaptureHistory history) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => history.DrawMarks(dc);
    }

    private string L(string zh, string en) => english ? en : zh;
    private Brush Tone(string key) => (Brush)Resources[key];

    private static readonly ResourceDictionary Templates = new()
    {
        Source = new Uri("/Lefty;component/CaptureControls.xaml", UriKind.Relative)
    };

    // Keep the native title bar, drag region, system menu and resize buttons.
    // The light backing keeps the same vector readable on dark and light chrome.
    internal static void SetSymbolTitle(Window window, Feature feature, string label)
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRoundedRectangle(Brushes.White, null, new Rect(0,0,24,24), 4, 4);
            var line = new Pen(Brushes.Black, 2)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            context.DrawGeometry(null, line, FeatureIcons.For(feature));
        }
        drawing.Freeze();
        window.Icon = new DrawingImage(drawing);
        window.Title = "";
        AutomationProperties.SetName(window, label);
    }

    internal static void StyleMenu(ContextMenu menu, Appearance style)
    {
        // A ContextMenu lives in a separate popup and cannot rely on the owner's resources.
        Brush Tone(Brush dark, Brush light, Color ivory) =>
            style.Dark ? dark : style.Ivory ? new SolidColorBrush(ivory) : light;
        menu.Resources["Paper"] = Tone(Brushes.Black, Brushes.White, Palette.IvoryPaper);
        menu.Resources["Ink"] = Tone(Brushes.White, Brushes.Black, Palette.IvoryInk);
        menu.Resources["Secondary"] = Tone(Brushes.Silver, Brushes.DimGray, Palette.IvorySecondary);
        menu.Resources["Edge"] = Tone(Brushes.DimGray, Brushes.Silver, Palette.IvoryEdge);
        menu.Resources["Hover"] = Tone(Brushes.DimGray, Brushes.Gainsboro, Palette.IvoryLayer);
        menu.Resources[typeof(MenuItem)] = Templates["CaptureAction"];
        menu.Style = (Style)Templates["CaptureMenu"];
    }

    internal CaptureEditor(Desk owner, BitmapSource source, Appearance style, bool board = false,
        System.Drawing.Rectangle? scrollArea = null, Func<BitmapSource, bool>? pinImage = null)
    {
        longShot = scrollArea.HasValue;
        this.pinImage = pinImage;
        canCopy = !longShot || owner.Shortcuts.Enabled(Feature.CopyCapture);
        if (!longShot) Owner = owner;
        english = style.English;
        history = new(source);
        overlay = new CommittedMarks(history) { IsHitTestVisible = false };
        Title = L("左助 · 图片标注","Lefty · Annotate");
        if (!longShot && !board) SetSymbolTitle(this, Feature.Markup, Title);
        var work = ShapeLayout.WorkArea(owner);
        Width = Math.Min(1100,work.Width*.94);
        Height = Math.Min(790,work.Height*.92);
        MinWidth = Math.Min(460,Width);
        MinHeight = Math.Min(420,Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (scrollArea is { } region)
        {
            // A global capture can start before the desk has ever had an HWND.
            // Put the canvas on the source monitor without activating the desk.
            Title = L("长截图标注", "Annotate scrolling capture");
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            SourceInitialized += (_, _) =>
            {
                var area = System.Windows.Forms.Screen.FromRectangle(region).WorkingArea;
                Native.SetWindowPos(this.Handle(), -1, area.X, area.Y, area.Width, area.Height, 0x10);
            };
            Loaded += (_, _) => surface.Focus();
            viewport.PreviewMouseWheel += ZoomWheel;
        }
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
        if (longShot)
        {
            tools.HorizontalAlignment = settings.HorizontalAlignment = footer.HorizontalAlignment = HorizontalAlignment.Center;
            surface.HorizontalAlignment = HorizontalAlignment.Center;
            surface.VerticalAlignment = VerticalAlignment.Top;
            viewport.HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        var scrollTools = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = top, MaxHeight = 222 };
        // Wrapped tools must leave room for the canvas on compact displays.
        root.SizeChanged += (_, e) => scrollTools.MaxHeight = Math.Min(222, e.NewSize.Height * .36);
        DockPanel.SetDock(scrollTools,Dock.Top);
        DockPanel.SetDock(footer,Dock.Bottom);
        DockPanel.SetDock(info,Dock.Bottom);
        if (longShot)
        {
            // Share the selector's image-space drawing and IME handling. Never
            // use a scaled viewport snapshot as the source for the next edit.
            Inline = new SnipMarkup(history, english, RefreshCommands) { Ink = ink, Stroke = size.Value };
            size.ValueChanged += (_, _) => Inline.Stroke = size.Value;
            size.PreviewMouseLeftButtonUp += (_, _) =>
            {
                if (Inline.Label.IsVisible) Inline.Label.Focus();
            };
            surface.Children.Add(Inline);
        }
        else
        {
            surface.Children.Add(picture);
            surface.Children.Add(overlay);
        }
        surface.Children.Add(preview);
        viewport.Content = surface;
        root.Children.Add(scrollTools);
        root.Children.Add(footer);
        root.Children.Add(info);
        root.Children.Add(viewport);
        Content = root;
        Background = Brushes.White;
        if (!longShot) settings.Children.Add(label);
        Palette.Apply(this,style);
        Background = Tone("Paper");
        Foreground = Tone("Ink");
        viewport.Background = Tone("Stage");
        status.Foreground = Tone("Secondary");
        FontSize = 13;

        void Tool(string zh,string en,MarkKind type = MarkKind.Rectangle, Mode action = Mode.Draw)
        {
            var geometry = action switch
            {
                Mode.Sample => Geometry.Parse("M4 17L14 7L17 10L7 20H4Z M11 5L19 13 M15 8L19 4Q22 2 22 6L18 10"),
                Mode.Crop => Geometry.Parse("M6 2V18H22 M2 6H18V22"),
                Mode.SplitAcross => Geometry.Parse("M3 9V4H21V9 M3 15V20H21V15 M2 12H6 M10 12H14 M18 12H22"),
                Mode.SplitDown => Geometry.Parse("M9 3H4V21H9 M15 3H20V21H15 M12 2V6 M12 10V14 M12 18V22"),
                _ when type == MarkKind.Blur => Geometry.Parse("M12 2Q5 10 5 14A7 7 0 0 0 19 14Q19 10 12 2Z M9 14Q9 17 12 17"),
                _ => Snip.MarkIcon(type)
            };
            var button = Add(tools,L(zh,en),() => Select(action,type),geometry);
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
        for (int index = 0; index < SnipMarkup.InkPalette.Length; ++index)
        {
            Color c = SnipMarkup.InkPalette[index];
            var name = SnipMarkup.InkName(index, english) + "  " + Hex(c);
            var color = new Button { Margin = new Thickness(1), Padding = new Thickness(4), ToolTip = name,
                Content = new Border { Width = 17, Height = 17, Background = new SolidColorBrush(c),
                    CornerRadius = new CornerRadius(5), BorderBrush = Tone("Secondary"), BorderThickness = new Thickness(1) } };
            AutomationProperties.SetName(color,name);
            color.Click += (_, _) => SetColor(c);
            settings.Children.Add(color);
        }
        size.Style = (Style)Templates["InkSize"];
        size.ToolTip = L("线宽与字号","Stroke and text size");
        AutomationProperties.SetName(size,(string)size.ToolTip);
        settings.Children.Add(size);
        undo = Add(settings,L("撤销","Undo"),Undo,FeatureIcons.For(Feature.Undo));
        redo = Add(settings,L("重做","Redo"),Redo,Geometry.Parse("M15 14L20 9L15 4 M20 9H9A5.5 5.5 0 0 0 9 20H13"));
        // Keep zoom reachable even when the drawing tools need to scroll.
        Zoom = Add(info,L("适应 / 原大","Fit / 1:1"),ToggleZoom,FeatureIcons.For(Feature.Search));
        DockPanel.SetDock(Zoom,Dock.Right);
        status.VerticalAlignment = VerticalAlignment.Center;
        info.Children.Add(status);
        Add(settings,L("向下拼接","Join below"),() => Join(true),Geometry.Parse("M4 3H20V10H4Z M12 13V21 M8 17L12 21L16 17"));
        Add(settings,L("向右拼接","Join right"),() => Join(false),Geometry.Parse("M3 4H10V20H3Z M13 12H21 M17 8L21 12L17 16"));
        if (!longShot || owner.Shortcuts.Enabled(Feature.Scan) || owner.Shortcuts.Enabled(Feature.CopyFull))
            RecognizeButton = Add(footer,longShot ? L("取词到工作台","OCR in workspace") : L("应用并取词","Apply & OCR"),
                () => Finish(false),FeatureIcons.For(Feature.Ocr),!longShot);
        if (!longShot || owner.Shortcuts.Enabled(Feature.PinCapture))
            PinButton = Add(footer,L("置顶成图","Pin result"),() => Finish(true),FeatureIcons.For(Feature.Pin));
        if (canCopy) CopyButton = Add(footer,L("复制成图","Copy"),CopyToClipboard,FeatureIcons.For(Feature.Copy),longShot);
        SaveButton = Add(footer,L("保存 PNG","Save PNG"),Save,FeatureIcons.For(Feature.SaveImage),longShot && !canCopy);
        Add(footer,longShot ? L("关闭","Close") : L("取消","Cancel"),Close,Geometry.Parse("M5 5L19 19 M5 19L19 5"));
        surface.MouseLeftButtonDown += Down;
        surface.MouseMove += Move;
        surface.MouseLeftButtonUp += Up;
        surface.LostMouseCapture += (_,_) => ClearStroke();
        viewport.SizeChanged += (_,_) => ResizeImage();
        PreviewKeyDown += KeyPress;
        Select(Mode.Draw,board ? MarkKind.Pen : MarkKind.Arrow);
        UpdateImage();
    }

    private Button Add(Panel panel, string title, Action action, Geometry geometry, bool primary = false)
    {
        var icon = new System.Windows.Shapes.Path { Data = geometry, Width = 24, Height = 24,
            LayoutTransform = new ScaleTransform(.84,.84), StrokeThickness = 1.9, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var button = new Button { Content = icon, ToolTip = title, Margin = new Thickness(1), Padding = new Thickness(7,5,7,5) };
        icon.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
            new System.Windows.Data.Binding("Foreground") { Source = button });
        AutomationProperties.SetName(button,title);
        ToolTipService.SetShowOnDisabled(button,true);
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
        history.Replace(ScrollCapture.Join(RenderImage(),other,vertical));
        UpdateImage();
    }

    private BitmapSource RenderImage() => Inline?.Render() ?? history.Render();

    private void Finish(bool pin)
    {
        if (pin && pinImage != null)
        {
            if (!pinImage(RenderImage()))
            {
                status.Text = L("请先关闭一张贴图，再试一次。","Close one pin, then try again.");
                return;
            }
            Close();
            return;
        }
        Output = RenderImage();
        PinOutput = pin;
        Close();
    }

    internal void Copy(Action<BitmapSource> write)
    {
        if (!canCopy) return;
        write(RenderImage());
        status.Text = L("已复制合成图","Copied the flattened image");
    }

    private async void CopyToClipboard()
    {
        if (CopyButton?.IsEnabled != true) return;
        CopyButton.IsEnabled = false;
        try
        {
            var snapshot = RenderImage();
            status.Text = L("正在复制…","Copying…");
            status.Text = await CaptureFiles.CopyImageAsync(snapshot)
                ? L("已复制合成图","Copied the flattened image")
                : L("剪贴板已更新，本次未覆盖。","Clipboard changed. Image not copied.");
        }
        catch (Exception) { status.Text = L("复制失败，请重试。","Could not copy. Try again."); }
        finally { CopyButton.IsEnabled = true; }
    }

    private void Save()
    {
        if (CaptureFiles.Save(this,RenderImage())) status.Text = L("已保存","Saved");
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private void SetColor(Color c)
    {
        ink = c;
        if (kind == MarkKind.Highlight) highlightInk = c;
        else regularInk = c;
        if (Inline != null)
        {
            Inline.Ink = ink;
            if (Inline.Label.IsVisible) Inline.Label.Focus();
        }
        swatch.Background = new SolidColorBrush(ink);
        swatch.ToolTip = Hex(ink);
    }

    private void Select(Mode next, MarkKind type)
    {
        mode = next;
        kind = type;
        Inline?.Select(mode == Mode.Draw ? type : null);
        foreach (var (button,pair) in modes)
        {
            bool selected = pair == (mode,kind);
            button.Background = Tone(selected ? "Accent" : "Layer");
            button.Foreground = Tone(selected ? "OnAccent" : "Ink");
        }
        bool text = !longShot && kind == MarkKind.Text;
        label.Visibility = text ? Visibility.Visible : Visibility.Collapsed;
        if (text) label.Focus();
        SetColor(kind == MarkKind.Highlight ? highlightInk : regularInk);
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        string hint = mode switch
        {
            Mode.Crop => L("拖动保留区域，可撤销。","Drag to keep an area. Undo to restore."),
            Mode.Sample => L("点击取色并显示 HEX 色值。","Click a pixel to sample its hex color."),
            Mode.SplitDown or Mode.SplitAcross => L("点击分割位置，另存两张 PNG 到 ZIP。","Click the cut position to save two PNGs in a ZIP."),
            _ when kind == MarkKind.Text => longShot ? L("拖边框移动 · Shift+回车换行 · 回车放置","Drag border to move · Shift+Enter for a new line · Enter to place") : (string)label.ToolTip,
            _ when kind == MarkKind.Number => L("点击放置序号","Click to place a numbered step"),
            _ when kind is MarkKind.Mosaic or MarkKind.Blur => L("敏感信息请用实色遮挡。","For sensitive details, use Redact."),
            _ => L("拖动绘制","Drag to draw")
        };
        status.ToolTip = hint;
        status.Text = kind is MarkKind.Mosaic or MarkKind.Blur || (longShot && kind == MarkKind.Text)
            ? hint : $"{BaseImage.PixelWidth} × {BaseImage.PixelHeight}";
    }

    private void ToggleZoom()
    {
        if (longShot && (!actual || manualZoom.HasValue))
            overviewCenter = (viewport.VerticalOffset + viewport.ViewportHeight / 2) / Math.Max(1, viewport.ExtentHeight);
        actual = !actual && !manualZoom.HasValue;
        manualZoom = null;
        ResizeImage();
        if (longShot && !actual)
        {
            viewport.UpdateLayout();
            viewport.ScrollToVerticalOffset(overviewCenter * viewport.ExtentHeight - viewport.ViewportHeight / 2);
        }
    }

    private void ZoomWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || surface.IsMouseCaptured) return;
        e.Handled = true;
        actual = false;
        var cursor = e.GetPosition(viewport);
        var pixel = e.GetPosition(surface);
        double scale = surface.LayoutTransform.Value.M11;
        manualZoom = Math.Clamp(scale * Math.Pow(1.2, e.Delta / 120d), .05, 4);
        ResizeImage();
        viewport.UpdateLayout();
        var delta = surface.TranslatePoint(pixel,viewport) - cursor;
        viewport.ScrollToHorizontalOffset(viewport.HorizontalOffset + delta.X);
        viewport.ScrollToVerticalOffset(viewport.VerticalOffset + delta.Y);
    }

    private void ResizeImage()
    {
        var image = BaseImage;
        bool scroll = longShot ? !actual || manualZoom.HasValue : actual;
        viewport.HorizontalScrollBarVisibility = manualZoom.HasValue || (!longShot && actual)
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        viewport.VerticalScrollBarVisibility = scroll ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        double fit = Math.Min((viewport.ActualWidth-6)/image.PixelWidth,(viewport.ActualHeight-6)/image.PixelHeight);
        double factor = longShot
            ? manualZoom ?? (actual ? fit : Math.Min(1,(viewport.ActualWidth-SystemParameters.VerticalScrollBarWidth-6)/image.PixelWidth))
            : actual ? 1 : fit;
        if (factor <= 0) return;
        string zoomLabel = longShot
            ? actual || manualZoom.HasValue ? L("适应宽度","Fit width") : L("查看全图","Fit image")
            : actual ? L("查看全图","Fit image") : L("原始大小","Actual size");
        if (AutomationProperties.GetName(Zoom) != zoomLabel)
        {
            AutomationProperties.SetName(Zoom,zoomLabel);
            Zoom.ToolTip = !longShot ? zoomLabel : zoomLabel + "\n" +
                L("滚轮浏览 · Ctrl + 滚轮缩放 · 空格切换视图","Wheel to scroll · Ctrl + wheel to zoom · Space to switch views");
            ((System.Windows.Shapes.Path)Zoom.Content).Data = Geometry.Parse(longShot && (actual || manualZoom.HasValue)
                ? "M2 4V20 M22 4V20 M5 12H19 M9 8L5 12L9 16 M15 8L19 12L15 16"
                : !longShot && !actual ? "M21 21L16 16 M3 11A8 8 0 1 0 19 11A8 8 0 1 0 3 11 M7 11H15 M11 7V15"
                : "M3 9V3H9 M15 3H21V9 M21 15V21H15 M9 21H3V15 M7 8H17V16H7Z");
        }
        surface.Width = image.PixelWidth;
        surface.Height = image.PixelHeight;
        surface.LayoutTransform = new ScaleTransform(factor,factor);
    }

    private void Undo()
    {
        if (Inline != null) Inline.Undo(); else history.Undo();
        UpdateImage();
    }

    private void Redo()
    {
        if (Inline != null) Inline.Redo(); else history.Redo();
        UpdateImage();
    }

    private void RefreshCommands()
    {
        undo.IsEnabled = Inline?.CanUndo ?? history.CanUndo;
        redo.IsEnabled = Inline?.CanRedo ?? history.CanRedo;
    }

    private void UpdateImage()
    {
        if (Inline != null) Inline.RefreshImage();
        else
        {
            picture.Source = BaseImage;
            overlay.InvalidateVisual();
        }
        RefreshCommands();
        ResizeImage();
        RefreshStatus();
    }

    private void KeyPress(object sender, KeyEventArgs e)
    {
        if (Inline?.HandleKey(e.Key, Keyboard.Modifiers) == true) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (label.IsKeyboardFocused) { surface.Focus(); return; }
            if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
            else Close();
            return;
        }
        if (label.IsKeyboardFocused || surface.IsMouseCaptured) return;
        if (longShot && Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.T or Key.M)
        {
            Select(Mode.Draw, e.Key == Key.T ? MarkKind.Text : MarkKind.Mosaic);
            e.Handled = true;
            return;
        }
        if (longShot && Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Space && surface.IsKeyboardFocusWithin)
        {
            ToggleZoom();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.Z) Attempt(Undo);
        else if (e.Key == Key.Y) Attempt(Redo);
        else if (e.Key == Key.C && canCopy) CopyToClipboard();
        else if (e.Key == Key.S) Attempt(Save);
        else return;
        e.Handled = true;
    }

    private Point Local(MouseEventArgs e)
    {
        var p = e.GetPosition(surface);
        return new Point(Math.Clamp(p.X,0,BaseImage.PixelWidth),Math.Clamp(p.Y,0,BaseImage.PixelHeight));
    }

    internal Color SampleAt(Point point)
    {
        var image = history.Render();
        var sample = PictureTools.ColorAt(image, Math.Clamp((int)point.X,0,image.PixelWidth-1),
            Math.Clamp((int)point.Y,0,image.PixelHeight-1));
        SetColor(sample);
        status.Text = Hex(ink);
        return ink;
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        surface.Focus();
        var p = Local(e);
        if (mode == Mode.Sample)
        {
            Attempt(() => SampleAt(p));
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
            if (mode == Mode.Crop)
            {
                if (box.Width < 1 || box.Height < 1) return;
                history.Replace(PictureTools.Crop(history.Render(),box));
                UpdateImage();
            }
            else Commit(mark);
        });
    }

    internal void Commit(CaptureMark mark)
    {
        if (history.Mark(mark)) UpdateImage();
    }

    private void ClearStroke()
    {
        points.Clear();
        preview.Mark = null;
        preview.InvalidateVisual();
    }
}
