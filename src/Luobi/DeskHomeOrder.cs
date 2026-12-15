using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    private sealed record HomePress(Panel Bar, Button Source, Point Origin);
    private readonly Dictionary<Feature, Button> headerButtons = new();
    private readonly DispatcherTimer homeHold = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private HomePress? homePress;
    private Button? homeTarget;
    private bool reordering;
    internal event Action<KeyMap>? HomeOrderChanged;

    private void EnableHomeReorder()
    {
        headerButtons.Add(Feature.FileSearch, FindFilesButton);
        headerButtons.Add(Feature.Appearance, Customize);
        headerButtons.Add(Feature.Pin, Pin);
        headerButtons.Add(Feature.Translate, TranslateButton);
        homeHold.Tick += (_, _) =>
        {
            if (homePress is { } press && press.Bar.IsMouseCaptureWithin &&
                Mouse.LeftButton == MouseButtonState.Pressed) BeginHomeReorder();
            else CancelHomeReorder();
        };
        Deactivated += (_, _) => CancelHomeReorder();
        foreach (Panel bar in new Panel[] { Header, Favorites })
        {
            bar.PreviewMouseLeftButtonDown += (_, e) =>
            {
                PressHomeIcon(bar, e.GetPosition(this));
                // Disabled tools such as Drag text with an empty draft cannot capture on their own.
                if (homePress is { Source.IsEnabled: false }) e.Handled = bar.CaptureMouse();
            };
            bar.PreviewMouseMove += (_, e) =>
            {
                if (homePress == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) CancelHomeReorder();
                else e.Handled = MoveHomeIcon(e.GetPosition(this));
            };
            bar.PreviewMouseLeftButtonUp += (_, e) => e.Handled = ReleaseHomeIcon(e.GetPosition(this));
            bar.LostMouseCapture += (_, _) => CancelHomeReorder();
        }
    }

    private static void ApplyHomeOrder(Panel bar, Dictionary<Feature, Button> icons, Feature[]? order)
    {
        // Ignore stale entries, append new commands and leave window controls outside the group.
        if (icons.Count == 0) return;
        int slot = icons.Values.Min(bar.Children.IndexOf);
        foreach (var feature in (order ?? []).Intersect(icons.Keys).Union(icons.Keys))
        {
            var button = icons[feature];
            if (bar.Children[slot] != button)
            {
                bar.Children.Remove(button);
                bar.Children.Insert(slot, button);
            }
            slot++;
        }
    }

    private Dictionary<Feature, Button> IconsIn(Panel bar) => bar == Header ? headerButtons : pinnedButtons;

    private Button? IconAt(Panel bar, Point point, Button? exclude = null)
    {
        bool ContainsPoint(UIElement element) =>
            new Rect(element.TranslatePoint(new Point(), this), element.RenderSize).Contains(point);
        if (bar == Favorites && !ContainsPoint(FavoriteScroll)) return null;
        return IconsIn(bar).Values.FirstOrDefault(button =>
            button != exclude && button.IsVisible && ContainsPoint(button));
    }

    internal void PressHomeIcon(Panel bar, Point point)
    {
        if (IsModal || quitting || waiting || IconAt(bar, point) is not { } icon) return;
        homePress = new(bar, icon, point);
        homeHold.Start();
    }

    internal void BeginHomeReorder()
    {
        homeHold.Stop();
        if (homePress is not { } press) return;
        reordering = true;
        press.Source.Opacity = .65;
        press.Source.RenderTransform = new TranslateTransform();
        Panel.SetZIndex(press.Source, 1);
        press.Source.SetResourceReference(BorderBrushProperty, "Accent");
        press.Bar.Cursor = Cursors.SizeAll;
        press.Bar.ForceCursor = true;
    }

    internal bool MoveHomeIcon(Point point)
    {
        if (homePress is not { } press) return false;
        Vector distance = point - press.Origin;
        if (!reordering)
        {
            // Early motion belongs to the button, including the normal text drag gesture.
            if (Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance)
                CancelHomeReorder(keepButtonCapture: true);
            return false;
        }
        var transform = (TranslateTransform)press.Source.RenderTransform;
        transform.X = distance.X;
        transform.Y = distance.Y;
        var next = IconAt(press.Bar, point, press.Source);
        if (homeTarget == next) return true;
        homeTarget?.ClearValue(BorderBrushProperty);
        homeTarget = next;
        homeTarget?.SetResourceReference(BorderBrushProperty, "Accent");
        return true;
    }

    private bool CancelHomeReorder(bool keepButtonCapture = false)
    {
        homeHold.Stop();
        if (homePress is not { } press) return false;
        homePress = null;
        if (reordering)
        {
            reordering = false;
            homeTarget?.ClearValue(BorderBrushProperty);
            homeTarget = null;
            press.Source.ClearValue(RenderTransformProperty);
            press.Source.ClearValue(Panel.ZIndexProperty);
            press.Source.ClearValue(OpacityProperty);
            press.Source.ClearValue(BorderBrushProperty);
            press.Bar.ClearValue(CursorProperty);
            press.Bar.ClearValue(ForceCursorProperty);
        }
        if (!keepButtonCapture && press.Source.IsMouseCaptured) press.Source.ReleaseMouseCapture();
        if (press.Bar.IsMouseCaptured) press.Bar.ReleaseMouseCapture();
        if (!keepButtonCapture && IsActive && press.Bar.IsKeyboardFocusWithin && !IsModal) Editor.Focus();
        return true;
    }

    internal bool ReleaseHomeIcon(Point point)
    {
        if (homePress is not { } press) return false;
        if (!reordering)
        {
            CancelHomeReorder(keepButtonCapture: true);
            return false;
        }
        var target = IconAt(press.Bar, point, press.Source);
        CancelHomeReorder();
        if (target == null) return true;
        var icons = IconsIn(press.Bar);
        bool header = press.Bar == Header;
        var previous = header ? Shortcuts.HeaderOrder : Shortcuts.HomeOrder;
        var ordered = icons.Where(pair => pair.Value.IsVisible)
            .OrderBy(pair => press.Bar.Children.IndexOf(pair.Value)).ToList();
        int destination = ordered.FindIndex(pair => pair.Value == target);
        int start = ordered.FindIndex(pair => pair.Value == press.Source);
        if (destination < 0 || start < 0) return true;
        var source = ordered[start];
        ordered.RemoveAt(start);
        ordered.Insert(destination, source);
        // Keep positions for hidden tools when editing the reduced toolbar.
        var order = (previous ?? []).Union(icons.Keys).ToArray();
        int index = 0;
        for (int i = 0; i < order.Length; ++i)
            if (icons.TryGetValue(order[i], out var button) && button.IsVisible)
                order[i] = ordered[index++].Key;
        ApplyHomeOrder(press.Bar, icons, order);
        // This changes only display order. Do not close drawers or re-register hotkeys.
        shortcuts = renderedMap = header ? Shortcuts with { HeaderOrder = order } : Shortcuts with { HomeOrder = order };
        HomeOrderChanged?.Invoke(shortcuts);
        Editor.Focus();
        return true;
    }
}
