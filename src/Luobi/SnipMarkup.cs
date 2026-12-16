using System;
using System.Collections.Generic;
using System.Globalization;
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
    private bool composing, typed, styleChanged;
    private Color ink = Color.FromRgb(226,54,53);
    private double stroke = 4;

    internal MarkKind? Tool { get; private set; }
    internal bool CanUndo => history.CanUndo || typed;
    internal bool CanRedo => history.CanRedo && !typed;
    // The bounded history can evict the original state before the last undo.
    internal bool HasEdits => edits != 0 || typed;
    internal Color Ink { get => ink; set { ink = value; styleChanged = true; PositionLabel(); } }
    internal double Stroke { get => stroke; set { stroke = value; styleChanged = true; PositionLabel(); } }
    internal TextBox Label { get; } = new()
    {
        Visibility = Visibility.Collapsed, MaxLength = 256, Padding = new Thickness(0),
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"), Cursor = Cursors.IBeam,
        BorderThickness = new Thickness(1), BorderBrush = Brushes.DeepSkyBlue
    };

    internal SnipMarkup(BitmapSource source, bool english, Action changed)
    {
        this.changed = changed;
        history = new CaptureHistory(source);
        IsHitTestVisible = false;
        ClipToBounds = true;
        surface.Width = source.PixelWidth;
        surface.Height = source.PixelHeight;
        settled = new Layer(dc =>
        {
            dc.DrawImage(history.BaseImage,new Rect(0,0,surface.Width,surface.Height));
            history.DrawMarks(dc);
        });
        live = new Layer(dc => preview?.Draw(dc,true));
        foreach (var layer in new[] { settled,live })
        {
            layer.Width = surface.Width;
            layer.Height = surface.Height;
            layer.IsHitTestVisible = false;
            surface.Children.Add(layer);
        }
        surface.Children.Add(Label);
        Children.Add(new Viewbox { Stretch = Stretch.Fill, Child = surface });

        // Snip disables the IME for its single-key commands. Only the label
        // opts back in, and candidate selection must not commit a mark.
        InputMethod.SetIsInputMethodEnabled(Label,true);
        AutomationProperties.SetName(Label,english ? "Text annotation" : "文字标注");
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
        Label.PreviewKeyDown += (_,e) =>
        {
            if (composing || e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            FinishText(e.Key == Key.Escape);
            surface.Focus();
        };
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

    private void PositionLabel()
    {
        if (Label.Visibility != Visibility.Visible) return;
        Label.FontSize = 14 + Stroke * 2;
        Label.Foreground = new SolidColorBrush(Ink);
        Label.Background = new SolidColorBrush(Palette.OnAccent(Ink)) { Opacity = .9 };
        Label.CaretBrush = Label.Foreground;
        var text = new FormattedText(Label.Text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(Label.FontFamily,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),
            Label.FontSize,Label.Foreground,1);
        Label.Width = Math.Min(surface.Width,Math.Max(42,text.WidthIncludingTrailingWhitespace + 10));
        Canvas.SetLeft(Label,Math.Min(anchor.X,surface.Width - Label.Width));
        Canvas.SetTop(Label,Math.Min(anchor.Y,Math.Max(0,surface.Height - text.Height - 4)));
    }

    private void FinishText(bool cancel = false)
    {
        if (Label.Visibility != Visibility.Visible) return;
        var origin = new Point(Canvas.GetLeft(Label),Canvas.GetTop(Label));
        string text = Label.Text;
        Label.Visibility = Visibility.Collapsed;
        Label.Clear();
        composing = typed = false;
        if (cancel || string.IsNullOrWhiteSpace(text)) changed();
        else Commit(new CaptureMark(MarkKind.Text,Ink,Stroke,new[] { origin },text));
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
            Label.Visibility = Visibility.Visible;
            PositionLabel();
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
        try
        {
            var rect = new Rect(mark.Points[0],mark.Points[^1]);
            if (mark.Kind is not (MarkKind.Number or MarkKind.Pen or MarkKind.Arrow) &&
                (rect.Width < 1 || rect.Height < 1)) return;
            if (mark.Kind == MarkKind.Arrow && (mark.Points[0]-mark.Points[^1]).Length < 1) return;
            Commit(mark);
        }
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
        history.Mark(mark);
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
