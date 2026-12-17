using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

// One canvas unit is one pixel in the frozen crop. The Viewbox handles both
// display scaling and the inverse transform for pointer positions and the IME.
internal sealed class SnipMarkup : Grid
{
    internal static readonly Color DefaultInk = Color.FromRgb(238,66,64);
    internal static readonly Color HighlightInk = Colors.Gold;
    internal static readonly Color[] InkPalette =
        [DefaultInk, Colors.DarkOrange, HighlightInk, Colors.SpringGreen, Colors.SeaGreen,
         Colors.DeepSkyBlue, Colors.DodgerBlue, Colors.MediumPurple, Colors.HotPink,
         Colors.Black, Colors.DimGray, Colors.Gray, Colors.DarkGray, Colors.Silver, Colors.Gainsboro, Colors.White];
    internal static string InkName(int index, bool english) => index switch
    {
        0 => english ? "Red" : "红色",
        1 => english ? "Orange" : "橙色",
        2 => english ? "Yellow" : "黄色",
        3 => english ? "Green" : "绿色",
        4 => english ? "Sea green" : "海绿",
        5 => english ? "Sky blue" : "天蓝",
        6 => english ? "Blue" : "蓝色",
        7 => english ? "Purple" : "紫色",
        8 => english ? "Pink" : "粉色",
        9 => english ? "Black" : "黑色",
        10 => english ? "Dim gray" : "深灰",
        11 => english ? "Gray" : "灰色",
        12 => english ? "Light gray" : "浅灰",
        13 => english ? "Silver" : "银灰",
        14 => english ? "Smoke" : "雾白",
        15 => english ? "White" : "白色",
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    private sealed class Layer(Action<DrawingContext> draw) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => draw(dc);
    }

    private readonly CaptureHistory history;
    private readonly Action changed;
    private readonly Layer settled, live;
    private readonly Canvas surface = new() { Background = Brushes.Transparent, Focusable = true };
    private readonly List<Point> points = new();
    private CaptureMark? preview;
    private int edits;
    private Point anchor;
    private Vector dragOffset;
    private double wrapWidth;
    private bool composing, typed, styleChanged;
    private Color ink = DefaultInk;
    private double stroke = 4;

    internal MarkKind? Tool { get; private set; }
    internal bool CanUndo => history.CanUndo || typed;
    internal bool CanRedo => history.CanRedo && !typed;
    // The bounded history can evict the original state before the last undo.
    internal bool HasEdits => edits != 0 || typed;
    internal Color Ink { get => ink; set { ink = value; styleChanged = true; StyleLabel(); } }
    internal double Stroke { get => stroke; set { stroke = value; styleChanged = true; StyleLabel(); } }
    private readonly Border outline = new()
    {
        Visibility = Visibility.Collapsed, Cursor = Cursors.SizeAll,
        BorderThickness = new Thickness(1.3), CornerRadius = new CornerRadius(5),
        BorderBrush = Brushes.White,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 4, Opacity = .65 }
    };
    private readonly Border grip = new()
    {
        Visibility = Visibility.Collapsed, Cursor = Cursors.SizeAll,
        Background = Brushes.Black, BorderBrush = Brushes.White, BorderThickness = new Thickness(1), Height = 10,
        CornerRadius = new CornerRadius(5),
        Child = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M1 1h.1 M5 1h.1 M9 1h.1 M13 1h.1 M1 5h.1 M5 5h.1 M9 5h.1 M13 5h.1"),
            Width = 14, Height = 6, StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, Stroke = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }
    };
    private readonly TextBlock prompt = new()
    {
        Visibility = Visibility.Collapsed, IsHitTestVisible = false, FontSize = 14,
        TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI")
    };
    internal TextBox Label { get; } = new()
    {
        Style = null, Visibility = Visibility.Collapsed, MaxLength = 256, Padding = new Thickness(0),
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true,
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"), Cursor = Cursors.IBeam,
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null,
        SelectionBrush = Brushes.Black, SelectionTextBrush = Brushes.White, SelectionOpacity = 1,
        Template = new ControlTemplate(typeof(TextBox))
        {
            VisualTree = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost")
        }
    };

    internal SnipMarkup(BitmapSource source, bool english, Action changed)
        : this(new CaptureHistory(source),english,changed) { }

    internal SnipMarkup(CaptureHistory shared, bool english, Action changed)
    {
        this.changed = changed;
        history = shared;
        IsHitTestVisible = false;
        ClipToBounds = true;
        settled = new Layer(dc =>
        {
            dc.DrawImage(history.BaseImage,new Rect(0,0,surface.Width,surface.Height));
            history.DrawMarks(dc);
        });
        live = new Layer(dc => preview?.Draw(dc,true,new Size(surface.Width,surface.Height)));
        foreach (var layer in new[] { settled,live })
        {
            layer.IsHitTestVisible = false;
            surface.Children.Add(layer);
        }
        RefreshImage();
        surface.Children.Add(outline);
        surface.Children.Add(Label);
        surface.Children.Add(prompt);
        surface.Children.Add(grip);
        prompt.Text = english ? "Type here" : "输入文字";
        foreach (var handle in new[] { outline,grip })
        {
            handle.ToolTip = english ? "Drag to move" : "拖动调整位置";
            handle.MouseLeftButtonDown += (_,e) =>
            {
                e.Handled = true;
                dragOffset = e.GetPosition(surface) - new Point(Canvas.GetLeft(Label)+2,Canvas.GetTop(Label));
                handle.CaptureMouse();
            };
            handle.MouseMove += (_,e) =>
            {
                if (handle.IsMouseCaptured) MoveLabel(e.GetPosition(surface) - dragOffset);
            };
            handle.MouseLeftButtonUp += (_,e) =>
            {
                if (!handle.IsMouseCaptured) return;
                e.Handled = true;
                handle.ReleaseMouseCapture();
                Label.Focus();
            };
        }
        Children.Add(new Viewbox { Stretch = Stretch.Fill, Child = surface });

        // Snip disables the IME for its single-key commands. Only the label
        // opts back in, and candidate selection must not commit a mark.
        InputMethod.SetIsInputMethodEnabled(Label,true);
        AutomationProperties.SetName(Label,english ? "Text annotation" : "文字标注");
        AutomationProperties.SetHelpText(Label,english ?
            "Enter to place, Shift+Enter for a new line, Esc to discard. Drag the border to move." :
            "回车放置，Shift+回车换行，Esc 取消。拖动边框调整位置。");
        TextCompositionManager.AddPreviewTextInputStartHandler(Label,(_,_) => composing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(Label,(_,e) =>
            composing = e.TextComposition.CompositionText.Length != 0);
        TextCompositionManager.AddPreviewTextInputHandler(Label,(_,_) => composing = false);
        Label.LostKeyboardFocus += (_,_) => composing = false;
        Label.TextChanged += (_,_) =>
        {
            if (Label.Visibility != Visibility.Visible) return;
            PositionLabel();
            bool hasText = !string.IsNullOrWhiteSpace(Label.Text);
            if (typed == hasText) return;
            typed = hasText;
            changed();
        };
        Label.PreviewKeyDown += (_,e) => e.Handled = TextCommand(e.Key,Keyboard.Modifiers);
        surface.MouseLeftButtonDown += (_,e) =>
        {
            if (Tool == null || Label.IsMouseOver) return;
            e.Handled = true;
            if (Tool != MarkKind.Text)
            {
                surface.Focus();
                if (!surface.CaptureMouse()) return;
            }
            Begin(e.GetPosition(surface));
        };
        surface.MouseMove += (_,e) =>
        {
            if (!surface.IsMouseCaptured) return;
            e.Handled = true;
            MoveTo(e.GetPosition(surface));
        };
        surface.MouseLeftButtonUp += (_,e) =>
        {
            if (!surface.IsMouseCaptured) return;
            e.Handled = true;
            End(e.GetPosition(surface));
        };
        surface.LostMouseCapture += (_,e) =>
        {
            if (e.OriginalSource == surface) ClearStroke();
        };
    }

    internal void RefreshImage()
    {
        surface.Width = settled.Width = live.Width = history.BaseImage.PixelWidth;
        surface.Height = settled.Height = live.Height = history.BaseImage.PixelHeight;
        settled.InvalidateVisual();
    }

    internal void Select(MarkKind? tool)
    {
        ClearStroke();
        FinishText();
        Tool = tool;
        IsHitTestVisible = tool.HasValue;
        Cursor = tool == MarkKind.Text ? Cursors.IBeam : Cursors.Cross;
        changed();
    }

    // Called by Snip at the start of PreviewKeyDown. True means let the
    // event continue down to the TextBox, without invoking selector commands.
    internal bool HandleKey(Key key, ModifierKeys modifiers) =>
        Label.Visibility == Visibility.Visible && (composing || key != Key.S || modifiers != ModifierKeys.Control)
        || points.Count != 0 && key != Key.Escape;

    internal bool TextCommand(Key key, ModifierKeys modifiers)
    {
        if (Label.Visibility != Visibility.Visible || composing || key is not (Key.Enter or Key.Escape)) return false;
        if (key == Key.Enter && modifiers == ModifierKeys.Shift)
        {
            int start = Label.SelectionStart;
            if (Label.Text.Length - Label.SelectionLength + 2 <= Label.MaxLength)
            {
                Label.SelectedText = Environment.NewLine;
                Label.Select(start + 2,0);
            }
            return true;
        }
        if (modifiers != ModifierKeys.None) return false;
        FinishText(key == Key.Escape);
        surface.Focus();
        return true;
    }

    private void StyleLabel()
    {
        if (Label.Visibility != Visibility.Visible) return;
        Label.FontSize = 14 + Stroke * 2;
        Label.Foreground = new SolidColorBrush(Ink);
        var paper = Palette.OnAccent(Ink);
        bool dark = paper.R < 128;
        Label.CaretBrush = dark ? Brushes.White : Brushes.Black;
        // The editing plate must stay neutral even over saturated source pixels.
        // It is never included in the exported image.
        outline.Background = dark ? Brushes.Black : Brushes.White;
        outline.BorderBrush = dark ? Brushes.White : Brushes.DimGray;
        prompt.Foreground = dark ? Brushes.White : Brushes.Black;
        PositionLabel();
    }

    internal void MoveLabel(Point point)
    {
        if (Label.Visibility != Visibility.Visible) return;
        anchor = Clamp(point);
        PositionLabel();
    }

    private void PositionLabel()
    {
        if (Label.Visibility != Visibility.Visible) return;
        // Work in original image pixels. Reserve a column at click time so
        // typing near the right edge wraps instead of chasing the caret left.
        double pad = Math.Min(8,Math.Max(0,(surface.Width-16)/2));
        double min = Math.Min(128,surface.Width - 2*pad);
        double x = Math.Clamp(Math.Round(anchor.X),pad,Math.Max(pad,surface.Width - pad - min));
        wrapWidth = Math.Max(1,surface.Width - x - pad);
        var text = CaptureMark.LabelText(Label.Text,Stroke,Label.Foreground,wrapWidth);
        // Reflow a long paste into unused space before clipping at the bottom.
        if (text.Height + 2 > surface.Height && x > pad)
        {
            x = pad;
            wrapWidth = Math.Max(1,surface.Width - 2*pad);
            text.MaxTextWidth = wrapWidth;
        }
        double width = Math.Min(wrapWidth,Math.Max(min,Math.Ceiling(text.WidthIncludingTrailingWhitespace)+2));
        double height = Math.Min(surface.Height,Math.Ceiling(Math.Max(text.Height,Label.FontSize * 1.25))+2);
        double inset = Math.Min(5,(surface.Height-height)/2);
        double y = Math.Clamp(Math.Round(anchor.Y),inset,Math.Max(inset,surface.Height - height - inset));
        // WPF's TextBoxView reserves two pixels on either side of the caret.
        Label.Width = width + 4;
        Label.Height = height;
        Canvas.SetLeft(Label,x-2);
        Canvas.SetTop(Label,y);
        outline.Width = width + 2*pad;
        outline.Height = height + 2*inset;
        Canvas.SetLeft(outline,x-pad);
        Canvas.SetTop(outline,y-inset);
        prompt.Visibility = Label.Text.Length == 0 && width > 50 ? Visibility.Visible : Visibility.Collapsed;
        prompt.MaxWidth = Math.Max(1,width-6);
        Canvas.SetLeft(prompt,x+4);
        Canvas.SetTop(prompt,y+Math.Max(0,(Label.FontSize*1.25-18)/2));
        grip.Visibility = width >= 44 && surface.Height - outline.Height >= 12 ? Visibility.Visible : Visibility.Collapsed;
        grip.Width = 30;
        Canvas.SetLeft(grip,x+width/2-15);
        Canvas.SetTop(grip,y-inset >= 5 ? y-inset-5 : y+height+inset-5);
    }

    private void FinishText(bool cancel = false)
    {
        if (Label.Visibility != Visibility.Visible) return;
        var origin = new Point(Canvas.GetLeft(Label)+2,Canvas.GetTop(Label));
        string text = Label.Text;
        Label.Visibility = outline.Visibility = grip.Visibility = prompt.Visibility = Visibility.Collapsed;
        Label.Clear();
        Label.IsUndoEnabled = false;
        Label.IsUndoEnabled = true;
        composing = typed = false;
        if (cancel || string.IsNullOrWhiteSpace(text)) changed();
        else Commit(new CaptureMark(MarkKind.Text,Ink,Stroke,new[] { origin },text) { WrapWidth = wrapWidth });
    }

    private Point Clamp(Point point) =>
        new(Math.Clamp(point.X,0,surface.Width),Math.Clamp(point.Y,0,surface.Height));

    internal void Begin(Point point)
    {
        if (Tool == null) return;
        FinishText();
        if (Tool == MarkKind.Text)
        {
            anchor = Clamp(point);
            Label.Visibility = outline.Visibility = Visibility.Visible;
            StyleLabel();
            Label.Focus();
            return;
        }
        points.Add(Clamp(point));
        MoveTo(point);
    }

    internal void MoveTo(Point point)
    {
        if (points.Count == 0 || Tool is not { } kind) return;
        var p = Clamp(point);
        if (kind == MarkKind.Pen && points[^1] != p)
        {
            if (points.Count < 8192) points.Add(p);
            else points[^1] = p;
        }
        // Reuse only the active gesture. ClearStroke drops the preview on
        // commit so the next drag cannot mutate the history's endpoints.
        string label = kind == MarkKind.Number ? history.NextNumber.ToString() : "";
        if (preview == null || styleChanged || preview.Text != label)
        {
            preview = new CaptureMark(kind,Ink,Stroke,kind == MarkKind.Pen ? points : new[] { points[0],p },label);
            styleChanged = false;
        }
        else if (preview.Points is Point[] ends) ends[1] = p;
        live.InvalidateVisual();
    }

    internal void End(Point point)
    {
        MoveTo(point);
        if (preview is not { } mark) return;
        try { Commit(mark); }
        finally { ClearStroke(); }
    }

    private void ClearStroke()
    {
        points.Clear();
        preview = null;
        live.InvalidateVisual();
        if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
    }

    private void Commit(CaptureMark mark)
    {
        if (!history.Mark(mark, keepPatch:true)) return;
        edits++;
        settled.InvalidateVisual();
        changed();
    }

    internal void Undo()
    {
        FinishText();
        if (!history.CanUndo) return;
        history.Undo();
        edits--;
        settled.InvalidateVisual();
        changed();
    }

    internal void Redo()
    {
        FinishText();
        if (!history.CanRedo) return;
        history.Redo();
        edits++;
        settled.InvalidateVisual();
        changed();
    }

    internal BitmapSource Render()
    {
        FinishText();
        return history.Render();
    }
}
