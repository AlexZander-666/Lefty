using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

// Pixel-based viewers only. Keep keyboard, thumb drags, touch and item-based
// virtualized lists on their native paths. Never run a permanent frame loop.
internal sealed class WheelScroll
{
    private readonly ScrollViewer view;
    private double from, target;
    private long start;

    internal static void Attach(ScrollViewer view) => _ = new WheelScroll(view);

    private WheelScroll(ScrollViewer view)
    {
        this.view = view;
        view.PreviewMouseWheel += Wheel;
        view.PreviewMouseDown += (_, _) => Stop();
        view.PreviewKeyDown += (_, _) => Stop();
        view.IsVisibleChanged += (_, _) => Stop();
        view.Unloaded += (_, _) => Stop();
        view.ScrollChanged += (_, e) =>
        {
            if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) Stop();
        };
    }

    internal static double Destination(double offset, int delta, int lines, double page, double limit) =>
        Math.Clamp(offset - delta / 120d * (lines < 0 ? page : lines * 16d), 0, limit);

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || view.CanContentScroll || view.ScrollableHeight <= 0 ||
            Keyboard.Modifiers != ModifierKeys.None || Mouse.LeftButton == MouseButtonState.Pressed) return;
        int lines = SystemParameters.WheelScrollLines;
        if (lines == 0) { e.Handled = true; return; }
        double current = view.VerticalOffset;
        // Accumulate sub-detent input. On reversal discard any pending movement
        // in the old direction instead of making the user scroll against it.
        double origin = start == 0 || (target - current) * e.Delta > 0 ? current : target;
        target = Destination(origin, e.Delta, lines, view.ViewportHeight, view.ScrollableHeight);
        e.Handled = true;
        if (target == current) { Stop(); return; }
        if (start != 0) return;
        from = current;
        CompositionTarget.Rendering += Frame;
        start = Stopwatch.GetTimestamp();
    }

    private void Frame(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(start, now).TotalMilliseconds;
        start = now;
        double remaining = SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast
            ? (target - from) * Math.Exp(-elapsed / 22) : 0;
        if (Math.Abs(remaining) < .5) { view.ScrollToVerticalOffset(target); Stop(); }
        else
        {
            from = target - remaining;
            view.ScrollToVerticalOffset(from);
        }
    }

    private void Stop()
    {
        if (start == 0) return;
        CompositionTarget.Rendering -= Frame;
        start = 0;
    }
}
