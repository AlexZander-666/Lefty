using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Path = System.Windows.Shapes.Path;

namespace Luobi;

internal sealed partial class Snip
{
    private readonly Canvas drawing = new();
    private readonly TextBlock dimensions = new()
    {
        Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)),
        FontSize = 13, Padding = new Thickness(7, 3, 7, 3), FontWeight = FontWeights.SemiBold,
        Visibility = Visibility.Hidden, IsHitTestVisible = false
    };
    private SnipMarkup? markup;
    internal SnipMarkup? ActiveMarkup => markup;
    private Button? undo, redo;
    private Color regularInk = SnipMarkup.DefaultInk, highlightInk = SnipMarkup.HighlightInk;
    private Color ActiveInk => markup?.Tool == MarkKind.Highlight ? highlightInk : regularInk;
    private Path? inkSample;
    private double stroke = 4;

    private void SetDimensions(Rect r)
    {
        var a = PointToScreen(r.TopLeft);
        var b = PointToScreen(r.BottomRight);
        dimensions.Text = $"{a.X:0},{a.Y:0}   {b.X-a.X:0} × {b.Y-a.Y:0} px";
        if (mode == CaptureMode.Record)
            dimensions.Text += L("   Enter 录制无声 MP4   … 设置", "   Enter to record silent MP4   … Options");
        PositionDimensions(r);
    }

    private void PositionDimensions(Rect r)
    {
        dimensions.MaxWidth = Math.Max(1, ActualWidth);
        dimensions.TextWrapping = TextWrapping.Wrap;
        dimensions.Visibility = Visibility.Visible;
        dimensions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(dimensions, Math.Clamp(r.Left, 0, Math.Max(0, ActualWidth - dimensions.DesiredSize.Width)));
        double height = dimensions.DesiredSize.Height;
        Canvas.SetTop(dimensions, r.Top > height + 6 ? r.Top - height - 5 : Math.Max(0, Math.Min(r.Bottom + 5, ActualHeight - height)));
    }

    internal static Geometry MarkIcon(MarkKind tool) => tool switch
    {
        MarkKind.Rectangle => Geometry.Parse("M4 4H20V20H4Z"),
        MarkKind.Ellipse => new EllipseGeometry(new Point(12,12), 9, 7),
        MarkKind.Pen => FeatureIcons.For(Feature.Entry),
        MarkKind.Arrow => Geometry.Parse("M4 20L19 5M7 5H19V17"),
        MarkKind.Text => Geometry.Parse("M4 7V4H20V7M12 4V20M9 20H15"),
        MarkKind.Number => Geometry.Parse("M3 12A9 9 0 1 0 21 12A9 9 0 1 0 3 12M10 9L12 7.5V16.5"),
        MarkKind.Highlight => Geometry.Parse("M5 13L15 3L21 9L11 19ZM6 14L3 17L7 21L10 18M13 21H21"),
        MarkKind.Mosaic => Geometry.Parse("M3 3H21V21H3ZM4 4H9V9H4ZM15 4H20V9H15ZM9 9H15V15H9ZM4 15H9V20H4ZM15 15H20V20H15Z"),
        MarkKind.Mask => Geometry.Parse("M3 6H21V18H3ZM4 10H20M4 12H20M4 14H20"),
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };

    private Button AddIcon(object tag, Geometry geometry, string title, Action run, string key = "",
        bool active = false, string? help = null)
    {
        var path = new Path
        {
            Width = 24, Height = 24, Data = geometry, Stroke = active ? Brushes.Black : Brushes.White,
            StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, LayoutTransform = new ScaleTransform(.88, .88)
        };
        var button = new Button
        {
            Content = path, Tag = tag, Cursor = Cursors.Hand,
            Template = CaptureButtonTemplate, Margin = new Thickness(1), Padding = new Thickness(6),
            Background = active ? Brushes.White : Brushes.Transparent,
            ToolTip = key.Length == 0 ? title : $"{title}   {key}"
        };
        AutomationProperties.SetName(button, title);
        AutomationProperties.SetHelpText(button, help ?? title);
        AutomationProperties.SetAcceleratorKey(button, key);
        ToolTipService.SetInitialShowDelay(button, 160);
        button.Click += (_, _) => run();
        options.Children.Add(button);
        return button;
    }

    private void Divider() => options.Children.Add(new Border
    {
        Background = new SolidColorBrush(Color.FromArgb(70,255,255,255)), Width = 1, Height = 18,
        Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center
    });

    private void BuildIcons()
    {
        void Add(Feature f, Key key, bool active, Action run)
        {
            bool ocr = f == Feature.Scan && key == Key.O;
            var data = ocr ? Geometry.Parse("M3 8V4H7M17 4H21V8M21 16V20H17M7 20H3V16M7 17L12 6L17 17M9 13H15")
                : f == Feature.PinCapture ? FeatureIcons.For(Feature.Pin) : FeatureIcons.For(f);
            string hint = HasSelection && f is (Feature.CopyCapture or Feature.CopyFull or Feature.PinCapture)
                ? shortcuts.Hint(f) : "";
            AddIcon(f, data, ocr ? L("薅文字", "Grab Text") : Features.Name(f,english), run,
                hint.Length == 0 ? key.ToString() : $"{key} / {hint}", active,
                ocr ? L("识别文字", "Recognize text") : Features.Description(f,english));
        }
        if (!HasSelection)
        {
            foreach (var (key, next) in Modes)
            {
                var feature = Features.Capture(next);
                if (Allowed(feature)) Add(feature, key, mode == next, () => ChooseMode(next));
            }
            if (original != null && !LiveMode)
                AddIcon(Key.B, FeatureIcons.For(hideOriginal ? Feature.ShowPins : Feature.HidePins),
                    hideOriginal ? L("显示左助", "Show Lefty") : L("隐藏左助", "Hide Lefty"), ToggleOriginal, "B");
        }
        else if (LiveMode)
        {
            if (mode == CaptureMode.Record)
            {
                var start = AddIcon(Key.Enter, new EllipseGeometry(new Point(12,12), 7, 7),
                    L("直接录制无声 MP4", "Start silent MP4 recording"), () => ConfirmRecording(true), "Enter", true);
                ((Path)start.Content).Fill = Brushes.Black;
                AddIcon(Feature.Record, FeatureIcons.For(Feature.More), L("录屏设置", "Recording options"),
                    () => ConfirmRecording(false));
            }
            else AddIcon(Feature.Scroll, FeatureIcons.For(Feature.Scroll), L("开始长截图", "Start scrolling capture"),
                () => ChooseMode(CaptureMode.Scroll), "Enter", true);
        }
        else
        {
            void Mark(MarkKind kind, string zh, string en, string key = "")
            {
                var b = AddIcon(kind, MarkIcon(kind), L(zh, en), () => SelectMark(kind), key);
                if (kind == MarkKind.Mosaic) ((Path)b.Content).Fill = Brushes.White;
                if (kind == MarkKind.Text)
                {
                    string hint = L("拖边框移动 · Shift+回车换行 · 回车放置 · Esc 取消",
                        "Drag border to move · Shift+Enter for a new line · Enter to place · Esc to cancel");
                    b.ToolTip = b.ToolTip + Environment.NewLine + hint;
                    AutomationProperties.SetHelpText(b, hint);
                }
            }
            Mark(MarkKind.Rectangle,"矩形","Rectangle");
            Mark(MarkKind.Ellipse,"椭圆","Ellipse");
            Mark(MarkKind.Pen,"画笔","Pen");
            Mark(MarkKind.Arrow,"箭头","Arrow");
            Mark(MarkKind.Text,"插入文字","Insert text","T");
            Mark(MarkKind.Number,"序号","Number");
            Mark(MarkKind.Highlight,"高亮","Highlight");
            Mark(MarkKind.Mosaic,"马赛克","Mosaic","M");
            Mark(MarkKind.Mask,"实色遮挡","Redact");
            AddInkMenu();
            undo = AddIcon(Feature.Undo, FeatureIcons.For(Feature.Undo), L("撤销","Undo"), () => markup?.Undo(), "Ctrl+Z");
            redo = AddIcon(Key.Y, Geometry.Parse("M15 14L20 9L15 4M20 9H10A5 5 0 0 0 10 19H13"),
                L("重做","Redo"), () => markup?.Redo(), "Ctrl+Y");
            Divider();
            if (Allowed(Feature.Scroll)) Add(Feature.Scroll, Key.S, false, () => ChooseMode(CaptureMode.Scroll));
            if (Allowed(Feature.Record)) Add(Feature.Record, Key.R, false, () => ChooseMode(CaptureMode.Record));
        }
        void OutputIcon(Key key, Feature tool)
        {
            if (Allowed(tool)) Add(tool, key, PendingAction == tool, () => Output(tool));
        }
        if (!LiveMode)
        {
            OutputIcon(Key.O, Feature.Scan);
            OutputIcon(Key.X, Feature.CopyFull);
            OutputIcon(Key.P, Feature.PinCapture);
            if (HasSelection)
                AddIcon(Feature.SaveImage, FeatureIcons.For(Feature.SaveImage), L("保存 PNG…","Save PNG…"), () => SaveSelection(),
                    CanSaveByKey(shortcuts) ? "Ctrl+S" : "");
            Divider();
        }
        AddIcon(Key.Escape, Geometry.Parse("M5 5L19 19M19 5L5 19"), L("取消","Cancel"), Close, "Esc");
        if (!LiveMode) OutputIcon(Key.C, Feature.CopyCapture);
        if (HasSelection) UpdateTools();
    }

    private void AddInkMenu()
    {
        var menu = new ContextMenu();
        CaptureEditor.StyleMenu(menu, Appearance.Default);
        var palette = AddIcon(Key.I, Geometry.Parse("M18 11L21 14L24 11"), L("颜色和粗细","Color and size"),
            () => menu.IsOpen = true);
        var color = new EllipseGeometry(new Point(8,12),6,6);
        var path = inkSample = (Path)palette.Content;
        path.Data = new GeometryGroup { Children = { color, path.Data } };
        path.Fill = new SolidColorBrush(ActiveInk);
        palette.ContextMenu = menu;
        path.StrokeThickness = 1.5;
        menu.PlacementTarget = palette;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.Closed += (_,_) =>
        {
            if (markup?.Label.IsVisible == true) markup.Label.Focus();
        };
        for (int index = 0; index < SnipMarkup.InkPalette.Length; index++)
        {
            var value = SnipMarkup.InkPalette[index];
            var brush = new SolidColorBrush(value);
            var item = new MenuItem { Header = SnipMarkup.InkName(index, english), Icon = new System.Windows.Shapes.Ellipse
                { Width = 13, Height = 13, Fill = brush, Stroke = Brushes.Gray } };
            item.Click += (_,_) =>
            {
                if (markup?.Tool == MarkKind.Highlight) highlightInk = value;
                else regularInk = value;
                path.Fill = brush;
                if (markup != null) markup.Ink = value;
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        foreach (int width in new[] { 2, 4, 8, 12 })
        {
            var item = new MenuItem { Header = $"{width} px", Icon = new Border
                { Width = 14, Height = width, Background = Brushes.Gray, CornerRadius = new CornerRadius(2) } };
            item.Click += (_,_) => { stroke = width; if (markup != null) markup.Stroke = width; };
            menu.Items.Add(item);
        }
    }

    private void ClearMarkup()
    {
        drawing.Children.Clear();
        markup = null;
        if (HasSelection) UpdateTools();
    }

    private void UpdateTools()
    {
        foreach (var item in options.Children)
        {
            if (item is not Button b) continue;
            if (b.Tag is MarkKind kind)
            {
                bool selected = markup?.Tool == kind;
                b.Background = selected ? Brushes.White : Brushes.Transparent;
                var path = (Path)b.Content;
                path.Stroke = selected ? Brushes.Black : Brushes.White;
                if (kind == MarkKind.Mosaic) path.Fill = path.Stroke;
            }
            if (b.Tag is Feature.Scroll or Feature.Record)
                b.IsEnabled = markup?.HasEdits != true;
        }
        if (undo != null) undo.IsEnabled = markup?.CanUndo == true;
        if (redo != null) redo.IsEnabled = markup?.CanRedo == true;
    }

    private void SelectMark(MarkKind tool)
    {
        if (LiveMode || desktop == null || result is not { } area) return;
        try
        {
            if (markup == null)
            {
                var r = Local(area);
                markup = new SnipMarkup(desktop.Crop(area), english, UpdateTools)
                {
                    Width = r.Width, Height = r.Height, Ink = regularInk, Stroke = stroke
                };
                Canvas.SetLeft(markup, r.Left);
                Canvas.SetTop(markup, r.Top);
                drawing.Children.Add(markup);
            }
            markup.Select(markup.Tool == tool ? null : tool);
            // Select commits any unfinished text with its original ink first.
            markup.Ink = ActiveInk;
            if (inkSample != null) inkSample.Fill = new SolidColorBrush(ActiveInk);
        }
        catch (Exception) { dimensions.Text = L("无法标注，请缩小选区。", "Select a smaller area to annotate."); }
    }

    internal void SaveSelection(Func<BitmapSource, bool>? save = null)
    {
        if (LiveMode || desktop == null || result is not { } area) return;
        try
        {
            var picture = markup?.Render() ?? desktop.Crop(area);
            if (save?.Invoke(picture) ?? CaptureFiles.Save(this, picture)) Close();
        }
        catch (Exception) { dimensions.Text = L("未保存，请检查路径或图片尺寸。","Could not save. Check path or image size."); }
    }
}
