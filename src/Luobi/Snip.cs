using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Luobi.Screen;
using D = System.Drawing;
using Forms = System.Windows.Forms;

namespace Luobi;

internal enum CaptureMode { Region, Scroll, Record }
internal readonly record struct CaptureArea(D.Rectangle Area, CaptureMode Mode, Feature Action,
    BitmapSource? Frozen = null, bool StartRecording = false)
{
    internal static bool ValidRecording(D.Rectangle area) =>
        area.Width is >= 6 and <= 8192 && area.Height is >= 6 and <= 8192 &&
        (long)area.Width * area.Height <= 9_000_000;

    internal static bool ValidScroll(D.Rectangle area) =>
        area.Width is >= 6 and <= 5000 && area.Height is >= 24 and <= 5000 &&
        (long)area.Width * area.Height <= 24_000_000;
}

internal sealed partial class Snip : Window
{
    // Geometry changes go directly to the retained drawing. A drag should
    // never have to remeasure the toolbar or the full-screen grid.
    private sealed class SelectionLayer : FrameworkElement
    {
        internal readonly RectangleGeometry Outside = new(), Hole = new(), Frame = new();
        internal readonly GeometryGroup Markers = new() { FillRule = FillRule.Nonzero };
        private readonly GeometryGroup shade;

        internal SelectionLayer()
        {
            IsHitTestVisible = false;
            shade = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { Outside, Hole } };
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(104, 0, 0, 0)), null, shade);
            dc.DrawGeometry(null, new Pen(Brushes.Black, 3), Frame);
            dc.DrawGeometry(null, new Pen(Brushes.White, 1.5), Frame);
            dc.DrawGeometry(Brushes.Black, new Pen(Brushes.White, 1.5), Markers);
        }
    }

    private readonly SelectionLayer layer = new();
    private Point? pendingSelection;
    [Flags]
    private enum Grip { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16 }
    private Grip drag;
    private Point? start;
    private D.Rectangle? result;
    internal D.Rectangle? Selection => result;
    private CaptureMode mode;
    internal CaptureMode SelectedMode => mode;
    private readonly D.Rectangle bounds;
    private readonly Window? original;
    private bool hideOriginal;
    private FrozenDesktop? desktop;
    private bool refreshing;
    private int visibilityRevision;
    private string? failure;
    private readonly List<D.Rectangle> windows = new();
    private bool windowsReady;
    private D.Rectangle? hover;
    private (bool Selected, bool Hidden, CaptureMode Mode, Feature? Action)? toolsState;

    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Native.WinRect value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();

    // Take the bounds in one pass per frozen view. Never resume a walk from an
    // HWND that might have closed or moved to another place in the Z order.
    internal D.Rectangle? WindowAt(D.Point cursor)
    {
        if (!windowsReady) SnapshotWindows();
        foreach (var cached in windows)
            if (cached.Contains(cursor)) return cached;
        return null;
    }

    private void SnapshotWindows()
    {
        windows.Clear();
        var window = this.Handle();
        for (int i = 0; i < 512 && window != 0; ++i)
        {
            window = GetWindow(window, 2);
            if (window == 0) break;
            // Walk below the selector itself. The visible workspace, quick
            // note and pins are legitimate targets even in this process.
            if (!IsWindowVisible(window) || IsIconic(window)) continue;
            // Mouse-transparent layered overlays do not own the clicked area.
            const int clickThrough = 0x80000 | 0x20; // WS_EX_LAYERED | WS_EX_TRANSPARENT
            if ((GetWindowLongW(window, -20) & clickThrough) == clickThrough) continue;
            if (DwmGetWindowAttribute(window,14,out var cloaked,4) == 0 && cloaked.Left != 0) continue;
            if (DwmGetWindowAttribute(window,9,out var r,16) != 0 && !Native.GetWindowRect(window,out r)) continue;
            var rect = D.Rectangle.Intersect(D.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom),bounds);
            if (rect.Width < 6 || rect.Height < 6) continue;
            windows.Add(rect);
            if (rect == bounds) break;
        }
        windowsReady = true;
    }

    private readonly KeyMap shortcuts;
    private readonly Dictionary<Chord, Feature> imageKeys;
    private readonly bool independent;
    private readonly bool english;
    private readonly WrapPanel options = new();
    private readonly Border toolbar = new()
    {
        Padding = new Thickness(5), Background = new SolidColorBrush(Color.FromRgb(38, 38, 38)),
        BorderBrush = Brushes.DimGray,
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Cursor = Cursors.Arrow
    };
    private static readonly (Key Key, CaptureMode Mode)[] Modes =
    [
        (Key.A, CaptureMode.Region), (Key.S, CaptureMode.Scroll), (Key.R, CaptureMode.Record)
    ];
    private static readonly (Key Key, Feature Tool)[] Outputs =
    [
        (Key.C, Feature.CopyCapture), (Key.P, Feature.PinCapture), (Key.O, Feature.Scan), (Key.X, Feature.CopyFull)
    ];
    internal bool HasSelection => result != null;
    internal static bool CanSaveByKey(KeyMap map, Func<int,bool>? available = null, bool longShot = false)
    {
        var save = new Chord(Key.S,ModifierKeys.Control);
        if (!longShot && map.Local(KeyScope.Workspace).TryGetValue(save,out var action) &&
            action is Feature.CopyCapture or Feature.PinCapture or Feature.CopyFull) return false;
        foreach (var (id,key,_) in map.Registrations())
            if (key == save && (available == null || available(id))) return false;
        return true;
    }
    internal bool CanSuspend => HasSelection && !LiveMode && !refreshing && start == null && Choice == null;
    internal Feature? PendingAction { get; private set; }
    internal CaptureArea? Choice { get; private set; }
    private bool Allowed(Feature tool) => shortcuts.Enabled(tool) &&
        (!independent || tool is not (Feature.Scroll or Feature.Record));
    private string L(string zh, string en) => english ? en : zh;

    private void ShowTools()
    {
        var state = (HasSelection, hideOriginal, mode, PendingAction);
        if (toolsState == state)
        {
            toolbar.Visibility = Visibility.Visible;
            PositionTools();
            return;
        }
        options.Children.Clear();
        BuildIcons();
        toolsState = state;
        toolbar.Visibility = Visibility.Visible;
        // The action list can wrap differently after drawing. Measure the new
        // children now, before the next layout pass positions the toolbar.
        toolbar.InvalidateMeasure();
        PositionTools();
    }

    internal static readonly ControlTemplate CaptureButtonTemplate = ButtonFace();
    private static ControlTemplate ButtonFace()
    {
        var edge = new FrameworkElementFactory(typeof(Border), "Edge");
        edge.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        edge.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        edge.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        edge.AppendChild(content);
        var face = new ControlTemplate(typeof(Button)) { VisualTree = edge };
        foreach (var property in new[] { IsKeyboardFocusedProperty, IsMouseOverProperty })
        {
            var trigger = new Trigger { Property = property, Value = true };
            trigger.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.Gray, "Edge"));
            face.Triggers.Add(trigger);
        }
        var inactive = new Trigger { Property = IsEnabledProperty, Value = false };
        inactive.Setters.Add(new Setter(OpacityProperty, .32));
        face.Triggers.Add(inactive);
        return face;
    }

    private void PositionTools()
    {
        if (!IsLoaded) return;
        var screen = result is { } area ? Forms.Screen.FromRectangle(area) :
            Native.GetCursorPos(out var cursor) ? Forms.Screen.FromPoint(cursor) : Forms.Screen.FromHandle(this.Handle());
        var monitor = D.Rectangle.Intersect(bounds, screen.Bounds);
        if (monitor.Width <= 0 || monitor.Height <= 0) monitor = bounds;
        Point tl = PointFromScreen(new Point(monitor.Left, monitor.Top));
        Point br = PointFromScreen(new Point(monitor.Right, monitor.Bottom));
        toolbar.MaxWidth = Math.Max(100, br.X - tl.X - 16);
        toolbar.Measure(new Size(toolbar.MaxWidth, double.PositiveInfinity));
        var size = toolbar.DesiredSize;
        double x = br.X - size.Width - 12, y = br.Y - size.Height - 12;
        double marginX = 8, marginY = 8;
        if (result is { } selected)
        {
            Point end = PointFromScreen(new Point(selected.Right, selected.Bottom));
            Point begin = PointFromScreen(new Point(selected.Left, selected.Top));
            x = end.X - size.Width;
            double below = br.Y - end.Y - size.Height, above = begin.Y - tl.Y - size.Height;
            if (below >= 17 || (below >= 0 && below >= above))
            {
                marginY = Math.Min(8, below / 2);
                y = end.Y + Math.Min(9, below - marginY);
            }
            else if (above >= 0)
            {
                marginY = Math.Min(8, above / 2);
                y = begin.Y - size.Height - Math.Min(9, above - marginY);
            }
            else
            {
                // A tall selection may leave room only to the side.
                y = br.Y - size.Height - 10;
                double right = br.X - end.X - size.Width, left = begin.X - tl.X - size.Width;
                if (Math.Max(right, left) >= 0)
                {
                    marginX = Math.Min(8, Math.Max(right, left) / 2);
                    x = right >= left ? end.X + 9 : begin.X - size.Width - 9;
                }
            }
        }
        static double Fit(double value, double low, double high, double extent, double margin)
        {
            double available = Math.Max(0, high - low - extent);
            margin = Math.Min(margin, available / 2);
            return Math.Clamp(value, low + margin, low + (available - margin));
        }
        Canvas.SetLeft(toolbar, Fit(x, tl.X, br.X, size.Width, marginX));
        Canvas.SetTop(toolbar, Fit(y, tl.Y, br.Y, size.Height, marginY));
    }

    private bool LiveMode => mode is CaptureMode.Scroll or CaptureMode.Record;

    private bool CheckLiveArea(CaptureMode next, D.Rectangle area)
    {
        if (next == CaptureMode.Region) return true;
        if (!bounds.Contains(area) || (!Program.Testing && Forms.SystemInformation.VirtualScreen != bounds))
            dimensions.Text = L("显示区域已变，请退出后重新框选。", "Display changed. Close and reselect.");
        else if (next == CaptureMode.Scroll && !CaptureArea.ValidScroll(area))
            dimensions.Text = L("请调整选区，至少 6 × 24，单边最多 5000，最多 2400 万像素。",
                "Resize to at least 6 × 24 px, up to 5000 px per side and 24 MP.");
        else if (next == CaptureMode.Record && !CaptureArea.ValidRecording(area))
            dimensions.Text = L("请调整选区，至少 6 × 6，单边最多 8192，最多 900 万像素。",
                "Resize to at least 6 × 6 px, up to 8192 px per side and 9 MP.");
        else return true;
        PositionDimensions(Local(area));
        return false;
    }

    private void ToggleOriginal()
    {
        if (original == null || HasSelection || LiveMode) return;
        hideOriginal = !hideOriginal;
        ChooseMode(mode);
    }

    private void ConfirmRecording(bool immediate)
    {
        if (mode != CaptureMode.Record || start != null || refreshing || !Allowed(Feature.Record) ||
            result is not { } area || !CheckLiveArea(mode, area)) return;
        Finish(area, Feature.Record, immediate);
    }

    private void ChooseMode(CaptureMode next)
    {
        if (!Allowed(Features.Capture(next))) return;
        if (markup?.HasEdits == true && next != CaptureMode.Region) { ExplainEdits(); return; }
        if (result is { } selected && !CheckLiveArea(next, selected)) return;
        ClearMarkup();
        mode = next;
        bool showOriginal = !LiveMode && !hideOriginal;
        bool visibilityChanged = original != null && original.IsVisible != showOriginal;
        if (original != null)
        {
            if (!showOriginal) original.Hide();
            else if (!original.IsVisible)
            {
                bool activate = original.ShowActivated;
                original.ShowActivated = false;
                try { original.Show(); }
                finally { original.ShowActivated = activate; }
                Native.SetWindowPos(this.Handle(), -1, 0, 0, 0, 0, 0x13);
            }
        }
        if (next is CaptureMode.Scroll or CaptureMode.Record) PendingAction = null;
        // Switching from a still capture to recording is not consent to record.
        // Keep the physical selection editable until Enter or the settings icon.
        if (next == CaptureMode.Scroll && result is { } area)
        {
            Finish(area, Features.Capture(next));
            return;
        }
        if (next == CaptureMode.Record && result is { } recordingArea)
            Highlight(Local(recordingArea));
        else
        {
            result = null;
            layer.Markers.Children.Clear();
            Cursor = Cursors.Cross;
            ClearHighlight();
        }
        if (visibilityChanged)
        {
            visibilityRevision++;
            windowsReady = false;
            // During the pending render pass, B/A/S/R may change the desired view again.
            // The single refresh reads the final visibility state before any selection starts.
            if (!refreshing && desktop != null) RefreshDesktop();
        }
        ShowTools();
        if (!LiveMode && !refreshing) UpdateHover();
    }

    private static string FreezeError(bool english) => english
        ? "Could not freeze the desktop. Check your displays and available memory, then try again."
        : "无法定格桌面，请检查显示器连接和可用内存后重试。";

    private async void RefreshDesktop()
    {
        // Let WPF present the original, then cloak just this modal HWND. Do not
        // rely on an arbitrary sleep or capture if DWM cannot exclude the overlay.
        refreshing = true;
        try
        {
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (!IsVisible) return;
            if (Program.Testing || Forms.SystemInformation.VirtualScreen != bounds)
                throw new InvalidOperationException();
            var hwnd = this.Handle();
            Cloak(hwnd, true);
            try
            {
                // A second B or mode change can race the read. Only publish
                // pixels for the last actually presented visibility state.
                while (true)
                {
                    int version = visibilityRevision;
                    var next = await FreezeAsync(bounds, true);
                    if (!IsVisible) return;
                    if (Forms.SystemInformation.VirtualScreen != bounds) throw new InvalidOperationException();
                    if (version == visibilityRevision) { desktop = next; break; }
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                    if (!IsVisible) return;
                }
            }
            finally
            {
                if (IsVisible && this.Handle() == hwnd) Cloak(hwnd, false);
            }
            ((Grid)Content).Background = desktop.Preview;
            windowsReady = false;
            if (result is { } selection) Highlight(Local(selection));
            else
            {
                ClearHighlight();
                if (!LiveMode) UpdateHover();
            }
        }
        catch (Exception)
        {
            failure = FreezeError(english);
            if (IsVisible) Close();
        }
        finally { refreshing = false; }
    }

    private void ClearHighlight()
    {
        dimensions.Visibility = Visibility.Hidden;
        hover = null;
        layer.Frame.Rect = layer.Hole.Rect = Rect.Empty;
    }

    private void UpdateHover()
    {
        var target = Native.GetCursorPos(out var cursor) ? WindowAt(cursor) : null;
        if (target == hover) return;
        hover = target;
        if (target is { } rect) Highlight(Local(rect));
        else ClearHighlight();
    }

    private void Highlight(Rect r)
    {
        layer.Frame.Rect = new Rect(r.X + 1, r.Y + 1, Math.Max(0, r.Width - 2), Math.Max(0, r.Height - 2));
        layer.Hole.Rect = Rect.Intersect(layer.Outside.Rect, r);
        if (!HasSelection && start == null) return;
        SetDimensions(r);
        if (!HasSelection) return;
        var markers = layer.Markers;
        int index = 0;
        for (int x = 0; x <= 2; x++)
        for (int y = 0; y <= 2; y++)
        {
            if (x == 1 && (y == 1 || r.Width < 24) || y == 1 && r.Height < 24) continue;
            var center = new Point(r.X + x*r.Width/2, r.Y + y*r.Height/2);
            if (index == markers.Children.Count) markers.Children.Add(new EllipseGeometry(center, 4, 4));
            else ((EllipseGeometry)markers.Children[index]).Center = center;
            index++;
        }
        while (markers.Children.Count > index) markers.Children.RemoveAt(markers.Children.Count - 1);
    }

    private Grip HitGrip(Point p)
    {
        if (result is not { } area) return Grip.None;
        Rect r = Local(area);
        const double reach = 6;
        if (!Rect.Inflate(r, reach, reach).Contains(p)) return Grip.None;
        // Preserve a move target even when the selection is only six physical pixels wide.
        double dx = Math.Min(reach, r.Width / 4), dy = Math.Min(reach, r.Height / 4);
        var x = p.X <= r.Left + dx ? Grip.Left : p.X >= r.Right - dx ? Grip.Right : Grip.None;
        var y = p.Y <= r.Top + dy ? Grip.Top : p.Y >= r.Bottom - dy ? Grip.Bottom : Grip.None;
        return (x | y) == Grip.None ? Grip.Move : x | y;
    }

    private static Cursor Pointer(Grip grip) => grip switch
    {
        Grip.Move => Cursors.SizeAll,
        Grip.Left or Grip.Right => Cursors.SizeWE,
        Grip.Top or Grip.Bottom => Cursors.SizeNS,
        (Grip.Left | Grip.Top) or (Grip.Right | Grip.Bottom) => Cursors.SizeNWSE,
        (Grip.Left | Grip.Bottom) or (Grip.Right | Grip.Top) => Cursors.SizeNESW,
        _ => Cursors.Cross
    };

    // Compute from the original rectangle on every move. Rounding deltas once in
    // physical pixels avoids drift on fractional DPI and monitors left of the primary.
    private D.Rectangle Adjusted(Point end, D.Rectangle area)
    {
        var delta = PointToScreen(end) - start!.Value;
        int dx = (int)Math.Round(delta.X), dy = (int)Math.Round(delta.Y);
        if (drag == Grip.Move)
        {
            area.Offset(Math.Clamp(dx, bounds.Left - area.Left, bounds.Right - area.Right),
                Math.Clamp(dy, bounds.Top - area.Top, bounds.Bottom - area.Bottom));
            return area;
        }
        return D.Rectangle.FromLTRB(
            drag.HasFlag(Grip.Left) ? Math.Clamp(area.Left + dx, bounds.Left, area.Right - 6) : area.Left,
            drag.HasFlag(Grip.Top) ? Math.Clamp(area.Top + dy, bounds.Top, area.Bottom - 6) : area.Top,
            drag.HasFlag(Grip.Right) ? Math.Clamp(area.Right + dx, area.Left + 6, bounds.Right) : area.Right,
            drag.HasFlag(Grip.Bottom) ? Math.Clamp(area.Bottom + dy, area.Top + 6, bounds.Bottom) : area.Bottom);
    }

    internal void BeginSelection(Point point)
    {
        if (markup?.HasEdits == true) return;
        ClearMarkup();
        drag = HitGrip(point);
        Cursor = Pointer(drag);
        if (drag == Grip.None)
        {
            result = null;
            layer.Markers.Children.Clear();
        }
        toolbar.Visibility = Visibility.Hidden;
        start = PointToScreen(point);
    }

    internal void PreviewSelection(Point point)
    {
        if (start is not { } origin) return;
        Highlight(result is { } area ? Local(Adjusted(point, area)) : new Rect(PointFromScreen(origin), point));
    }

    // Mouse reports can greatly outnumber display frames. Draw only the newest
    // position, while mouse-up always commits its own exact physical coordinates.
    private void PreviewFrame(object? sender, EventArgs e)
    {
        if (pendingSelection is not { } point) return;
        ClearPendingFrame();
        PreviewSelection(point);
    }

    private void ClearPendingFrame()
    {
        if (pendingSelection == null) return;
        CompositionTarget.Rendering -= PreviewFrame;
        pendingSelection = null;
    }

    internal void EndSelection(Point? end)
    {
        if (start is not { } origin) return;
        ClearPendingFrame();
        var next = result;
        if (end is { } p)
            next = result is { } area ? Adjusted(p, area) : ResolveSelection(origin, PointToScreen(p));
        start = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (next is { } rect) SelectArea(rect);
        else ChooseMode(mode);
        if (IsVisible && end is { } at) Cursor = Pointer(HitGrip(at));
    }

    private Rect Local(D.Rectangle rect) => new(PointFromScreen(new Point(rect.Left, rect.Top)),
        PointFromScreen(new Point(rect.Right, rect.Bottom)));

    private void Finish(D.Rectangle area, Feature action, bool startRecording = false)
    {
        if (refreshing) return;
        try { Choice = new(area, mode, action, LiveMode ? null : markup?.Render() ?? desktop?.Crop(area), startRecording); }
        catch (System.IO.InvalidDataException)
        {
            failure = L("选区过大，请一次选择较少的内容。", "The selection is too large. Select a smaller area.");
        }
        catch (Exception)
        {
            failure = L("无法裁切定格画面，请重新框选。", "Could not crop the frozen desktop. Select the area again.");
        }
        Close();
    }

    private void Output(Feature action)
    {
        if (!Allowed(action) || mode is CaptureMode.Record or CaptureMode.Scroll) return;
        if (result is { } rect) Finish(rect, action);
        else
        {
            PendingAction = PendingAction == action ? null : action;
            ShowTools();
        }
    }

    internal void SelectArea(D.Rectangle rect)
    {
        // A direct recording shortcut must allow the same grip adjustments as a normal snip.
        // Scroll starts on the first valid drag. A rejected drag stays on screen for correction.
        bool firstScroll = mode == CaptureMode.Scroll && !HasSelection;
        if (PendingAction is { } action) { Finish(rect, action); return; }
        result = rect;
        Highlight(Local(rect));
        if (CheckLiveArea(mode, rect) && firstScroll) { Finish(rect, Feature.Scroll); return; }
        ShowTools();
    }

    private void SessionKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (markup?.HandleKey(key, Keyboard.Modifiers) == true) return;
        e.Handled = HandleKey(key, Keyboard.Modifiers, e.IsRepeat);
    }

    private void ExplainEdits()
    {
        if (result is not { } area) return;
        dimensions.Text = L("请先按 Ctrl+Z 撤销标注，再重选或切换模式。",
            "Undo annotations with Ctrl+Z before reselecting or switching modes.");
        PositionDimensions(Local(area));
    }

    internal bool HandleKey(Key pressed, ModifierKeys modifiers = ModifierKeys.None, bool repeat = false)
    {
        if (pressed == Key.Escape) { if (!repeat) Close(); return true; }
        if (start != null || repeat) return true;
        if (HasSelection && !LiveMode && imageKeys.TryGetValue(new Chord(pressed,modifiers), out var assigned) &&
            assigned is Feature.CopyCapture or Feature.PinCapture or Feature.CopyFull)
        {
            Output(assigned);
            return true;
        }
        if (modifiers == ModifierKeys.Control)
        {
            if (HasSelection)
            {
                if (pressed == Key.S) { SaveSelection(); return true; }
                if (pressed == Key.Z) { markup?.Undo(); return true; }
                if (pressed == Key.Y) { markup?.Redo(); return true; }
            }
            Feature? shortcut = pressed switch
            {
                Key.C => Feature.CopyCapture, Key.T => Feature.PinCapture, _ => null
            };
            if (shortcut.HasValue) Output(shortcut.Value);
            return shortcut.HasValue;
        }
        if (modifiers != ModifierKeys.None) return false;
        switch (pressed)
        {
            case Key.H: case Key.F1:
                toolbar.Visibility = toolbar.IsVisible ? Visibility.Hidden : Visibility.Visible;
                if (toolbar.IsVisible) PositionTools();
                return true;
            case Key.Back:
                if (markup?.HasEdits == true) { ExplainEdits(); return true; }
                PendingAction = null; result = null; ChooseMode(mode); return true;
            case Key.B: ToggleOriginal(); return true;
            case Key.Enter when HasSelection && mode == CaptureMode.Record: ConfirmRecording(true); return true;
            case Key.Enter when HasSelection && mode == CaptureMode.Scroll: ChooseMode(mode); return true;
            case Key.T or Key.M when LiveMode: return true;
            case Key.T when HasSelection: SelectMark(MarkKind.Text); return true;
            case Key.M when HasSelection: SelectMark(MarkKind.Mosaic); return true;
            case Key.S when HasSelection: ChooseMode(CaptureMode.Scroll); return true;
            case Key.R when HasSelection: ChooseMode(CaptureMode.Record); return true;
            case Key.Enter when HasSelection:
                Output(Allowed(Feature.CopyCapture) ? Feature.CopyCapture : Feature.Scan);
                return true;
        }
        if (!HasSelection)
        {
            foreach (var (key, next) in Modes)
                if (key == pressed) { ChooseMode(next); return true; }
        }
        foreach (var (key, tool) in Outputs)
            if (key == pressed) { Output(tool); return true; }
        return false;
    }

    internal Snip(D.Rectangle bounds, bool english = false, CaptureMode initial = CaptureMode.Region, KeyMap? map = null,
        Window? original = null, bool frozenPreview = false, bool independent = false)
    {
        this.original = original;
        this.independent = independent;
        this.bounds = bounds;
        this.english = english;
        shortcuts = map ?? KeyMap.Default;
        imageKeys = shortcuts.Local(KeyScope.Workspace);
        Title = Ui.Translate("左助 · 框选区域", english);
        WindowStyle = WindowStyle.None;
        // A frozen preview fills the entire window. Avoid uploading a full-screen
        // layered bitmap on every mouse move when the underlying pixels are opaque.
        AllowsTransparency = !frozenPreview;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        InputMethod.SetIsInputMethodEnabled(this, false);
        // A zero-alpha hole in a layered window passes pointer events through
        // to the application being selected. Keep the preview clickable.
        Background = frozenPreview ? Brushes.Black : new SolidColorBrush(Color.FromArgb(1,0,0,0));
        Cursor = Cursors.Cross;
        toolbar.Child = options;
        Content = new Grid { Children = { new Grid { Children = { drawing } }, layer,
            new Canvas { Children = { dimensions, toolbar } } } };
        Closed += (_, _) =>
        {
            ClearPendingFrame();
            ((Grid)Content).Background = null;
            ClearMarkup();
            this.desktop = null;
        };
        SourceInitialized += (_, _) => Native.SetWindowPos(this.Handle(), -1, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            independent ? 0x0010u : 0x0040u);
        Loaded += (_,_) => ChooseMode(initial);
        SizeChanged += (_, _) =>
        {
            layer.Outside.Rect = new Rect(RenderSize);
            if (start != null) return;
            if ((result ?? hover) is { } area) Highlight(Local(area));
        };
        PreviewKeyDown += SessionKey;
        MouseRightButtonDown += (_, _) =>
        {
            if (markup?.Label.IsMouseOver != true) Close();
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (refreshing || toolbar.IsMouseOver || markup?.IsMouseOver == true) return;
            var point = e.GetPosition(this);
            if (e.ClickCount == 2 && HitGrip(point) == Grip.Move && (LiveMode || Allowed(Feature.CopyCapture)))
            {
                if (mode == CaptureMode.Record) return;
                if (LiveMode) ChooseMode(mode);
                else Output(Feature.CopyCapture);
                return;
            }
            BeginSelection(point);
            if (start != null && !CaptureMouse()) EndSelection(null);
        };
        LostMouseCapture += (_, _) =>
        {
            if (IsVisible) EndSelection(null);
        };
        MouseMove += (_, e) =>
        {
            if (start != null)
            {
                if (pendingSelection == null) CompositionTarget.Rendering += PreviewFrame;
                pendingSelection = e.GetPosition(this);
            }
            else if (HasSelection) Cursor = markup?.HasEdits == true ? Cursors.Arrow : Pointer(HitGrip(e.GetPosition(this)));
            else if (!refreshing && !LiveMode && !toolbar.IsMouseOver) UpdateHover();
        };
        MouseLeftButtonUp += (_, e) => EndSelection(e.GetPosition(this));
    }

    internal D.Rectangle? ResolveSelection(Point a, Point b)
    {
        if (Normalize(a, b, bounds) is { } region) return region;
        // A narrow drag must not silently turn into a whole-window capture.
        if (LiveMode || Math.Abs(b.X - a.X) > 3 || Math.Abs(b.Y - a.Y) > 3) return null;
        return WindowAt(new D.Point((int)a.X, (int)a.Y));
    }

    internal static D.Rectangle? Normalize(Point a, Point b, D.Rectangle bounds)
    {
        var r = D.Rectangle.FromLTRB((int)Math.Min(a.X,b.X), (int)Math.Min(a.Y,b.Y),
            (int)Math.Max(a.X,b.X), (int)Math.Max(a.Y,b.Y));
        r.Intersect(bounds);
        return r.Width < 6 || r.Height < 6 ? null : r;
    }

    internal static void Cloak(nint hwnd, bool hidden)
    {
        const int cloak = 13; // DWMWA_CLOAK does not end a modal WPF dialog.
        int value = hidden ? 1 : 0;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd, cloak, ref value, sizeof(int)));
    }

    internal static void FlushDesktop() => Marshal.ThrowExceptionForHR(DwmFlush());

    private static Task<FrozenDesktop> FreezeAsync(D.Rectangle bounds, bool flush) => Task.Run(() =>
    {
        if (flush) Marshal.ThrowExceptionForHR(DwmFlush());
        return FrozenDesktop.Capture(bounds, ReadPixels);
    });

    internal static async Task<CaptureArea?> ChooseAsync(bool english, CaptureMode initial, KeyMap map, Window? original,
        bool independent = false, bool excludeFromRecording = false, bool editorHidden = false)
    {
        var bounds = Forms.SystemInformation.VirtualScreen;
        bool freeze = !Program.Testing;
        bool hide = freeze && initial is (CaptureMode.Scroll or CaptureMode.Record) && original?.IsVisible == true;
        if (hide) original!.Hide();
        // Overlap the one-off desktop read with building the toolbar. The selector
        // has no HWND yet and cannot appear in the capture or flash a black frame.
        var frame = freeze ? FreezeAsync(bounds, hide || editorHidden) : null;
        var snip = new Snip(bounds, english, initial, map, original, freeze, independent);
        if (frame != null)
        {
            try
            {
                await snip.PreparePreview(initial, frame);
                if (Forms.SystemInformation.VirtualScreen != bounds) throw new InvalidOperationException();
            }
            catch (Exception ex)
            {
                snip.Close();
                throw new InvalidOperationException(FreezeError(english), ex);
            }
            frame = null;
        }
        // A selector owns its own completion, not the input state of every
        // window on this dispatcher. Other tools can keep processing commands.
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        snip.Closed += (_, _) => closed.TrySetResult();
        if (excludeFromRecording && !CaptureFrame.Exclude(new System.Windows.Interop.WindowInteropHelper(snip).EnsureHandle()))
        {
            snip.Close();
            throw new InvalidOperationException(FreezeError(english));
        }
        snip.Show();
        await closed.Task;
        if (snip.failure != null) throw new InvalidOperationException(snip.failure);
        return snip.Choice;
    }

    internal async Task PreparePreview(CaptureMode initial, Task<FrozenDesktop> frame)
    {
        mode = initial;
        ShowTools();
        toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        desktop = await frame;
        ((Grid)Content).Background = desktop.Preview;
    }

    internal static BitmapSource Read(D.Rectangle area)
    {
        if (area.Width > 32767 || area.Height > 32767 || (long)area.Width*area.Height > 24_000_000)
            throw new InvalidOperationException("选区过大，请一次选择较少的内容。");
        // Wait for the compositor to remove our overlay, not an arbitrary
        // delay during which the window underneath can change.
        DwmFlush();
        return ReadPixels(area);
    }

    private static BitmapSource ReadPixels(D.Rectangle area)
    {
        try { return DesktopPixels.Read(area); }
        catch (System.ComponentModel.Win32Exception) { /* Fall back to GDI+ on incompatible drivers. */ }
        using var image = new D.Bitmap(area.Width, area.Height, D.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = D.Graphics.FromImage(image))
            graphics.CopyFromScreen(area.Location, D.Point.Empty, area.Size);
        return FreezePixels(image);
    }

    internal static BitmapSource FreezePixels(D.Bitmap image)
    {
        // WPF owns a copy after Create returns. No PNG stream or decoder is
        // retained by the drawer or by any of the independently pinned images.
        var bits = image.LockBits(new D.Rectangle(D.Point.Empty, image.Size),
            ImageLockMode.ReadOnly, D.Imaging.PixelFormat.Format24bppRgb);
        try
        {
            var source = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr24,
                null, bits.Scan0, checked(bits.Stride * image.Height), bits.Stride);
            source.Freeze();
            return source;
        }
        finally { image.UnlockBits(bits); }
    }

    internal static Task<string> ReadTableAsync(BitmapSource image, bool english) => Task.Run(async () =>
    {
        var gray = new FormatConvertedBitmap(image,PixelFormats.Gray8,null,0);
        int w = gray.PixelWidth, h = gray.PixelHeight;
        var pixels = new byte[checked(w*h)];
        try
        {
            gray.CopyPixels(pixels,w,0);
            return await ScreenReader.TableAsync(pixels,w,h,english);
        }
        finally { Array.Clear(pixels); }
    });

    internal static Task<string> RecognizeAsync(BitmapSource image, bool english, CancellationToken cancel = default) => Task.Run(async () =>
    {
        var gray = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
        gray.Freeze();
        // Process long scrolls in reading order. Keep the gray working set
        // bounded even when the stitched image exceeds the system OCR limit.
        const int edge = 4000;
        int width = gray.PixelWidth, height = gray.PixelHeight;
        var text = new StringBuilder();
        byte[] pixels = Array.Empty<byte>();
        for (int top = 0; top < height; top += edge)
        for (int left = 0; left < width; left += edge)
        {
            cancel.ThrowIfCancellationRequested();
            int w = Math.Min(width-left,edge), h = Math.Min(height-top,edge);
            // The recognizer consumes exactly w*h bytes and finishes before
            // the next tile. Reuse only our own cleared, equal-length buffer.
            if (pixels.Length != w*h) pixels = new byte[w*h];
            try
            {
                gray.CopyPixels(new Int32Rect(left,top,w,h),pixels,w,0);
                cancel.ThrowIfCancellationRequested();
                var part = await ScreenReader.RecognizeGrayAsync(pixels,w,h,english);
                cancel.ThrowIfCancellationRequested();
                if (part.Length == 0) continue;
                if (text.Length != 0) text.AppendLine();
                text.Append(part);
            }
            finally { Array.Clear(pixels); }
        }
        return text.ToString();
    },cancel);
}
