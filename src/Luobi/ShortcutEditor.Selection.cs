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
    private Feature? pressedRow, selectionAnchor;
    private ModifierKeys pressModifiers;
    private Point pressPoint, pointer;
    private Point? pendingDrop;
    private bool draggingRows;
    // A sweep only selects. Sorting requires a fresh press on a selected row.
    private sealed record Sweep(DockPanel[] Rows, int Anchor, Feature[] Previous)
    {
        internal int End { get; set; } = Anchor;
    }
    private Sweep? sweep;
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
        row.Background = Brushes.Transparent;
        row.ContextMenu = OptionsFor(feature);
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
        DoneSelecting.Visibility = SelectedCount.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        Reset.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        if (active)
        {
            SelectedCount.Text = count.ToString();
            DoneSelecting.Content = L($"完成 ({count})", $"Done ({count})");
            SymbolButtons.Show(DoneSelecting, "✓");
        }
    }

    internal void ToggleRow(Feature feature)
    {
        if (!VisibleRows.Any(row => Equals(row.Tag, feature))) return;
        StopRecording();
        if (!selectedRows.Add(feature)) selectedRows.Remove(feature);
        selectionAnchor = selectedRows.Count == 0 ? null : feature;
        ShowRowSelection();
    }

    internal void EndSelection()
    {
        CancelGesture();
        selectedRows.Clear();
        selectionAnchor = null;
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
                HeaderOrder = map.HeaderOrder == null || pins.SequenceEqual(Value.Pins) ? map.HeaderOrder :
                    pins.Union(map.HeaderOrder).ToArray(),
                HomeOrder = map.HomeOrder == null || pins.SequenceEqual(Value.Pins) ? map.HomeOrder :
                    pins.Union(map.HomeOrder).ToArray()
            };
        }
        BuildRows();
    }

    private static bool BeyondThreshold(Vector distance) =>
        Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance;

    // A button owns a short click. On a hold or a drag, take capture away
    // from that button even if the pointer later returns to it before release.
    private bool TakeRowCapture() => ListScroll.IsMouseCaptured ||
        ((Mouse.Captured == null || ListScroll.IsMouseCaptureWithin) && ListScroll.CaptureMouse());

    private void EnableRowSelection()
    {
        ListScroll.PreviewMouseLeftButtonDown += (_, e) =>
        {
            var point = e.GetPosition(ListScroll);
            if (point.X > ListScroll.ViewportWidth) return; // native scroll bar
            var row = VisibleRows.FirstOrDefault(r => r.IsMouseOver);
            if (row == null) { EndSelection(); return; }
            PressRow((Feature)row.Tag, point, Keyboard.Modifiers);
            if (selectedRows.Count == 0 && pressModifiers == ModifierKeys.None)
            {
                // Buttons keep ordinary clicks. A drag on the row label can
                // start selecting immediately, before the timer has elapsed.
                if (row.Children.OfType<Button>().Any(b => b.IsMouseOver) ||
                    row.Children.OfType<StackPanel>().Any(p => p.IsMouseOver)) return;
            }
            e.Handled = true;
            if (!TakeRowCapture()) CancelGesture();
        };
        hold.Tick += (_, _) =>
        {
            hold.Stop();
            if (pressedRow == null || Mouse.LeftButton != MouseButtonState.Pressed || !TakeRowCapture())
            {
                CancelGesture();
                return;
            }
            HoldRow();
        };
        ListScroll.PreviewMouseMove += (_, e) =>
        {
            if (pressedRow == null) return;
            var point = e.GetPosition(ListScroll);
            if (e.LeftButton != MouseButtonState.Pressed) { CancelGesture(); return; }
            if (!draggingRows && !BeyondThreshold(point - pressPoint)) return;
            if (!TakeRowCapture()) { CancelGesture(); return; }
            e.Handled = true;
            MoveHeldRows(point);
        };
        autoScroll.Tick += (_, _) =>
        {
            if (!draggingRows || Mouse.LeftButton != MouseButtonState.Pressed) { CancelGesture(); return; }
            var p = Mouse.GetPosition(ListScroll);
            if (p.X < 0 || p.X > ListScroll.ActualWidth) return;
            if (p.Y < 28) ListScroll.ScrollToVerticalOffset(ListScroll.VerticalOffset - 14);
            else if (p.Y > ListScroll.ActualHeight - 28) ListScroll.ScrollToVerticalOffset(ListScroll.VerticalOffset + 14);
            else return;
            if (sweep == null) QueueMarker(p);
        };
        ListScroll.ScrollChanged += (_, _) =>
        {
            if (draggingRows && sweep != null) ExtendSweep(pointer);
        };
        ListScroll.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (pressedRow == null) return;
            var point = e.GetPosition(ListScroll);
            if (!ListScroll.IsMouseCaptured && (!BeyondThreshold(point - pressPoint) || !TakeRowCapture()))
            {
                CancelGesture();
                return;
            }
            e.Handled = true;
            ReleaseRows(point);
        };
        ListScroll.LostMouseCapture += (_, e) =>
        {
            if (e.OriginalSource == ListScroll) CancelGesture();
        };
    }

    internal void PressRow(Feature feature, Point origin, ModifierKeys modifiers = ModifierKeys.None)
    {
        pressPoint = origin;
        pressedRow = feature;
        pressModifiers = modifiers & (ModifierKeys.Shift | ModifierKeys.Control);
        if (selectedRows.Count == 0 && pressModifiers == ModifierKeys.None)
        {
            selectionAnchor = feature;
            hold.Start();
        }
    }

    // Both a range click and a sweep operate on visible rows in display order.
    // Keep the anchor by command, not index, so it survives a group reorder.
    private void SelectRange(Sweep range, int end)
    {
        range.End = end;
        selectedRows.Clear();
        selectedRows.UnionWith(range.Previous);
        for (int i = Math.Min(range.Anchor, end); i <= Math.Max(range.Anchor, end); ++i)
            selectedRows.Add((Feature)range.Rows[i].Tag);
        ShowRowSelection();
    }

    internal void HoldRow()
    {
        hold.Stop();
        if (pressedRow is not { } feature) return;
        var rows = VisibleRows.ToArray();
        int current = Array.FindIndex(rows, row => Equals(row.Tag, feature));
        if (current < 0) { CancelGesture(); return; }
        bool shift = pressModifiers.HasFlag(ModifierKeys.Shift);
        int anchor = shift ? Array.FindIndex(rows,row => Equals(row.Tag,selectionAnchor)) : -1;
        if (anchor < 0) { anchor = current; selectionAnchor = feature; }
        sweep = new Sweep(rows, anchor, shift && !pressModifiers.HasFlag(ModifierKeys.Control) ? [] : selectedRows.ToArray());
        StopRecording();
        SelectRange(sweep,current);
    }

    private void ExtendSweep(Point point)
    {
        if (sweep is not { } range || point.X < 0 || point.X > ListScroll.ActualWidth) return;
        double y = Math.Clamp(point.Y, 0, Math.Max(0, ListScroll.ViewportHeight - 1));
        int end = range.Anchor;
        // Compare the leading edge in the direction of travel. Group labels
        // and gaps are not rows, and rapid motion can skip several events.
        double Top(int i) => range.Rows[i].TranslatePoint(new Point(), ListScroll).Y;
        while (end > 0 && y < Top(end - 1) + range.Rows[end - 1].ActualHeight) --end;
        while (end + 1 < range.Rows.Length && y >= Top(end + 1)) ++end;
        if (end == range.End) return;
        SelectRange(range,end);
    }

    internal void MoveHeldRows(Point point)
    {
        if (pressedRow is not { } feature) return;
        if (sweep == null && (pressModifiers != ModifierKeys.None || !selectedRows.Contains(feature))) HoldRow();
        if (pressedRow == null) return;
        pointer = point;
        draggingRows = true;
        autoScroll.Start();
        if (sweep != null) ExtendSweep(point);
        else QueueMarker(point);
    }

    internal void ReleaseRows(Point point)
    {
        if (pressedRow is not { } feature) return;
        bool drag = draggingRows || BeyondThreshold(point - pressPoint);
        var modifiers = pressModifiers;
        if (sweep == null && (modifiers.HasFlag(ModifierKeys.Shift) ||
            (drag && (modifiers != ModifierKeys.None || !selectedRows.Contains(feature))))) HoldRow();
        bool held = sweep != null;
        if (held && drag) ExtendSweep(point);
        CancelGesture();
        if (held) return;
        if (modifiers.HasFlag(ModifierKeys.Control)) ToggleRow(feature);
        else if (selectedRows.Count != 0)
        {
            if (drag) DropAt(point, true);
            else EndSelection();
        }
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
        pressModifiers = ModifierKeys.None;
        sweep = null;
        draggingRows = false;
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
