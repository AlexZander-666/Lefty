using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace Luobi;

public partial class Desk
{
    // Keep selection transient. Only a completed drop is allowed to change the profile.
    private readonly HashSet<FrameworkElement> selectedIcons = new();
    private FrameworkElement? homeAnchor;
    private const ModifierKeys SelectionKeys = ModifierKeys.Control | ModifierKeys.Shift;
    private readonly DispatcherTimer iconHold = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private bool sweepingIcons;
    private bool transferringCapture;
    private Point lastSweepPoint;
    private Rectangle? selectionBox;
    private Border? groupBadge;

    private void EnableHomeSelection()
    {
        iconHold.Tick += (_, _) =>
        {
            iconHold.Stop();
            if (homePress is not { } press || ghost != null || Mouse.LeftButton != MouseButtonState.Pressed ||
                !press.Bar.IsMouseCaptureWithin) return;
            BeginHomeSelection();
        };
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (homePress != null) CancelHomeReorder();
            if (Header.IsMouseOver || Favorites.IsMouseOver || HomeCanvas.IsMouseOver) return;
            bool dismiss = selectedIcons.Count != 0 && (CornerButtons.IsMouseOver || HomeLogo.IsMouseOver);
            ClearHomeSelection();
            if (dismiss) { e.Handled = true; return; }
            // Only unused space between controls. Never capture the draft or a resize handle.
            if (e.OriginalSource != Body || IsModal || quitting || waiting) return;
            StartSelectionBox(HomeCanvas, e.GetPosition(this));
            e.Handled = true;
        };
        IsVisibleChanged += (_, _) => { if (!IsVisible) CancelHomeReorder(); };
    }

    private void StartSelectionBox(Panel bar, Point origin)
    {
        ClearHomeSelection();
        if (bar.CaptureMouse()) homePress = new(bar, bar, origin);
    }

    internal void BeginHomeSelection()
    {
        iconHold.Stop();
        if (homePress is not { MenuSource: null } press || ghost != null || press.Source == press.Bar ||
            !press.Source.IsEnabled) return;
        // Transfer capture from the button so WPF cannot dispatch its Click on release.
        if (press.Source.IsMouseCaptured)
        {
            // CaptureMouse synchronously replays pointer movement. It is not a new gesture.
            transferringCapture = true;
            try
            {
                if (!press.Bar.CaptureMouse()) { CancelHomeReorder(); return; }
            }
            finally { transferringCapture = false; }
        }
        if (homePress != press) return;
        sweepingIcons = true;
        lastSweepPoint = press.Origin;
        if ((press.Modifiers & ModifierKeys.Shift) != 0)
            SelectWithModifiers(VisualIcons().Select(p => p.Value).ToArray(), press.Source,
                press.Modifiers, ref homeAnchor, selectedIcons.Contains, SetSelected);
        else
        {
            homeAnchor = press.Source;
            SetSelected(press.Source, true);
        }
        press.Bar.Cursor = Cursors.Cross;
        press.Bar.ForceCursor = true;
    }

    private void SetSelected(FrameworkElement item, bool selected)
    {
        if (selected ? selectedIcons.Add(item) : selectedIcons.Remove(item))
            Selector.SetIsSelected(item, selected);
    }

    private void ClearHomeSelection()
    {
        foreach (var item in selectedIcons) Selector.SetIsSelected(item, false);
        selectedIcons.Clear();
        homeAnchor = null;
    }

    // Both surfaces use the order on screen. Repeated Shift clicks keep
    // their original anchor, so reversing direction can shrink the range.
    private static void SelectWithModifiers<T>(T[] order, T target, ModifierKeys keys, ref T? anchor,
        Func<T, bool> selected, Action<T, bool> set) where T : FrameworkElement
    {
        int end = Array.IndexOf(order, target);
        if (end < 0) return;
        if ((keys & ModifierKeys.Shift) == 0)
        {
            set(target, !selected(target));
            anchor = order.Any(selected) ? target : null;
            return;
        }
        int start = anchor == null ? -1 : Array.IndexOf(order, anchor);
        if (start < 0) { anchor = target; start = end; }
        bool append = (keys & ModifierKeys.Control) != 0;
        for (int i = 0; i < order.Length; ++i)
            set(order[i], (append && selected(order[i])) || (i >= Math.Min(start,end) && i <= Math.Max(start,end)));
    }

    // A fast sweep may skip mouse messages between two icons. Clip the actual segment
    // against each visible hit box instead of selecting every icon in its bounding box.
    private static bool SweepHits(Rect box, Point from, Point to)
    {
        if (box.IsEmpty) return false;
        if (box.Contains(to)) return true;
        double enter = 0, exit = 1;
        bool Intersects(double start, double delta, double min, double max)
        {
            if (delta == 0) return start >= min && start <= max;
            double a = (min - start) / delta, b = (max - start) / delta;
            enter = Math.Max(enter, Math.Min(a, b));
            exit = Math.Min(exit, Math.Max(a, b));
            return enter <= exit;
        }
        return Intersects(from.X, to.X - from.X, box.Left, box.Right) &&
            Intersects(from.Y, to.Y - from.Y, box.Top, box.Bottom);
    }

    private bool UpdateHomeSelection(HomePress press, Point point)
    {
        if (press.Source == press.Bar)
        {
            if (selectionBox == null)
            {
                selectionBox = new Rectangle
                {
                    IsHitTestVisible = false, StrokeThickness = 1.5, StrokeDashArray = new() { 3, 2 },
                    RadiusX = 3, RadiusY = 3
                };
                selectionBox.SetResourceReference(Rectangle.StrokeProperty, "Accent");
                HomeCanvas.Children.Add(selectionBox);
            }
            var rect = Rect.Intersect(new Rect(press.Origin, point), BoundsIn(HomeCanvas, this));
            if (rect.IsEmpty) return true;
            var at = TranslatePoint(rect.TopLeft, HomeCanvas);
            Canvas.SetLeft(selectionBox, at.X);
            Canvas.SetTop(selectionBox, at.Y);
            selectionBox.Width = rect.Width;
            selectionBox.Height = rect.Height;
            foreach (var item in homeIcons.Values)
            {
                var center = item.TranslatePoint(new Point(item.ActualWidth / 2, item.ActualHeight / 2), this);
                bool visible = item.IsVisible && item.IsEnabled && BoundsIn(Viewport, this).Contains(center) &&
                    (item.Parent != Favorites || BoundsIn(FavoriteScroll, this).Contains(center));
                SetSelected(item, visible && rect.Contains(center));
            }
            return true;
        }
        if (!sweepingIcons) return false;
        var viewport = BoundsIn(Viewport, this);
        var bottom = Rect.Intersect(viewport, BoundsIn(FavoriteScroll, this));
        foreach (var item in homeIcons.Values)
        {
            if (!item.IsVisible || !item.IsEnabled || selectedIcons.Contains(item)) continue;
            var box = BoundsIn(item, this);
            if (item.Parent != HomeCanvas) box.Intersect(item.Parent == Favorites ? bottom : viewport);
            if (SweepHits(box, lastSweepPoint, point)) SetSelected(item, true);
        }
        lastSweepPoint = point;
        return true;
    }

    private IEnumerable<KeyValuePair<Feature, FrameworkElement>> VisualIcons() => homeIcons
        .Where(p => p.Value.IsVisible && p.Value.IsEnabled)
        .OrderBy(p => p.Value.TranslatePoint(new Point(0, p.Value.ActualHeight / 2), this).Y)
        .ThenBy(p => BoundsIn(p.Value, this).Left);

    private Feature[] MovingIcons(HomePress press)
    {
        if (press.MenuSource is { } menu) return menu;
        if (!selectedIcons.Contains(press.Source))
            return [homeIcons.First(p => p.Value == press.Source).Key];
        // Selection can span two bars and floating icons. Use screen order, never click order.
        return VisualIcons().Where(p => selectedIcons.Contains(p.Value)).Select(p => p.Key).ToArray();
    }

    private void ShowGroupBadge(int size)
    {
        if (size < 2) return;
        var count = new TextBlock { Text = size.ToString(), FontWeight = FontWeights.SemiBold, FontSize = 12 };
        count.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
        groupBadge = new Border
        {
            Child = count, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 2, 6, 2), IsHitTestVisible = false
        };
        groupBadge.SetResourceReference(Border.BackgroundProperty, "Accent");
        HomeCanvas.Children.Add(groupBadge);
        groupBadge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
    }

    private void EndHomeSelectionGesture(bool keepSelection)
    {
        iconHold.Stop();
        sweepingIcons = false;
        if (selectionBox != null) HomeCanvas.Children.Remove(selectionBox);
        if (groupBadge != null) HomeCanvas.Children.Remove(groupBadge);
        selectionBox = null;
        groupBadge = null;
        if (!keepSelection) ClearHomeSelection();
    }
}
