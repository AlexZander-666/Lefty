using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

public partial class Desk
{
    private sealed record HomePress(Panel Bar, FrameworkElement Source, Point Origin, Feature? MenuSource = null);
    private readonly Dictionary<Feature, FrameworkElement> homeIcons = new();
    private HomePress? homePress;
    private System.Windows.Shapes.Rectangle? ghost;
    internal event Action<KeyMap>? HomeOrderChanged;
    internal event Action? AvatarRequested;
    internal event Action? RestoreTrayRequested;
    internal event Action? QuitRequested;

    private void EnableHomeReorder()
    {
        HomeLogo.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || IsModal || quitting) return;
            e.Handled = true;
            DragMove();
            RefitToMonitor();
        };
        Deactivated += (_, _) => CancelHomeReorder();
        foreach (Panel bar in new Panel[] { Header, Favorites, HomeCanvas })
        {
            bar.PreviewMouseLeftButtonDown += (_, e) =>
            {
                PressHomeIcon(bar, e.GetPosition(this));
                if (homePress is { Source.IsEnabled: false })
                    e.Handled = bar.CaptureMouse();
            };
            bar.PreviewMouseMove += (_, e) =>
            {
                if (homePress == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) CancelHomeReorder();
                else e.Handled = MoveHomeIcon(e.GetPosition(this));
            };
            bar.PreviewMouseLeftButtonUp += (_, e) => e.Handled = ReleaseHomeIcon(e.GetPosition(this));
            bar.LostMouseCapture += (_, _) =>
            {
                if (homePress?.Bar == bar && !bar.IsMouseCaptureWithin) CancelHomeReorder();
            };
        }
        HomeLogo.MouseRightButtonUp += (_, e) =>
        {
            if (IsModal || quitting || waiting) return;
            HomeMenu().IsOpen = true;
            e.Handled = true;
        };
        HomeCanvas.LayoutUpdated += (_, _) => ArrangeFreeIcons();
    }

    internal ContextMenu HomeMenu()
    {
        var menu = new ContextMenu { PlacementTarget = HomeLogo };
        void Add(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        if (Shortcuts.Enabled(Feature.Avatar)) Add(Label(Feature.Avatar), () => AvatarRequested?.Invoke());
        Add(appearance.English ? "Reset icon layout" : "恢复图标布局", ResetHomeIcons);
        Add(appearance.English ? "Restore tray icon" : "恢复托盘图标", () => RestoreTrayRequested?.Invoke());
        menu.Items.Add(new Separator());
        Add(appearance.English ? "Quit and clear drafts" : "退出并清除记录", () => QuitRequested?.Invoke());
        return menu;
    }

    internal void ResetHomeIcons()
    {
        CancelHomeReorder();
        ApplyPlacement(Shortcuts.ResetLayout());
    }

    private IEnumerable<(string Id, FrameworkElement Item)> HomeItems()
    {
        foreach (var pair in homeIcons)
            yield return (pair.Key.ToString(), pair.Value);
    }

    private static Rect BoundsIn(FrameworkElement item, UIElement root) =>
        new(item.TranslatePoint(new Point(), root), item.RenderSize);

    private FrameworkElement? IconAt(Panel bar, Point point, FrameworkElement? exclude = null)
    {
        if (bar == Favorites && !BoundsIn(FavoriteScroll, this).Contains(point)) return null;
        return HomeItems().Select(x => x.Item).FirstOrDefault(item =>
            item.Parent == bar && item != exclude && item.IsVisible && BoundsIn(item, this).Contains(point));
    }

    internal void PressHomeIcon(Panel bar, Point point)
    {
        if (IsModal || quitting || waiting || IconAt(bar, point) is not { } icon) return;
        homePress = new(bar, icon, point);
    }

    internal void BeginHomeReorder()
    {
        if (homePress is not { } press || ghost != null) return;
        var source = press.Source;
        ghost = new System.Windows.Shapes.Rectangle
        {
            Width = source.ActualWidth, Height = source.ActualHeight, IsHitTestVisible = false,
            Fill = new VisualBrush(source), Opacity = .85, RadiusX = 8, RadiusY = 8
        };
        ghost.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
        HomeCanvas.Children.Add(ghost);
        press.Bar.Cursor = Cursors.SizeAll;
        press.Bar.ForceCursor = true;
        MoveHomeIcon(press.Origin);
    }

    internal void BeginMenuDrag(Feature feature, Point windowPoint)
    {
        if (IsModal || quitting || waiting || !MenuFeatures().Contains(feature)) return;
        CancelHomeReorder();
        if (!HomeCanvas.CaptureMouse() || !HomeCanvas.IsMouseCaptured) return;
        homePress = new(HomeCanvas, More, windowPoint, feature);
        ghost = new System.Windows.Shapes.Rectangle
        {
            Width = 22, Height = 22, IsHitTestVisible = false, Opacity = .9,
            Fill = new DrawingBrush(new GeometryDrawing(null, new Pen((Brush)Resources["Ink"], 2),
                FeatureIcons.For(feature))) { Stretch = Stretch.Uniform }
        };
        HomeCanvas.Children.Add(ghost);
        HomeCanvas.Cursor = Cursors.SizeAll;
        HomeCanvas.ForceCursor = true;
        MoveHomeIcon(windowPoint);
    }

    internal bool MoveHomeIcon(Point point)
    {
        if (homePress is not { } press) return false;
        Vector distance = point - press.Origin;
        if (ghost == null && (Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance)) BeginHomeReorder();
        if (ghost == null) return false;
        var location = press.MenuSource == null ? press.Source.TranslatePoint(new Point(), HomeCanvas) + distance
            : TranslatePoint(point, HomeCanvas) - new Vector(11, 11);
        if (press.MenuSource == null && BoundsIn(More, this).Contains(point))
            More.SetResourceReference(BorderBrushProperty, "Accent");
        else More.ClearValue(BorderBrushProperty);
        Canvas.SetLeft(ghost, location.X);
        Canvas.SetTop(ghost, location.Y);
        return true;
    }

    private bool CancelHomeReorder(bool keepButtonCapture = false)
    {
        if (homePress is not { } press) return false;
        homePress = null;
        if (ghost != null)
        {
            More.ClearValue(BorderBrushProperty);
            HomeCanvas.Children.Remove(ghost);
            ghost = null;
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
        if (ghost == null)
        {
            CancelHomeReorder(keepButtonCapture: true);
            return false;
        }
        CancelHomeReorder();
        if (!BoundsIn(HomeCanvas, this).Contains(point)) return true;
        var feature = press.MenuSource ?? homeIcons.First(pair => pair.Value == press.Source).Key;
        if (BoundsIn(More, this).Contains(point))
        {
            if (press.MenuSource == null) StoreInMore(feature);
            return true;
        }
        if (BoundsIn(CornerButtons, this).Contains(point)) return true;
        if (BoundsIn(DraftBox, this).Contains(point))
        {
            MoveToBar(feature, NearestHeader(TranslatePoint(point, HomeCanvas).Y), null, press.MenuSource != null);
            return true;
        }
        var target = IconAt(HomeCanvas, point, press.Source) ?? IconAt(Header, point, press.Source)
            ?? IconAt(Favorites, point, press.Source);
        if (target?.Parent == HomeCanvas && press.MenuSource == null)
        {
            PlaceIcon(press, point, target);
            return true;
        }
        // The bottom strip remains a drop target even when it has no children.
        var local = TranslatePoint(point, HomeCanvas);
        bool top = target?.Parent == Header || BoundsIn(Header, this).Contains(point) || local.Y <= 16;
        bool bottom = target?.Parent == Favorites || BoundsIn(FavoriteScroll, this).Contains(point) ||
            local.Y >= HomeCanvas.ActualHeight - 20;
        if (top || bottom)
        {
            Feature? before = target == null ? null : homeIcons.First(pair => pair.Value == target).Key;
            MoveToBar(feature, top, before, press.MenuSource != null);
        }
        else if (press.MenuSource != null)
        {
            var positions = new Dictionary<string, IconPosition>(Shortcuts.IconPositions ?? []);
            positions[feature.ToString()] = new(local.X / HomeCanvas.ActualWidth, local.Y / HomeCanvas.ActualHeight);
            ApplyPlacement(BringOut(feature) with { IconPositions = positions });
        }
        else PlaceIcon(press, point, null);
        return true;
    }

    private Feature CaptureIcon => Shortcuts.Enabled(Feature.Scan) ? Feature.Scan :
        Shortcuts.Enabled(Feature.Scroll) ? Feature.Scroll : Feature.Record;

    private bool HomeEnabled(Feature f) => f switch
    {
        Feature.More or Feature.ImageTools or Feature.Desk or Feature.Save or Feature.CopyNote => false,
        Feature.StartTyping or Feature.Simulate => Shortcuts.Enabled(Feature.StartTyping) && Shortcuts.Enabled(Feature.Simulate),
        Feature.Scan or Feature.Scroll or Feature.Record => Shortcuts.Enabled(f) && f == CaptureIcon,
        _ => !Features.IsCapture(f) && Shortcuts.Enabled(f)
    };

    private bool InMenu(Feature f) => Shortcuts.InMore?.Contains(f) == true;
    private bool TakenOut(Feature f) => Shortcuts.FromMore?.Contains(f) == true;
    private static bool DefaultHeader(Feature f) => f is Feature.FileSearch or Feature.Appearance
        or Feature.Pin or Feature.Translate or Feature.StartTyping;
    private bool InHeader(Feature f) => Shortcuts.InHeader?.GetValueOrDefault(f, DefaultHeader(f)) ?? DefaultHeader(f);

    private IEnumerable<Feature> MenuFeatures() =>
        MoreTools.Where(f => !TakenOut(f)).Union(Shortcuts.InMore ?? [])
            .Where(f => !homeIcons.ContainsKey(f) && Enum.IsDefined(f) && HomeEnabled(f));

    private void PopulateBar(Panel bar, bool top)
    {
        var order = top ? Shortcuts.HeaderOrder : Shortcuts.HomeOrder;
        foreach (var f in (order ?? []).Union(homeIcons.Keys))
        {
            if (InHeader(f) != top || !homeIcons.TryGetValue(f, out var item)) continue;
            bar.Children.Add(item);
            if (!top && item is Button button) pinnedButtons.Add(f, button);
        }
    }

    private void ApplyPlacement(KeyMap map, bool focus = true)
    {
        // Layout is independent of command availability. Keep the editor, its selection
        // and any open capture intact while rebuilding only the toolbar controls.
        shortcuts = map;
        UpdateShortcutHints();
        HomeOrderChanged?.Invoke(map);
        FitEditor();
        if (focus) Editor.Focus();
    }

    private KeyMap BringOut(Feature f) => Shortcuts with
    {
        InMore = Shortcuts.InMore?.Where(x => x != f).ToArray(),
        FromMore = MoreTools.Contains(f) ? (Shortcuts.FromMore ?? []).Union([f]).ToArray() : Shortcuts.FromMore
    };

    private void StoreInMore(Feature f)
    {
        var positions = new Dictionary<string, IconPosition>(Shortcuts.IconPositions ?? []);
        positions.Remove(f.ToString());
        ApplyPlacement(Shortcuts with
        {
            InMore = (Shortcuts.InMore ?? []).Union([f]).ToArray(),
            FromMore = Shortcuts.FromMore?.Where(x => x != f).ToArray(),
            IconPositions = positions.Count == 0 ? null : positions
        });
    }

    private void MoveToBar(Feature f, bool top, Feature? target, bool draggingMenuItem = false)
    {
        var map = draggingMenuItem || InMenu(f) ? BringOut(f) : Shortcuts;
        var positions = new Dictionary<string, IconPosition>(map.IconPositions ?? []);
        positions.Remove(f.ToString());
        var placement = new Dictionary<Feature, bool>(map.InHeader ?? []) { [f] = top };
        var saved = top ? map.HeaderOrder : map.HomeOrder;
        var order = (saved ?? []).Union(homeIcons.Keys.Where(k => InHeader(k) == top)).ToList();
        var visible = order.Where(k => homeIcons.ContainsKey(k) && InHeader(k) == top).ToList();
        int index = target is { } at ? visible.IndexOf(at) : visible.Count;
        visible.Remove(f);
        visible.Insert(index < 0 ? visible.Count : Math.Min(index, visible.Count), f);
        if (!order.Contains(f)) order.Add(f);
        int next = 0;
        for (int i = 0; i < order.Count; i++)
            if (order[i] == f || (homeIcons.ContainsKey(order[i]) && InHeader(order[i]) == top))
                order[i] = visible[next++];
        var updated = map with { InHeader = placement, IconPositions = positions.Count == 0 ? null : positions };
        ApplyPlacement(top ? updated with { HeaderOrder = order.ToArray() } : updated with { HomeOrder = order.ToArray() });
    }

    // Keep the original slots so moving one icon cannot resize the editor or shift its neighbours.
    private sealed record FloatSlot(Panel Bar, Border Spacer, FrameworkElement Item, IconPosition Position);
    private readonly List<FloatSlot> floating = new();

    private Size arrangedSize;
    private Rect[]? arrangedObstacles;

    private void ReturnHomeIcons()
    {
        arrangedObstacles = null;
        foreach (var slot in floating)
        {
            var children = slot.Bar.Children;
            int i = children.IndexOf(slot.Spacer);
            HomeCanvas.Children.Remove(slot.Item);
            slot.Item.ClearValue(Canvas.LeftProperty);
            slot.Item.ClearValue(Canvas.TopProperty);
            if (slot.Item.Resources.Contains(FeatureIcons.ShortcutVisibility))
                slot.Item.Resources[FeatureIcons.ShortcutVisibility] = Visibility.Visible;
            children.RemoveAt(i);
            children.Insert(i, slot.Item);
        }
        floating.Clear();
        headerHintWidth = null;
    }

    private void PlaceIcon(HomePress press, Point point, FrameworkElement? target)
    {
        var saved = new Dictionary<string, IconPosition>(Shortcuts.IconPositions ?? []);
        var origin = BoundsIn(press.Source, HomeCanvas);
        void Put(FrameworkElement item, Point center, double width = double.PositiveInfinity)
        {
            var id = HomeItems().First(x => x.Item == item).Id;
            saved[id] = new(Math.Clamp(center.X / HomeCanvas.ActualWidth, 0, 1),
                Math.Clamp(center.Y / HomeCanvas.ActualHeight, 0, 1), item.ActualWidth > width + 2 ||
                (width < 50 && item.Resources.Contains(FeatureIcons.ShortcutVisibility)));
        }
        if (target != null)
        {
            Put(target, new(origin.X + origin.Width / 2, origin.Y + origin.Height / 2), origin.Width);
            var dest = BoundsIn(target, HomeCanvas);
            Put(press.Source, new(dest.X + dest.Width / 2, dest.Y + dest.Height / 2), dest.Width);
        }
        else Put(press.Source, new Point(origin.X + origin.Width / 2, origin.Y + origin.Height / 2) + (point - press.Origin));
        ReturnHomeIcons();
        shortcuts = renderedMap = Shortcuts with { IconPositions = saved };
        FloatHomeIcons();
        HomeOrderChanged?.Invoke(shortcuts);
        Editor.Focus();
    }

    private void FloatHomeIcons()
    {
        string hint = appearance.English ? "Drag to move · Right-click for layout, tray icon or quit"
            : "拖动可移动工作台，右击可恢复布局、托盘图标或退出";
        HomeLogo.ToolTip = hint;
        System.Windows.Automation.AutomationProperties.SetHelpText(HomeLogo, hint);
        if (Shortcuts.IconPositions is not { Count: > 0 } positions) return;
        foreach (var (id, item) in HomeItems())
        {
            if (item.Visibility != Visibility.Visible || !positions.TryGetValue(id, out var pos) ||
                !(pos.X is >= 0 and <= 1 && pos.Y is >= 0 and <= 1)) continue;
            var bar = (Panel)item.Parent;
            int index = bar.Children.IndexOf(item);
            item.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var spacer = new Border { Width = item.DesiredSize.Width, Height = item.DesiredSize.Height };
            if (bar == Header && item.Resources.Contains(FeatureIcons.ShortcutVisibility))
                spacer.Width = Math.Min(spacer.Width, 36 + item.Margin.Left + item.Margin.Right);
            DockPanel.SetDock(spacer, DockPanel.GetDock(item));
            bar.Children.RemoveAt(index);
            bar.Children.Insert(index, spacer);
            if (pos.Compact && item.Resources.Contains(FeatureIcons.ShortcutVisibility))
                item.Resources[FeatureIcons.ShortcutVisibility] = Visibility.Collapsed;
            HomeCanvas.Children.Add(item);
            floating.Add(new(bar, spacer, item, pos));
        }
        headerHintWidth = null;
    }

    private bool NearestHeader(double y) =>
        y - BoundsIn(Header, HomeCanvas).Bottom <= BoundsIn(DefaultBar, HomeCanvas).Top - y;

    private void ArrangeFreeIcons()
    {
        if (floating.Count == 0 || !IsVisible || !HomeCanvas.IsArrangeValid || !Body.IsArrangeValid) return;
        var occupied = HomeItems().Select(x => x.Item).Where(i => i.Parent != HomeCanvas && i.IsVisible)
            .Select(i => BoundsIn(i, HomeCanvas)).ToList();
        var draft = BoundsIn(DraftBox, HomeCanvas);
        occupied.Add(draft);
        occupied.Add(BoundsIn(HomeLogo, HomeCanvas));
        occupied.Add(BoundsIn(CornerButtons, HomeCanvas));
        foreach (var part in new FrameworkElement[] { Translation, Voice, Drawer, BindingRow, TypingRow, Feedback })
            if (part.IsVisible) occupied.Add(BoundsIn(part, HomeCanvas));
        if (arrangedSize == HomeCanvas.RenderSize && arrangedObstacles != null && occupied.SequenceEqual(arrangedObstacles)) return;
        arrangedSize = HomeCanvas.RenderSize;
        arrangedObstacles = occupied.ToArray();
        Dictionary<Feature, bool>? dock = null;
        foreach (var (_, _, item, pos) in floating)
        {
            double w = item.ActualWidth, h = item.ActualHeight;
            double right = Math.Max(8, HomeCanvas.ActualWidth - w - 8);
            double bottom = Math.Max(8, HomeCanvas.ActualHeight - h - 8);
            var wanted = new Rect(Math.Clamp(pos.X * HomeCanvas.ActualWidth - w / 2, 8, right),
                Math.Clamp(pos.Y * HomeCanvas.ActualHeight - h / 2, 8, bottom), w, h);
            bool Fits(Rect r) => !occupied.Any(o => o.IntersectsWith(r));
            var best = wanted;
            if (!draft.IntersectsWith(wanted) && !Fits(wanted))
            {
                double distance = double.PositiveInfinity;
                foreach (double y in occupied.SelectMany(o => new[] { o.Top - h - 1, o.Bottom + 1 }).Append(wanted.Y).Append(8))
                foreach (double x in occupied.SelectMany(o => new[] { o.Left - w - 1, o.Right + 1 }).Append(wanted.X).Append(8))
                {
                    if (x < 8 || x > right || y < 8 || y > bottom) continue;
                    var r = new Rect(x, y, w, h);
                    double d = (r.Location - wanted.Location).LengthSquared;
                    if (d < distance && Fits(r)) { distance = d; best = r; }
                }
            }
            if (!Fits(best))
            {
                // Old profiles and resizes can put an icon over the editor. Dock
                // it instead of accepting an overlapping fallback rectangle.
                var feature = homeIcons.First(pair => pair.Value == item).Key;
                (dock ??= new())[feature] = NearestHeader(wanted.Y + h / 2);
                continue;
            }
            occupied.Add(best);
            Canvas.SetLeft(item, best.X - item.Margin.Left);
            Canvas.SetTop(item, best.Y - item.Margin.Top);
        }
        if (dock == null) return;
        var positions = new Dictionary<string, IconPosition>(Shortcuts.IconPositions!);
        var placement = new Dictionary<Feature, bool>(Shortcuts.InHeader ?? []);
        foreach (var (feature, header) in dock)
        {
            positions.Remove(feature.ToString());
            placement[feature] = header;
        }
        ApplyPlacement(Shortcuts with
        {
            IconPositions = positions.Count == 0 ? null : positions, InHeader = placement
        }, focus: false);
    }
}
