using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

// One drawing surface per OCR result. A long screenshot can contain many
// thousands of tokens; only format and draw the rows visible in the viewport.
internal sealed class OcrTiles : FrameworkElement
{
    private const double Row = 37;
    private readonly ScrollViewer viewport;
    private readonly Typeface face = new("Segoe UI, Microsoft YaHei UI");
    private readonly List<int> starts = new();
    private readonly Rect[] cells;
    private readonly double[] naturalWidths;
    private double measuredDpi;
    private CultureInfo? measuredCulture;
    private readonly record struct LabelDrawing(Rect Cell, Brush Ink, double Dpi, CultureInfo Culture, DrawingGroup Drawing);
    private Dictionary<int, LabelDrawing> labels = new(), nextLabels = new();
    private readonly DispatcherTimer scroll = new() { Interval = TimeSpan.FromMilliseconds(45) };
    private double lineWidth;
    private int cursor;
    private bool painting, extending;
    internal OcrSelection Selection { get; }
    internal event Action? Changed;
    internal event Action? CopyRequested;
    internal event Action? InsertRequested;
    internal Rect Cell(int i) => cells[i];

    internal OcrTiles(OcrSelection selection, ScrollViewer viewport, bool english)
    {
        Selection = selection;
        this.viewport = viewport;
        cells = new Rect[selection.Count];
        naturalWidths = new double[selection.Count];
        Cursor = Cursors.Hand;
        Focusable = true;
        AutomationProperties.SetName(this, english ? "Select text. Arrow keys move, Space toggles, Shift selects a range." :
            "涂抹选择文字。方向键移动，空格切换，按住 Shift 连选。");
        Loaded += (_, _) => viewport.ScrollChanged += Scrolled;
        Unloaded += (_, _) => { viewport.ScrollChanged -= Scrolled; EndGesture(); };
        scroll.Tick += (_, _) =>
        {
            if (!IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed) { EndGesture(); return; }
            var p = Mouse.GetPosition(viewport);
            if (p.Y < 8 || p.Y > viewport.ViewportHeight - 8)
            {
                viewport.ScrollToVerticalOffset(viewport.VerticalOffset + (p.Y < 8 ? -Row : Row));
                ExtendTo(Mouse.GetPosition(this));
            }
        };
    }

    private void Scrolled(object sender, ScrollChangedEventArgs e) => InvalidateVisual();

    private FormattedText Format(string value, Brush brush) => new(value, CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight, face, 16, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? Math.Max(1, available.Width) : 420;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = CultureInfo.CurrentUICulture;
        if (measuredDpi != dpi || measuredCulture != culture)
        {
            // Width changes only require wrapping. Keep immutable token metrics
            // for the lifetime of this result, never the contents of other scans.
            var widths = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 0; i < cells.Length; i++)
            {
                string token = Selection.Label(i);
                double w = 32;
                if (token.Length > 1 && !widths.TryGetValue(token, out w))
                {
                    w = Math.Max(32, 14 + Math.Ceiling(Format(token, Brushes.Black).Width));
                    if (widths.Count < 512) widths.Add(token, w);
                }
                naturalWidths[i] = w;
            }
            measuredDpi = dpi;
            measuredCulture = culture;
        }
        else if (lineWidth == width) return new Size(width, starts.Count * Row);
        lineWidth = width;
        starts.Clear();
        double x = 0;
        void FillRow(int until, bool final)
        {
            if (starts.Count == 0) return;
            int first = starts[^1], count = until - first;
            double extra = Math.Max(0, width - cells[until - 1].Right) / count;
            // A partial last row stays readable instead of stretching a single
            // character into a full-width button.
            if (final) extra = Math.Min(extra, 9);
            for (int j = first; j < until; j++)
            {
                var c = cells[j];
                cells[j] = new Rect(c.X + (j - first) * extra, c.Y, c.Width + extra, c.Height);
            }
        }
        for (int i = 0; i < cells.Length; i++)
        {
            double w = Math.Min(width, naturalWidths[i]);
            // Line boundaries in the source are small visual gaps, not forced
            // display breaks. The selection model keeps the original text.
            if (Selection.StartsLine(i)) x += 8;
            else if (Selection.HasSpace(i)) x += 4;
            if (i == 0 || x + w > width)
            {
                FillRow(i, false);
                starts.Add(i);
                x = 0;
            }
            cells[i] = new Rect(x, (starts.Count - 1) * Row + 2, w, Row - 4);
            x += w + 3;
        }
        FillRow(cells.Length, true);
        return new Size(width, starts.Count * Row);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (starts.Count == 0) return;
        var ink = (Brush)FindResource("Ink");
        var bg = (Brush)FindResource("Layer");
        var active = (Brush)FindResource("Accent");
        var contrast = (Brush)FindResource("OnAccent");
        var outline = new Pen(active, 1);
        int row = Math.Clamp((int)(viewport.VerticalOffset / Row) - 1, 0, starts.Count - 1);
        double end = viewport.VerticalOffset + Math.Max(240, viewport.ViewportHeight) + Row;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = CultureInfo.CurrentUICulture;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        for (int i = starts[row]; i < cells.Length && cells[i].Top < end; i++)
        {
            var rect = cells[i];
            bool picked = Selection.IsSelected(i);
            dc.DrawRoundedRectangle(picked ? active : bg, IsKeyboardFocused && cursor == i ? outline : null, rect, 4, 4);
            // Dragging typically changes one or two labels. Keep only the
            // visible glyph drawings, scoped to this immutable OCR result.
            Brush brush = picked ? contrast : ink;
            if (!labels.TryGetValue(i, out var cached) || cached.Cell != rect ||
                cached.Ink != brush || cached.Dpi != dpi || cached.Culture != culture)
                cached = new(rect, brush, dpi, culture, DrawLabel(i, rect, brush));
            nextLabels[i] = cached;
            dc.DrawDrawing(cached.Drawing);
        }
        labels.Clear();
        (labels, nextLabels) = (nextLabels, labels);
    }

    private DrawingGroup DrawLabel(int index, Rect rect, Brush brush)
    {
        var label = Format(Selection.Label(index), brush);
        var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        double scale = Math.Min(1, Math.Max(1, rect.Width - 4) / Math.Max(1, label.Width));
        var drawing = new DrawingGroup();
        using var dc = drawing.Open();
        if (scale < 1) dc.PushTransform(new ScaleTransform(scale, scale, center.X, center.Y));
        dc.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
        if (scale < 1) dc.Pop();
        return drawing;
    }

    private int Index(Point point, bool nearest)
    {
        if (starts.Count == 0) return -1;
        int row = Math.Clamp((int)(point.Y / Row), 0, starts.Count - 1);
        int last = (row + 1 < starts.Count ? starts[row + 1] : cells.Length) - 1;
        for (int i = starts[row]; i <= last; ++i)
            if (cells[i].Contains(point) || (nearest && point.X <= cells[i].Right)) return i;
        return nearest ? last : -1;
    }

    private void Notify()
    {
        InvalidateVisual();
        Changed?.Invoke();
    }

    internal void BeginAt(Point position)
    {
        int i = Index(position, false);
        if (i < 0) return;
        extending = false;
        painting = true;
        Selection.Begin(cursor = i);
        Notify();
    }

    internal void ExtendTo(Point position)
    {
        if (!painting) return;
        int i = Index(position, true);
        if (i < 0 || i == cursor) return;
        Selection.Extend(cursor = i);
        Notify();
    }

    internal void EndGesture()
    {
        painting = extending = false;
        Selection.End();
        scroll.Stop();
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        BeginAt(e.GetPosition(this));
        if (!painting) return;
        if (CaptureMouse()) scroll.Start();
        else EndGesture();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (painting && e.LeftButton == MouseButtonState.Pressed) ExtendTo(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!painting) return;
        ExtendTo(e.GetPosition(this));
        EndGesture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => EndGesture();
    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusedChanged(e);
        if (!IsKeyboardFocused) EndGesture();
        InvalidateVisual();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (extending && e.Key is Key.LeftShift or Key.RightShift) EndGesture();
        base.OnKeyUp(e);
    }

    internal void ToggleAll()
    {
        EndGesture();
        Selection.SelectAll(Selection.SelectedCount != Selection.Count);
        Notify();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (cells.Length == 0) return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A)
        {
            EndGesture();
            Selection.SelectAll(true);
            Notify();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C) CopyRequested?.Invoke();
        else if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Enter) InsertRequested?.Invoke();
        else if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Space)
        {
            if (!e.IsRepeat) { EndGesture(); Selection.Begin(cursor); Selection.End(); Notify(); }
        }
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            var rect = cells[cursor];
            if (Keyboard.Modifiers == ModifierKeys.Shift)
            {
                if (!extending) Selection.Begin(cursor);
                extending = true;
            }
            else { extending = false; Selection.End(); }
            cursor = e.Key switch
            {
                Key.Left => Math.Max(0, cursor - 1),
                Key.Right => Math.Min(cells.Length - 1, cursor + 1),
                _ => Index(new Point(rect.Left + rect.Width / 2, rect.Top + (e.Key == Key.Up ? -Row : Row)), true)
            };
            if (extending) Selection.Extend(cursor);
            BringIntoView(cells[cursor]);
            Notify();
        }
        else return;
        e.Handled = true;
    }
}
