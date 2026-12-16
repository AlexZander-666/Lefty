using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal partial class ClayStudio : Window
{
    private readonly KeyMap map;
    private readonly Size available;
    private readonly List<Appearance> history = new();
    private ShapeLayout layout;
    private List<ClayCell> cells = new();
    private Appearance? start;
    private Feature? part;
    private Point anchor;
    private Point[]? stroke;
    private double zoom = 1;
    internal Appearance Result { get; private set; }
    private string L(string zh, string en) => Result.English ? en : zh;

    internal ClayStudio(Appearance style, KeyMap map, Size available)
    {
        this.map = map;
        this.available = available;
        Result = style.Outline.Length == 0
            ? style with { Clay = true, Outline = ClayLayout.DefaultOutline(), Aspect = 1.75 }
            : style with { Clay = true };
        InitializeComponent();
        Palette.Apply(this, Result);
        MaxWidth = available.Width;
        MaxHeight = available.Height;
        Title = L("捏一捏", "Mold");
        Board.ToolTip = L("拖动虚线改变轮廓。拖动色块或书写区移动，滚轮缩放。",
            "Drag the dotted edge to reshape. Drag tiles or the writing area to move. Scroll to resize.");
        AutomationProperties.SetName(Board, Title);
        AutomationProperties.SetHelpText(Board, (string)Board.ToolTip);
        DraftTitle.Text = L("书写区", "Writing area");
        Undo.Content = L("撤销", "Undo");
        Reset.Content = L("自动布局", "Auto arrange");
        Save.Content = Resources["Text.Apply"];
        Cancel.Content = Resources["Text.Cancel"];
        Loaded += (_, _) => Render();
    }

    private void BoardResized(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded && start == null) Render();
    }

    private void Render()
    {
        if (Board.ActualWidth < 60 || Board.ActualHeight < 60) return;
        layout = ShapeLayout.Fit(Result, available);
        zoom = Math.Min((Board.ActualWidth - 60) / layout.Width, (Board.ActualHeight - 60) / layout.Height);
        Model.Width = layout.Width;
        Model.Height = layout.Height;
        Model.RenderTransformOrigin = new Point(.5,.5);
        Model.RenderTransform = new ScaleTransform(zoom, zoom);
        var rect = layout.Content;
        Canvas.SetLeft(Writing, rect.X);
        Canvas.SetTop(Writing, rect.Y);
        Writing.Width = rect.Width;
        Writing.Height = rect.Height;
        Edge.StrokeThickness = 2 / zoom;
        Edge.Data = Paper.Data = Silhouette.GeometryFor(Result.Outline, layout.Width, layout.Height);
        cells = ClayLayout.Cells(Result, map, layout);
        Tiles.Children.Clear();
        for (int i = 0; i < cells.Count; ++i) Tiles.Children.Add(new ClayButton(cells[i], Result, map, i, true));
        Undo.IsEnabled = history.Count > 0;
        int overflow = ClayLayout.Actions(map).Length - cells.Count;
        Message.Text = overflow > 0 ? L($"{overflow} 个按钮保留在左下角。", $"{overflow} tools remain at bottom left.") : "";
    }

    private Point EdgePoint(Point cursor)
    {
        double best = double.PositiveInfinity;
        Point nearest = default;
        var a = Scaled(Result.Outline[^1]);
        foreach (var p in Result.Outline)
        {
            var b = Scaled(p);
            var v = b - a;
            var q = a + v * Math.Clamp((cursor - a) * v / Math.Max(.001, v.LengthSquared), 0, 1);
            double d = (q - cursor).LengthSquared;
            if (d < best) { best = d; nearest = q; }
            a = b;
        }
        return nearest;
    }

    private Point Scaled(Point p) => new(p.X * layout.Width, p.Y * layout.Height);
    private Feature? At(Point cursor)
    {
        if (layout.Content.Contains(cursor)) return Feature.Desk;
        return cells.Find(c => c.Shape.FillContains(cursor))?.Feature;
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        var cursor = e.GetPosition(Model);
        var edge = EdgePoint(cursor);
        bool rim = (cursor - edge).Length * zoom < 17;
        part = rim ? null : At(cursor);
        if (!rim && part == null) return;
        anchor = rim ? edge : cursor;
        start = Result;
        Grip.Visibility = Visibility.Collapsed;
        Board.CaptureMouse();
        e.Handled = true;
    }

    // Subdivide straight sections as well as corners so a long, flat edge
    // can be pulled in the middle. Displacement dies off smoothly on both sides.
    internal static Point[] Pull(Point[] outline, double width, double height, Point anchor, Vector delta)
    {
        double radius = Math.Clamp(Math.Min(width, height) * .39, 88, 220);
        var points = new List<Point>();
        Point Pixel(Point p) => new(p.X * width, p.Y * height);
        var a = Pixel(outline[^1]);
        foreach (var p in outline)
        {
            var b = Pixel(p);
            int count = Math.Clamp((int)Math.Ceiling((b - a).Length / 6), 1, 320);
            for (int i = 1; i <= count; i++)
            {
                Point at = a + (b - a) * ((double)i / count);
                double t = Math.Max(0, 1 - (at - anchor).Length / radius);
                points.Add(at + delta * (t * t * (3 - 2 * t)));
            }
            a = b;
        }
        return points.ToArray();
    }

    private void MovePointer(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(Model);
        if (start == null)
        {
            var nearest = EdgePoint(at);
            bool rim = (nearest - at).Length * zoom < 17;
            Board.Cursor = rim ? Cursors.Hand : At(at) == null ? Cursors.Arrow : Cursors.SizeAll;
            Grip.Visibility = rim ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(Grip, nearest.X - 10);
            Canvas.SetTop(Grip, nearest.Y - 10);
            return;
        }
        Vector shift = at - anchor;
        if (part == null)
        {
            stroke = Pull(start.Outline, layout.Width, layout.Height, anchor, shift);
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(stroke[0], true, true);
                ctx.PolyLineTo(stroke, true, true);
            }
            Edge.Data = Paper.Data = Tiles.Clip = geometry;
        }
        else if (VisualPart(part.Value) is { } moving)
        {
            Panel.SetZIndex(moving, 2);
            moving.Opacity = .8;
            moving.RenderTransform = new TranslateTransform(shift.X, shift.Y);
        }
    }

    private FrameworkElement? VisualPart(Feature f) => f == Feature.Desk ? Writing :
        Tiles.Children.OfType<ClayButton>().FirstOrDefault(button => button.Cell.Feature == f);

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (start == null) return;
        var at = e.GetPosition(Model);
        bool moved = (at - anchor).Length * zoom >= 3;
        var which = part;
        var outline = stroke;
        EndDrag();
        if (!moved) { Render(); return; }
        if (which != null) MovePart(which.Value, at - anchor, 1);
        else if (outline != null) Reshape(outline);
        e.Handled = true;
    }

    private void EndDrag()
    {
        start = null;
        stroke = null;
        Tiles.Clip = null;
        Writing.Opacity = 1;
        Writing.RenderTransform = Transform.Identity;
        Panel.SetZIndex(Writing, 0);
        if (Board.IsMouseCaptured) Board.ReleaseMouseCapture();
    }

    private void CaptureLost(object sender, MouseEventArgs e)
    {
        if (start == null) return;
        EndDrag();
        Render();
    }

    internal void Reshape(Point[] points)
    {
        try
        {
            double aspect = (points.Max(p => p.X) - points.Min(p => p.X)) /
                (points.Max(p => p.Y) - points.Min(p => p.Y));
            var proposed = Result with { Outline = Silhouette.Normalize(points), Aspect = aspect };
            _ = ShapeLayout.Fit(proposed, available);
            Commit(proposed);
            var scale = (ScaleTransform)Model.RenderTransform;
            ClayMotion.Spring(scale, ScaleTransform.ScaleXProperty, zoom * 1.035, zoom);
            ClayMotion.Spring(scale, ScaleTransform.ScaleYProperty, zoom * .95, zoom);
        }
        catch (InvalidDataException)
        {
            Render();
            Message.Text = L("这个形状放不下书写区，已回弹。试着少捏一点。", "Too little room to write. Try a smaller pull.");
        }
    }

    private void ResizePart(object sender, MouseWheelEventArgs e)
    {
        if (start != null || At(e.GetPosition(Model)) is not { } f) return;
        MovePart(f, default, e.Delta > 0 ? 1.13 : 1 / 1.13);
        e.Handled = true;
    }

    internal void MovePart(Feature f, Vector delta, double factor)
    {
        var positions = Result.Places == null ? new Dictionary<Feature, ClayPlace>() : new(Result.Places);
        foreach (var cell in cells)
            positions[cell.Feature] = new(cell.Center.X / layout.Width, cell.Center.Y / layout.Height, cell.Scale);
        var area = layout.Content;
        if (f == Feature.Desk)
            positions[f] = new((area.X + area.Width / 2) / layout.Width, (area.Y + area.Height / 2) / layout.Height,
                positions.TryGetValue(f, out var prev) ? prev.Scale : 1);
        if (!positions.TryGetValue(f, out var place)) return;
        positions[f] = new(Math.Clamp(place.X + delta.X / layout.Width, 0, 1),
            Math.Clamp(place.Y + delta.Y / layout.Height, 0, 1), Math.Clamp(place.Scale * factor, .55, 1.9));
        Commit(Result with { Places = positions });
        if (VisualPart(f) is ClayButton button) button.Bounce();
    }

    private void Commit(Appearance value)
    {
        if (history.Count >= 40) history.RemoveAt(0);
        history.Add(Result);
        Result = value;
        Render();
    }

    private void UndoClick(object sender, RoutedEventArgs e)
    {
        if (history.Count == 0) return;
        Result = history[^1];
        history.RemoveAt(history.Count - 1);
        Render();
    }

    private void ResetClick(object sender, RoutedEventArgs e) => Commit(Result with { Places = null });
    private void SaveClick(object sender, RoutedEventArgs e) => DialogResult = true;
    private void StudioKey(object sender, KeyEventArgs e)
    {
        if (start != null && e.Key == Key.Escape)
        {
            EndDrag();
            Render();
            e.Handled = true;
        }
        else if (start == null && e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
        {
            UndoClick(sender, e);
            e.Handled = true;
        }
    }
}
