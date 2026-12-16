using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

public partial class Desk
{
    private void EnableMenuDrag(ContextMenu menu)
    {
        MenuItem? pressed = null;
        Point origin = default;
        bool suppressClick = false;
        foreach (MenuItem item in menu.Items)
        {
            if (item.Tag is not Feature feature) continue;
            item.PreviewMouseLeftButtonDown += (_, e) =>
            {
                pressed = item;
                origin = e.GetPosition(menu);
            };
            item.Click += (_, e) =>
            {
                // WPF can queue a Click after dismissing the popup. A drag must never run the command.
                if (suppressClick) { e.Handled = true; return; }
                menu.IsOpen = false;
                ActivateFavorite(feature);
            };
        }

        bool Moved(Point point) =>
            Math.Abs(point.X - origin.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(point.Y - origin.Y) >= SystemParameters.MinimumVerticalDragDistance;

        void Cancel()
        {
            if (pressed == null) return;
            pressed = null;
            suppressClick = true;
            menu.IsOpen = false;
        }

        // ContextMenu already captures the subtree, including movement off the pressed row.
        // Keep normal click and keyboard routing until the pointer crosses the drag threshold.
        menu.PreviewMouseMove += (_, e) =>
        {
            if (pressed?.Tag is not Feature feature) return;
            if (e.LeftButton != MouseButtonState.Pressed) return;
            if (!Moved(e.GetPosition(menu))) return;
            e.Handled = true;
            Cancel();
            // The popup and the workspace can be on monitors with different scale factors.
            if (IsActive && IsVisible && Mouse.LeftButton == MouseButtonState.Pressed &&
                Native.GetCursorPos(out var p))
                BeginMenuDrag(feature, PointFromScreen(new Point(p.X, p.Y)));
        };
        menu.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (pressed?.Tag is not Feature feature) return;
            if (Moved(e.GetPosition(menu)))
            {
                // A fast flick can cross the threshold before the first move is delivered.
                Point screen = menu.PointToScreen(e.GetPosition(menu));
                e.Handled = true;
                Cancel();
                if (!IsVisible || !IsActive) return;
                var drop = PointFromScreen(screen);
                BeginMenuDrag(feature, drop);
                ReleaseHomeIcon(drop);
            }
            else if (!pressed.IsMouseOver)
            {
                e.Handled = true;
                Cancel();
            }
            else pressed = null;
        };
        menu.PreviewKeyDown += (_, e) =>
        {
            if (pressed == null || e.Key != Key.Escape) return;
            e.Handled = true;
            Cancel();
        };
        void Deactivate(object? sender, EventArgs e) => Cancel();
        Deactivated += Deactivate;
        menu.Closed += (_, _) =>
        {
            Deactivated -= Deactivate;
            Cancel();
        };
    }
}
