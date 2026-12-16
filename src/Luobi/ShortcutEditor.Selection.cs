using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

internal partial class ShortcutEditor
{
    private readonly HashSet<Feature> selectedRows = new();
    private readonly DispatcherTimer hold = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer autoScroll = new() { Interval = TimeSpan.FromMilliseconds(32) };
    private readonly Border favoriteGroup = Group(false), otherGroup = Group(true);
    private Feature? pressedRow;
    private Point pressPoint;
    private Point? pendingDrop;
    private bool justHeld, draggingRows;
    private IEnumerable<DockPanel> FeatureRows => Rows.Children.OfType<DockPanel>();
    private IEnumerable<DockPanel> VisibleRows => FeatureRows.Where(row => row.Visibility == Visibility.Visible);
    private static IEnumerable<Feature> Ordered(Feature[]? order) =>
        (order ?? []).Intersect(Features.All).Union(Features.All);

    // The absent row has no drag handle in Lite. Merge its old slot back into
    // the persisted order, including when the visible rows return to defaults.
    private static Feature[]? KeepTranslationSlot(Feature[]? previous, Feature[]? visible)
    {
        if (Features.TranslationAvailable || previous == null) return visible;
        int at = Array.IndexOf(previous, Feature.Translate);
        if (at < 0) return visible;
        var order = (visible ?? Features.All).ToList();
        order.Insert(Math.Min(at, order.Count), Feature.Translate);
        return order.ToArray();
    }

    private static Border Group(bool divider)
    {
        var label = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 12 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        var bar = new Border
        {
            Child = label, Margin = new Thickness(8, 3, 8, 2), Padding = new Thickness(0, 5, 0, 3),
            BorderThickness = new Thickness(0, divider ? 1 : 0, 0, 0)
        };
        bar.SetResourceReference(Border.BorderBrushProperty, "Edge");
        return bar;
    }

    private void UpdateGroups(int count)
    {
        if (!favorites) return;
        var pins = Value.Pins;
        int n = VisibleRows.Count(row => pins.Contains((Feature)row.Tag));
        ((TextBlock)favoriteGroup.Child).Text = L($"常用  ·  {n}", $"Favorites  ·  {n}");
        ((TextBlock)otherGroup.Child).Text = L($"不常用  ·  {count - n}", $"Other features  ·  {count - n}");
        // Keep both destinations available even when a group has no matching rows.
        favoriteGroup.Visibility = otherGroup.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddSelectableRow(DockPanel row)
    {
        var box = new CheckBox
        {
            IsHitTestVisible = false, Focusable = false, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 6, 0), Visibility = Visibility.Collapsed
        };
        var feature = (Feature)row.Tag;
        AutomationProperties.SetName(box, Label(feature));
        AutomationProperties.SetHelpText(box, Details(feature));
        row.Children.Insert(0, box);
        Rows.Children.Add(row);
    }

    private void ShowRowSelection()
    {
        int count = selectedRows.Count;
        bool active = count > 0;
        foreach (var row in FeatureRows)
        {
            bool selected = selectedRows.Contains((Feature)row.Tag);
            var box = (CheckBox)row.Children[0];
            box.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            box.IsChecked = selected;
            row.Background = selected ? (Brush)Resources["Layer"] : Brushes.Transparent;
            row.Cursor = active ? selected ? Cursors.SizeNS : Cursors.Hand : null;
        }
        DoneSelecting.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        Reset.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        if (active) DoneSelecting.Content = L($"完成 ({count})", $"Done ({count})");
    }

    internal void ToggleRow(Feature feature)
    {
        if (!VisibleRows.Any(row => Equals(row.Tag, feature))) return;
        StopRecording();
        if (!selectedRows.Add(feature)) selectedRows.Remove(feature);
        ShowRowSelection();
    }

    internal void EndSelection()
    {
        CancelGesture();
        selectedRows.Clear();
        ShowRowSelection();
    }

    private void DoneSelectingClick(object sender, RoutedEventArgs e) => EndSelection();

    internal void MoveSelection(int insertion, bool intoFavorites = false)
    {
        var visible = VisibleRows.Select(row => (Feature)row.Tag).ToArray();
        var moving = visible.Where(selectedRows.Contains).ToArray();
        if (moving.Length == 0) return;
        var reordered = visible.Except(moving).ToList();
        int slot = visible.Take(insertion).Count(f => !selectedRows.Contains(f));
        reordered.InsertRange(slot, moving);
        // Only replace matching positions. A filter must not reorder unrelated commands.
        int index = 0;
        var order = FeatureRows.Select(row => (Feature)row.Tag)
            .Select(f => visible.Contains(f) ? reordered[index++] : f).ToArray();
        if (!favorites) Value = Value with { ShortcutOrder = KeepTranslationSlot(Value.ShortcutOrder, order) };
        else
        {
            var map = Value;
            foreach (var feature in moving)
                if (map.Pins.Contains(feature) != intoFavorites) map = map.ChangePin(feature, intoFavorites);
            var pins = order.Intersect(map.Pins).ToArray();
            Value = map.WithPins(pins) with
            {
                FavoriteOrder = KeepTranslationSlot(map.FavoriteOrder, order),
                HomeOrder = map.HomeOrder == null || pins.SequenceEqual(Value.Pins) ? map.HomeOrder :
                    pins.Union(map.HomeOrder).ToArray()
            };
        }
        BuildRows();
    }

    private static bool BeyondThreshold(Vector distance) =>
        Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance;

    private void EnableRowSelection()
    {
        ListScroll.PreviewMouseLeftButtonDown += (_, e) =>
        {
            pressPoint = e.GetPosition(ListScroll);
            if (pressPoint.X > ListScroll.ViewportWidth) return; // native scroll bar
            var row = VisibleRows.FirstOrDefault(r => r.IsMouseOver);
            if (row == null) { EndSelection(); return; }
            pressedRow = (Feature)row.Tag;
            if (selectedRows.Count == 0) hold.Start();
            else
            {
                e.Handled = true;
                if (!ListScroll.CaptureMouse()) CancelGesture();
            }
        };
        hold.Tick += (_, _) =>
        {
            hold.Stop();
            if (pressedRow is not { } feature || Mouse.LeftButton != MouseButtonState.Pressed ||
                BeyondThreshold(Mouse.GetPosition(ListScroll) - pressPoint) || !ListScroll.CaptureMouse())
            {
                CancelGesture();
                return;
            }
            // Taking capture from the original button cancels its click.
            justHeld = true;
            ToggleRow(feature);
        };
        ListScroll.PreviewMouseMove += (_, e) =>
        {
            if (pressedRow is not { } feature) return;
            var point = e.GetPosition(ListScroll);
            if (e.LeftButton != MouseButtonState.Pressed) { CancelGesture(); return; }
            if (!draggingRows && !BeyondThreshold(point - pressPoint)) return;
            if (!ListScroll.IsMouseCaptured || !selectedRows.Contains(feature)) { CancelGesture(); return; }
            e.Handled = true;
            draggingRows = true;
            autoScroll.Start();
            QueueMarker(point);
        };
        autoScroll.Tick += (_, _) =>
        {
            if (!draggingRows || Mouse.LeftButton != MouseButtonState.Pressed) { CancelGesture(); return; }
            var p = Mouse.GetPosition(ListScroll);
            if (p.X < 0 || p.X > ListScroll.ActualWidth) return;
            if (p.Y < 28) ListScroll.ScrollToVerticalOffset(ListScroll.VerticalOffset - 14);
            else if (p.Y > ListScroll.ActualHeight - 28) ListScroll.ScrollToVerticalOffset(ListScroll.VerticalOffset + 14);
            else return;
            QueueMarker(p);
        };
        ListScroll.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (pressedRow is not { } feature) return;
            var point = e.GetPosition(ListScroll);
            bool captured = ListScroll.IsMouseCaptured, drag = draggingRows, held = justHeld;
            CancelGesture();
            if (!captured) return;
            e.Handled = true;
            if (drag) DropAt(point, true);
            else if (!held && !BeyondThreshold(point - pressPoint)) ToggleRow(feature);
        };
        ListScroll.LostMouseCapture += (_, e) =>
        {
            if (e.OriginalSource == ListScroll) CancelGesture();
        };
    }

    private void QueueMarker(Point point)
    {
        if (pendingDrop == null) CompositionTarget.Rendering += ShowMarker;
        pendingDrop = point;
    }

    private void ShowMarker(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= ShowMarker;
        if (pendingDrop is { } point && draggingRows) DropAt(point, false);
        pendingDrop = null;
    }

    private void CancelGesture()
    {
        if (pendingDrop != null) CompositionTarget.Rendering -= ShowMarker;
        pendingDrop = null;
        hold.Stop();
        autoScroll.Stop();
        pressedRow = null;
        justHeld = draggingRows = false;
        DropMarker.Visibility = Visibility.Collapsed;
        if (ListScroll.IsMouseCaptured) ListScroll.ReleaseMouseCapture();
    }

    private void DropAt(Point point, bool commit)
    {
        if (!new Rect(ListScroll.RenderSize).Contains(point))
        {
            DropMarker.Visibility = Visibility.Collapsed;
            return;
        }
        double Top(FrameworkElement element) => element.TranslatePoint(new Point(), ListScroll).Y;
        bool above = favorites && point.Y < Top(otherGroup) + otherGroup.ActualHeight / 2;
        var pins = Value.Pins;
        int insertion = 0;
        double marker = favorites ? Top(above ? favoriteGroup : otherGroup) + (above ? favoriteGroup : otherGroup).ActualHeight : 0;
        foreach (var row in VisibleRows)
        {
            if (favorites && pins.Contains((Feature)row.Tag) != above)
            {
                if (!above) insertion++;
                continue;
            }
            double y = Top(row);
            if (point.Y < y + row.ActualHeight / 2) { marker = y - 2; break; }
            marker = y + row.ActualHeight + 1;
            insertion++;
        }
        if (commit) { MoveSelection(insertion, above); return; }
        DropShift.Y = Math.Clamp(marker, 0, Math.Max(0, ListScroll.ActualHeight - 3));
        DropMarker.Visibility = Visibility.Visible;
    }
}
