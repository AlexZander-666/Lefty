using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    // The shell has a 14 DIP shadow on each side. Sizes kept here include it.
    private const double Shadow = 28;
    private const double MinDraftHeight = 48;
    private ShapeLayout? baseShape;
    private Size? manualSize;
    private bool sizingQueued, clayDirty;
    private double? layoutHeightLimit;
    private bool checkingOverflow;
    private sealed record ResizeDrag(string Edges, Point Start, Rect Window, Size? Previous, DpiScale Dpi);
    private ResizeDrag? resizeDrag;
    private Vector? pendingResize;
    private double? headerHintWidth;
    private readonly Border cornerSpace = new();
    private readonly List<(Button Button, double Width)> headerHints = new();
    private readonly List<(Button Button, double Width)> bottomHints = new();
    private double bottomIconsWidth;

    private void FitHeaderHints(double available)
    {
        DockPanel.SetDock(cornerSpace, Dock.Right);
        if (headerHintWidth == null)
        {
            // Measure the full labels again, including those hidden at the previous width.
            foreach (UIElement child in Header.Children)
                if (child is Button button && button.Resources.Contains(FeatureIcons.ShortcutVisibility))
                    button.Resources[FeatureIcons.ShortcutVisibility] = Visibility.Visible;
            MeasureCorner();
            Header.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            headerHints.Clear();
            double width = Header.DesiredSize.Width;
            foreach (UIElement child in Header.Children)
            {
                if (child is not Button button || button.Visibility != Visibility.Visible ||
                    !button.Resources.Contains(FeatureIcons.ShortcutVisibility)) continue;
                // The vector icon, padding and border take 36 DIPs before the label.
                double extra = Math.Max(0, button.DesiredSize.Width - 36 - button.Margin.Left - button.Margin.Right);
                headerHints.Add((button, extra));
                width -= extra;
            }
            headerHintWidth = width;
            bottomHints.Clear();
            bottomIconsWidth = 0;
            foreach (UIElement item in Favorites.Children)
            {
                var button = item as Button;
                bool hinted = button?.Resources.Contains(FeatureIcons.ShortcutVisibility) == true;
                if (hinted) button!.Resources[FeatureIcons.ShortcutVisibility] = Visibility.Visible;
                item.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double extra = hinted ? Math.Max(0, item.DesiredSize.Width - 36 - button!.Margin.Left - button.Margin.Right) : 0;
                if (hinted) bottomHints.Add((button!, extra));
                bottomIconsWidth += item.DesiredSize.Width - extra;
            }
        }
        double remaining = available - headerHintWidth.Value - 12;
        foreach (var (button, width) in headerHints)
        {
            var state = width <= remaining ? Visibility.Visible : Visibility.Collapsed;
            if (state == Visibility.Visible) remaining -= width;
            if (!Equals(button.Resources[FeatureIcons.ShortcutVisibility], state))
                button.Resources[FeatureIcons.ShortcutVisibility] = state;
        }
        // Keep the common single-modifier hints inline. Longer ones can use
        // the tooltip when needed; adding more tools still wraps normally.
        double spare = available - bottomIconsWidth - 10;
        foreach (var (button, width) in bottomHints)
            if (width <= 52) spare -= width;
        foreach (var (button, width) in bottomHints)
        {
            bool show = width <= 52 || width <= spare;
            if (show && width > 52) spare -= width;
            var visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!Equals(button.Resources[FeatureIcons.ShortcutVisibility], visibility))
                button.Resources[FeatureIcons.ShortcutVisibility] = visibility;
        }
        MeasureCorner();
    }

    private void MeasureCorner()
    {
        CornerButtons.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        cornerSpace.Width = Math.Max(0, CornerButtons.DesiredSize.Width - CornerButtons.Margin.Right);
        cornerSpace.Height = Math.Max(0, CornerButtons.DesiredSize.Height - CornerButtons.Margin.Top);
    }

    // Coalesce text changes, toolbar rebuilds and drawer measurements. Don't
    // reapply the palette, reset the IME or rebuild clay geometry per keystroke.
    private void FitEditor()
    {
        if (sizingQueued || quitting || hwnd == 0 || resizeDrag != null) return;
        sizingQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            sizingQueued = false;
            if (!quitting && IsVisible && resizeDrag == null) SizeWorkspace(ShapeLayout.WorkArea(this));
        }));
    }

    internal void ConstrainLayout(double available)
    {
        var area = ShapeLayout.WorkArea(this);
        SizeWorkspace(new Size(area.Width, Math.Min(area.Height, available)));
    }

    private double ChromeHeight(double width, bool excludeToolbar = false)
    {
        var margin = Body.Margin;
        // A fractional width from a physical resize must not promise an
        // extra fraction of a pixel to the last icon in either toolbar.
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var limit = new Size(Math.Max(1, Math.Floor(width * dpi) / dpi - margin.Left - margin.Right), double.PositiveInfinity);
        FitHeaderHints(limit.Width);
        if (manualSize != null)
        {
            // Hint visibility and a changed inner scroll limit can invalidate
            // their parents only after this synchronous measurement.
            Header.InvalidateMeasure();
            Favorites.InvalidateMeasure();
            FavoriteScroll.InvalidateMeasure();
            DefaultBar.InvalidateMeasure();
        }
        double height = margin.Top + margin.Bottom + DraftBox.Margin.Top + DraftBox.Margin.Bottom;
        foreach (UIElement element in Body.Children)
        {
            if (element == DraftBox || element.Visibility == Visibility.Collapsed || (excludeToolbar && element == DefaultBar)) continue;
            element.Measure(limit);
            height += element.DesiredSize.Height;
        }
        return Math.Ceiling(height) + 2;
    }

    private void VerifyToolbarFit(object sender, ScrollChangedEventArgs e)
    {
        // ScrollViewer reports its final extent after WPF finishes arranging
        // wrapped rows. A one-pixel overflow can add a scrollbar, narrowing
        // the body by another full icon slot. Ignore inner editor scrolls.
        if (e.OriginalSource != Viewport || checkingOverflow || Viewport.ScrollableHeight <= 0 ||
            quitting || baseShape != null || manualSize == null) return;
        checkingOverflow = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            checkingOverflow = false;
            if (quitting || !IsVisible || manualSize == null || baseShape != null ||
                layoutHeightLimit is not { } limit || Viewport.ScrollableHeight <= 0) return;
            double missing = Math.Ceiling(Viewport.ScrollableHeight);
            double spare = Math.Min(missing, Math.Max(0, DraftBox.Height - MinDraftHeight));
            if (spare > 0) DraftBox.Height -= spare;
            double grow = Math.Min(missing - spare, limit - Viewport.MaxHeight);
            if (grow <= 0) return; // At the monitor limit the outer viewport must remain scrollable.
            Viewport.MaxHeight += grow;
            Height = Viewport.MaxHeight + Shadow;
            if (resizeDrag is { } drag && drag.Edges.Contains('T')) Top = drag.Window.Bottom - Height;
        }));
    }

    private double TextHeight(double width, double limit)
    {
        var margin = Body.Margin;
        double lineWidth = width - margin.Left - margin.Right - DraftBox.Margin.Left - DraftBox.Margin.Right;
        Editor.Measure(new Size(Math.Max(1, lineWidth), Math.Max(32, limit)));
        return Math.Ceiling(Editor.DesiredSize.Height) + 2;
    }

    private void SizeWorkspace(Size area)
    {
        double maxWidth = Math.Floor(Math.Min(area.Width, MaxWidth)) - Shadow;
        double maxHeight = Math.Floor(Math.Min(area.Height, MaxHeight)) - Shadow;
        if (!double.IsFinite(maxWidth) || !double.IsFinite(maxHeight) || maxWidth < 1 || maxHeight < 1) return;
        if (layoutHeightLimit == null) Viewport.ScrollChanged += VerifyToolbarFit;
        layoutHeightLimit = maxHeight;
        void SetResultHeight(double height)
        {
            if (Math.Abs(ResultScroll.MaxHeight - height) < .01) return;
            ResultScroll.MaxHeight = height;
            // ChromeHeight measures the drawer synchronously, before WPF's
            // deferred propagation of a changed child constraint.
            ((Panel)ResultScroll.Parent).InvalidateMeasure();
            Drawer.InvalidateMeasure();
        }
        SetResultHeight(SelectionActions.IsVisible
            ? Math.Clamp(maxHeight * .34, 74, 296)
            : Math.Clamp(maxHeight * .26, 58, 176));
        // Let several rows wrap before scrolling only the toolbar on very
        // small monitors. Normally it has no scroll bar at all.
        FavoriteScroll.MaxHeight = Math.Max(36, Math.Floor(maxHeight * .36 / 36) * 36);
        // Keep the stock shortcuts on one row. Long custom chords wrap without
        // making the workspace arbitrarily wide or overriding a manual size.
        if (headerHintWidth == null) FitHeaderHints(Math.Min(maxWidth, 580) - Body.Margin.Left - Body.Margin.Right);
        double preferred = 48 + bottomIconsWidth;
        foreach (var (_, width) in bottomHints) preferred += width;
        preferred = Math.Min(580, Math.Ceiling(preferred));
        double w, h, overhead;
        ShapeLayout? shape = null;
        if (baseShape is { } basis)
        {
            double maxScale = Math.Min(maxWidth / basis.Width, maxHeight / basis.Height);
            double minScale = Math.Min(maxScale, Math.Max(320 / basis.Content.Width, 148 / basis.Content.Height));
            double scale;
            if (manualSize is { } chosen)
                scale = Math.Clamp((chosen.Width - Shadow) / basis.Width, minScale, maxScale);
            else
            {
                // Start each pass at the same natural size, so wrapping cannot
                // make the window alternate between two different sizes.
                double desired = appearance.ClayActive ? 1 + Math.Max(0, ClayLayout.Actions(Shortcuts).Length - 8) * .025
                    : preferred / basis.Content.Width;
                scale = Math.Min(maxScale, Math.Max(1, desired));
                double need = ChromeHeight(basis.Content.Width * scale, appearance.ClayActive) +
                    TextHeight(basis.Content.Width * scale, maxHeight);
                scale = Math.Min(maxScale, Math.Max(scale, need / basis.Content.Height));
            }
            var safe = basis.Content;
            safe.Scale(scale, scale);
            w = Math.Floor(basis.Width * scale);
            h = Math.Floor(basis.Height * scale);
            shape = new ShapeLayout(w, h, safe);
            UpdateShell(shape);
            overhead = ChromeHeight(safe.Width);
            if (overhead + 32 > safe.Height)
            {
                double rows = Math.Max(36, DefaultBar.DesiredSize.Height - (overhead + 34 - safe.Height));
                FavoriteScroll.MaxHeight = Math.Floor(rows);
                overhead = ChromeHeight(safe.Width);
            }
        }
        else
        {
            UpdateShell(null);
            w = manualSize is { } size ? Math.Max(328, size.Width - Shadow) : Math.Max(492, preferred);
            w = Math.Min(maxWidth, w);
            if (manualSize is { } chosen)
            {
                overhead = ChromeHeight(w);
                // Start from the automatic OCR limit on every pass, so a drag
                // back down can shrink the result as well as grow it. Only use
                // spare space after the draft, controls and toolbar rows fit.
                if (SelectionActions.IsVisible && ResultScroll.DesiredSize.Height >= ResultScroll.MaxHeight)
                {
                    double draft = Math.Clamp(TextHeight(w, maxHeight), MinDraftHeight, Math.Max(MinDraftHeight, maxHeight * .8 - overhead));
                    double spare = Math.Min(maxHeight, chosen.Height - Shadow) - overhead - draft;
                    if (spare >= 1)
                    {
                        SetResultHeight(ResultScroll.MaxHeight + Math.Floor(spare));
                        overhead = ChromeHeight(w);
                    }
                }
                h = Math.Max(overhead + MinDraftHeight, chosen.Height - Shadow);
            }
            else
            {
                double wide = Math.Min(maxWidth, 700);
                // Keep a long draft at its current wrapping width. Once it fits,
                // recheck the original threshold so shrinking behaves as before.
                double? wideHeight = w < wide && Width == wide + Shadow ? TextHeight(wide, maxHeight) : null;
                double text = wideHeight is > 340 ? wideHeight.Value : TextHeight(w, maxHeight);
                if (text > 340 && w < wide)
                {
                    w = wide;
                    text = wideHeight ?? TextHeight(wide, maxHeight);
                }
                overhead = ChromeHeight(w);
                h = overhead + Math.Clamp(text, MinDraftHeight, Math.Max(MinDraftHeight, maxHeight * .8 - overhead));
            }
            h = Math.Min(Math.Ceiling(h), maxHeight);
        }

        var content = shape?.Content ?? new Rect(0, 0, w, h);
        Viewport.MaxHeight = content.Height;
        Viewport.Margin = SizeHandles.Margin = new Thickness(content.X, content.Y,
            Math.Max(0, w - content.Right), Math.Max(0, h - content.Bottom));
        DraftBox.Height = Math.Max(32, Math.Floor(content.Height - overhead));
        Width = w + Shadow;
        Height = h + Shadow;
        if (Viewport.ScrollableHeight < 1 && Viewport.VerticalOffset > 0) Viewport.ScrollToTop();
    }

    private void UpdateShell(ShapeLayout? shape)
    {
        if (clayDirty || activeShape != shape)
        {
            clayDirty = false;
            Shell.Clip = OutlineEdge.Data = shape == null ? null :
                Silhouette.GeometryFor(appearance.Outline, shape.Value.Width, shape.Value.Height);
            RenderClay(shape);
        }
    }

    private void ResizeStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is not Thumb { Tag: string edges } || !Native.GetCursorPos(out var p)) return;
        resizeDrag = new(edges, new Point(p.X, p.Y), new Rect(Left, Top, ActualWidth, ActualHeight),
            manualSize, VisualTreeHelper.GetDpi(this));
        e.Handled = true;
    }

    private void ResizeMoved(object sender, DragDeltaEventArgs e)
    {
        if (resizeDrag is not { } drag || !Native.GetCursorPos(out var p)) return;
        var delta = new Vector((p.X - drag.Start.X) / drag.Dpi.DpiScaleX, (p.Y - drag.Start.Y) / drag.Dpi.DpiScaleY);
        QueueResize(delta);
        e.Handled = true;
    }

    internal void QueueResize(Vector delta)
    {
        if (resizeDrag == null) return;
        if (pendingResize == null) CompositionTarget.Rendering += FlushResize;
        pendingResize = delta;
    }

    private void FlushResize(object? sender, EventArgs e)
    {
        if (pendingResize is not { } delta) return;
        CompositionTarget.Rendering -= FlushResize;
        pendingResize = null;
        if (resizeDrag is { } drag && !quitting && IsVisible)
            ResizeFrom(drag.Window, drag.Edges, delta);
    }

    internal void ResizeFrom(Rect origin, string edges, Vector delta)
    {
        var area = ShapeLayout.WorkArea(this);
        bool left = edges.Contains('L'), top = edges.Contains('T');
        double dw = left ? -delta.X : edges.Contains('R') ? delta.X : 0;
        double dh = top ? -delta.Y : edges.Contains('B') ? delta.Y : 0;
        if (baseShape is { } shape)
        {
            // The grip follows the bottom-right of the safe area, which can
            // be well inside a concave outline. Project the drag onto its ray.
            var ray = new Vector(shape.Content.Right, shape.Content.Bottom);
            double scale = (origin.Width - Shadow) / shape.Width + delta * ray / ray.LengthSquared;
            dw = shape.Width * scale + Shadow - origin.Width;
        }
        // A wider layout should release height temporarily required by wrapping.
        // Only dragging a vertical edge changes the requested height.
        double requestedHeight = top || edges.Contains('B') ? origin.Height + dh : manualSize?.Height ?? origin.Height;
        manualSize = new Size(Math.Clamp(origin.Width + dw, 1, area.Width),
            Math.Clamp(requestedHeight, 1, area.Height));
        SizeWorkspace(area);
        if (left) Left = origin.Right - Width;
        if (top) Top = origin.Bottom - Height;
    }

    private void ResizeFinished(object sender, DragCompletedEventArgs e)
    {
        if (resizeDrag is not { } drag) return;
        if (e.Canceled) resizeDrag = null;
        FlushResize(null, EventArgs.Empty);
        resizeDrag = null;
        if (e.Canceled)
        {
            manualSize = drag.Previous;
            Left = drag.Window.Left;
            Top = drag.Window.Top;
            SizeWorkspace(ShapeLayout.WorkArea(this));
        }
        else FitEditor();
        KeepOnScreen();
        e.Handled = true;
    }

    private void ResetSize(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        e.Handled = true;
        AutoSize();
    }

    internal void AutoSize()
    {
        manualSize = null;
        SizeWorkspace(ShapeLayout.WorkArea(this));
        KeepOnScreen();
    }
}
