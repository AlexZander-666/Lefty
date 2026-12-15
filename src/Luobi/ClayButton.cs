using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Luobi;

// The visible contour is also the pointer target. A rectangular Button
// template would intercept clicks meant for neighboring cells.
internal sealed class ClayButton : Button
{
    internal ClayCell Cell { get; }
    internal Feature CommandIcon { get; private set; }
    private readonly Appearance style;
    private readonly Brush paint;
    private readonly ScaleTransform stretch;
    private readonly Rect bounds;
    private readonly bool editing;
    private static readonly ControlTemplate EmptyFace = new(typeof(Button))
        { VisualTree = new FrameworkElementFactory(typeof(Decorator)) };

    internal ClayButton(ClayCell cell, Appearance style, KeyMap map, int index, bool editing)
    {
        Cell = cell;
        this.style = style;
        this.editing = editing;
        paint = ClayLayout.Fill(style, index);
        bounds = cell.Shape.Bounds;
        Style = null;
        Template = EmptyFace;
        FocusVisualStyle = null;
        Width = bounds.Width;
        Height = bounds.Height;
        Canvas.SetLeft(this, bounds.X);
        Canvas.SetTop(this, bounds.Y);
        RenderTransform = stretch = new ScaleTransform(1, 1, cell.Center.X - bounds.X, cell.Center.Y - bounds.Y);
        Cursor = editing ? Cursors.SizeAll : Cursors.Hand;
        Focusable = !editing;
        SetCommand(cell.Feature, map);
    }

    internal void SetCommand(Feature f, KeyMap map, string? caption = null)
    {
        CommandIcon = f;
        string full = caption ?? Features.Name(f, style.English);
        string shortcut = map.KeysFor(f) is [var key, ..] ? key.ToString() : "";
        ToolTip = full;
        AutomationProperties.SetName(this, full);
        AutomationProperties.SetAcceleratorKey(this, shortcut);
        InvalidateVisual();
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters p)
    {
        Point at = p.HitPoint;
        at.Offset(bounds.Left, bounds.Top);
        return Cell.Shape.FillContains(at) ? new PointHitTestResult(this, p.HitPoint) : null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
        var ink = style.Dark ? Brushes.White : Brushes.Black;
        dc.DrawGeometry(paint, null, Cell.Shape);
        dc.PushClip(Cell.Shape);
        if (IsKeyboardFocused || IsMouseOver)
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                new Pen(ink, IsKeyboardFocused ? 5 : 2), Cell.Shape);
        double size = Math.Clamp(Cell.Radius * .75, 22, 42);
        dc.PushTransform(new TranslateTransform(Cell.Center.X - size / 2, Cell.Center.Y - size / 2));
        dc.PushTransform(new ScaleTransform(size / 24, size / 24));
        var pen = new Pen(ink, 1.65) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, pen, FeatureIcons.For(CommandIcon));
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsMouseOverProperty || e.Property == IsKeyboardFocusedProperty || e.Property == IsPressedProperty)
        {
            InvalidateVisual();
            if (stretch != null && !editing && e.Property == IsPressedProperty) Bounce(IsPressed);
        }
    }

    internal void Bounce(bool pressed = false)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        ClayMotion.Spring(stretch, ScaleTransform.ScaleXProperty, pressed ? 1 : 1.055, pressed ? 1.055 : 1, pressed);
        ClayMotion.Spring(stretch, ScaleTransform.ScaleYProperty, pressed ? 1 : .89, pressed ? .89 : 1, pressed);
    }
}

internal static class ClayMotion
{
    internal static void Spring(Animatable target, DependencyProperty property, double from, double to, bool press = false)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(press ? 85 : 420))
        {
            EasingFunction = press ? new QuadraticEase { EasingMode = EasingMode.EaseOut }
                : new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = EasingMode.EaseOut },
            FillBehavior = press ? FillBehavior.HoldEnd : FillBehavior.Stop
        };
        target.BeginAnimation(property, animation);
    }
}
