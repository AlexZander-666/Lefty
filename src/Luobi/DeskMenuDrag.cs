using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    internal MoreGesture? MenuGesture { get; private set; }

    private void EnableMenuDrag(ContextMenu menu)
    {
        if (menu.Items.OfType<MenuItem>().Any(i => i.Tag is Feature))
            MenuGesture = new MoreGesture(this, menu);
    }

    // Keep ContextMenu's subtree capture until a drag leaves the popup.
    internal sealed class MoreGesture
    {
        private readonly Desk owner;
        private readonly ContextMenu menu;
        private readonly DispatcherTimer hold = new() { Interval = TimeSpan.FromMilliseconds(450) };
        private readonly DispatcherTimer scroll = new() { Interval = TimeSpan.FromMilliseconds(40) };
        private MenuItem[] items;
        private MenuItem? pressed, anchor, suppressClick;
        private ModifierKeys selectionModifiers;
        private Point origin, pointer;
        private bool[]? previous;
        private bool drag, onHandle, dismissed;
        private int insertion;

        private ScrollViewer View => (ScrollViewer)menu.Template.FindName("MenuScroll", menu);
        private Border Line => (Border)menu.Template.FindName("Insertion", menu);
        private bool Selecting => items.Any(i => i.IsChecked);

        internal MoreGesture(Desk desk, ContextMenu popup)
        {
            owner = desk;
            menu = popup;
            items = menu.Items.OfType<MenuItem>().ToArray();
            foreach (var item in items)
            {
                item.PreviewMouseRightButtonDown += (_, e) => e.Handled = true;
                item.PreviewMouseRightButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (item.Tag is not Feature feature || pressed != null) return;
                    Cancel();
                    owner.OpenFeatureOptions(feature);
                };
                item.PreviewMouseLeftButtonDown += (_, e) =>
                {
                    if (!item.IsEnabled) return;
                    e.Handled = true;
                    Press(item, e.GetPosition(menu), e.GetPosition(item).X <= 36, Keyboard.Modifiers);
                };
                item.Click += (_, e) =>
                {
                    // Keep keyboard activation, but reject delayed clicks after a drag.
                    e.Handled = true;
                    if (!dismissed && pressed == null && !Selecting && suppressClick != item) Activate(item);
                };
            }
            menu.PreviewMouseMove += (_, e) =>
            {
                if (pressed == null) return;
                e.Handled = true;
                if (e.LeftButton == MouseButtonState.Pressed) Move(e.GetPosition(menu));
                else Reset();
            };
            menu.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (pressed == null) return;
                e.Handled = true;
                Release(e.GetPosition(menu));
            };
            menu.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Cancel();
                }
                else if (e.Key is Key.Enter or Key.Space)
                {
                    if (pressed != null || Selecting) e.Handled = true;
                    else suppressClick = null;
                }
            };
            hold.Tick += (_, _) =>
            {
                hold.Stop();
                if (pressed != null && Mouse.LeftButton == MouseButtonState.Pressed) BeginSelection();
            };
            scroll.Tick += (_, _) =>
            {
                if (pressed == null || Mouse.LeftButton != MouseButtonState.Pressed) { Reset(); return; }
                double step = pointer.Y < 26 ? -14 : pointer.Y > menu.ActualHeight - 26 ? 14 : 0;
                if (step != 0) View.ScrollToVerticalOffset(View.VerticalOffset + step);
            };
            menu.Opened += (_, _) => View.ScrollChanged += (_, _) =>
            {
                if (pressed != null && (drag || previous != null)) Update(pointer);
            };
            owner.Deactivated += Deactivate;
            menu.Closed += (_, _) =>
            {
                owner.Deactivated -= Deactivate;
                dismissed |= pressed != null || Selecting;
                Reset();
                if (owner.MenuGesture == this) owner.MenuGesture = null;
            };
        }

        private void Deactivate(object? sender, EventArgs e) => Cancel();

        private void Activate(MenuItem item)
        {
            if (!item.IsEnabled || item.Tag is not Feature f || !owner.Shortcuts.InMenu(f)) return;
            Cancel();
            owner.ActivateFavorite(f);
        }

        private void Cancel()
        {
            dismissed = true;
            Reset();
            menu.IsOpen = false;
        }

        private void Reset()
        {
            hold.Stop();
            scroll.Stop();
            pressed = null;
            previous = null;
            selectionModifiers = ModifierKeys.None;
            drag = false;
            menu.ClearValue(CursorProperty);
            menu.ClearValue(ForceCursorProperty);
            if (menu.IsOpen) Line.Visibility = Visibility.Collapsed;
        }

        internal void Press(MenuItem item, Point point, bool onIcon = false, ModifierKeys modifiers = ModifierKeys.None)
        {
            if (dismissed || !item.IsEnabled || !items.Contains(item)) return;
            Reset();
            suppressClick = null;
            selectionModifiers = modifiers & SelectionKeys;
            pressed = item;
            origin = pointer = point;
            onHandle = onIcon && !Selecting && selectionModifiers == ModifierKeys.None;
            if (!item.IsChecked && selectionModifiers == ModifierKeys.None) hold.Start();
        }

        internal void BeginSelection()
        {
            hold.Stop();
            if (pressed == null || previous != null || drag) return;
            bool shift = (selectionModifiers & ModifierKeys.Shift) != 0;
            if (!shift || anchor?.IsEnabled != true) anchor = pressed;
            previous = shift && (selectionModifiers & ModifierKeys.Control) == 0
                ? new bool[items.Length] : items.Select(i => i.IsChecked).ToArray();
            pressed.IsChecked = true;
            menu.Cursor = Cursors.Cross;
            menu.ForceCursor = true;
        }

        private bool Moved(Point point) =>
            Math.Abs(point.X - origin.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(point.Y - origin.Y) >= SystemParameters.MinimumVerticalDragDistance;

        private Feature[] Moving() => items.Where(i => i.IsEnabled && (pressed!.IsChecked ? i.IsChecked : i == pressed))
            .Select(i => (Feature)i.Tag).ToArray();

        private void Update(Point point)
        {
            double Top(MenuItem row) => row.TranslatePoint(new Point(), View).Y;
            double y = Math.Clamp(menu.TranslatePoint(point, View).Y, 0, Math.Max(0, View.ActualHeight - 1));
            if (previous != null)
            {
                int start = Array.IndexOf(items, anchor);
                int end = start;
                while (end > 0 && y < Top(items[end-1]) + items[end-1].ActualHeight) end--;
                while (end+1 < items.Length && y >= Top(items[end+1])) end++;
                for (int i = 0; i < items.Length; ++i)
                    items[i].IsChecked = items[i].IsEnabled && (previous[i] ||
                        i >= Math.Min(start,end) && i <= Math.Max(start,end));
                return;
            }
            insertion = items.TakeWhile(row => y >= Top(row) + row.ActualHeight / 2).Count();
            double lineY = insertion < items.Length ? Top(items[insertion]) : Top(items[^1]) + items[^1].ActualHeight;
            Line.Margin = new Thickness(2, Math.Clamp(lineY - 1, 0, Math.Max(0, View.ActualHeight - 2)), 2, 0);
            Line.Visibility = Visibility.Visible;
        }

        internal void Move(Point point, bool released = false)
        {
            if (pressed == null || (!drag && previous == null && !Moved(point))) return;
            pointer = point;
            hold.Stop();
            if (selectionModifiers != ModifierKeys.None) BeginSelection();
            // A sweep can continue scrolling at either edge. A fresh drag on
            // a selected row (or the icon handle) can leave the popup.
            if (previous == null && !new Rect(menu.RenderSize).Contains(point))
            {
                var moving = Moving();
                var screen = menu.PointToScreen(point);
                Cancel();
                if (!owner.IsActive || !owner.IsVisible) return;
                var at = owner.PointFromScreen(screen);
                owner.BeginMenuDrag(moving, at);
                if (released) owner.ReleaseHomeIcon(at);
                return;
            }
            if (previous == null && !drag)
            {
                if (!onHandle && !pressed.IsChecked) BeginSelection();
                else
                {
                    drag = true;
                    menu.Cursor = Cursors.SizeNS;
                    menu.ForceCursor = true;
                }
            }
            Update(point);
            scroll.Start();
        }

        internal void Release(Point point)
        {
            if (pressed == null) return;
            Move(point, released: true);
            if (pressed == null) return;
            var row = pressed;
            bool swept = previous != null;
            var moving = drag ? Moving() : null;
            var keys = selectionModifiers;
            Reset();
            if (swept) return;
            if (moving != null)
            {
                Reorder(moving);
                return;
            }
            if (!new Rect(row.RenderSize).Contains(menu.TranslatePoint(point, row))) return;
            if (keys == ModifierKeys.None && !Selecting) { Activate(row); return; }
            // MenuItem can report Click after the handled release. In
            // particular, clearing the last check must not run that command.
            suppressClick = row;
            if (keys == ModifierKeys.None)
            {
                foreach (var item in items) item.IsChecked = false;
                anchor = null;
            }
            else SelectWithModifiers(items.Where(i => i.IsEnabled && i.IsVisible).ToArray(), row,
                keys, ref anchor, i => i.IsChecked, (item, value) => item.IsChecked = value);
        }

        private void Reorder(Feature[] moving)
        {
            var map = owner.Shortcuts.ReorderMore(moving, insertion);
            if (ReferenceEquals(map, owner.Shortcuts)) return;
            // Reorder the existing rows without rebuilding the workspace, closing
            // the popup or touching the editor's current selection.
            var byFeature = items.ToDictionary(i => (Feature)i.Tag);
            var order = map.MenuFeatures().ToArray();
            if (order.Length != items.Length || !order.All(byFeature.ContainsKey)) { Cancel(); return; }
            items = order.Select(f => byFeature[f]).ToArray();
            var offset = View.VerticalOffset;
            for (int i = 0; i < items.Length; ++i)
            {
                if (menu.Items[i] == items[i]) continue;
                menu.Items.Remove(items[i]);
                menu.Items.Insert(i, items[i]);
            }
            View.ScrollToVerticalOffset(offset);
            owner.shortcuts = map;
            owner.HomeOrderChanged?.Invoke(map);
        }
    }
}
