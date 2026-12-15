using System;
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
internal readonly record struct CaptureArea(D.Rectangle Area, CaptureMode Mode, Feature Action);

internal sealed class Snip : Window
{
    private readonly System.Windows.Shapes.Path shade = new()
        { Fill = new SolidColorBrush(Color.FromArgb(104, 0, 0, 0)), IsHitTestVisible = false };
    private readonly System.Windows.Shapes.Rectangle frame = new()
        { Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly System.Windows.Shapes.Path handles = new()
        { Fill = Brushes.White, Stroke = Brushes.DodgerBlue, StrokeThickness = 1.5, IsHitTestVisible = false };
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

    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Native.WinRect value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();

    // Hover detection inspects bounds only. Never read a window title or content.
    internal D.Rectangle? WindowAt(D.Point cursor)
    {
        var window = this.Handle();
        for (int i = 0; i < 512 && (window = GetWindow(window,2)) != 0; i++)
        {
            // Walk below the selector itself. The visible workspace, quick
            // note and pins are legitimate targets even in this process.
            if (!IsWindowVisible(window) || IsIconic(window)) continue;
            // Mouse-transparent layered overlays do not own the clicked area.
            const int clickThrough = 0x80000 | 0x20; // WS_EX_LAYERED | WS_EX_TRANSPARENT
            if ((GetWindowLongW(window, -20) & clickThrough) == clickThrough) continue;
            if (DwmGetWindowAttribute(window,14,out var cloaked,4) == 0 && cloaked.Left != 0) continue;
            if (DwmGetWindowAttribute(window,9,out var r,16) != 0 && !Native.GetWindowRect(window,out r)) continue;
            var rect = D.Rectangle.Intersect(D.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom),bounds);
            if (rect.Contains(cursor) && rect.Width >= 6 && rect.Height >= 6) return rect;
        }
        return null;
    }

    private readonly KeyMap shortcuts;
    private readonly bool english;
    private readonly WrapPanel options = new();
    private readonly Border toolbar = new()
    {
        Padding = new Thickness(5), Background = new SolidColorBrush(Color.FromRgb(30, 32, 36)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(82, 84, 88)),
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
    internal Feature? PendingAction { get; private set; }
    internal CaptureArea? Choice { get; private set; }
    private bool Allowed(Feature tool) => shortcuts.Enabled(tool);
    private string L(string zh, string en) => english ? en : zh;

    private void ShowTools()
    {
        options.Children.Clear();
        void Add(Feature f, Key key, bool active, Action run)
        {
            string title = f switch
            {
                Feature.Scan when key == Key.O => L("取词", "OCR"),
                Feature.Scan => L("截图", "Capture"),
                Feature.CopyCapture => L("复制", "Copy"),
                Feature.CopyFull => L("复制识别全文", "Copy recognized text"),
                Feature.PinCapture => L("贴图", "Pin"),
                Feature.Record => L("录屏", "Record"),
                _ => L("长截图", "Scroll")
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new System.Windows.Shapes.Path
            {
                Width = 24, Height = 24, Data = FeatureIcons.For(f), Stroke = active ? Brushes.Black : Brushes.White,
                StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, LayoutTransform = new ScaleTransform(.82,.82)
            });
            row.Children.Add(new TextBlock { Text = title, FontSize = 12, Margin = new Thickness(5,0,0,0),
                VerticalAlignment = VerticalAlignment.Center, Foreground = active ? Brushes.Black : Brushes.White });
            row.Children.Add(new TextBlock { Text = key.ToString(), FontSize = 11, Margin = new Thickness(6,0,0,0),
                VerticalAlignment = VerticalAlignment.Center, Opacity = .8, Foreground = active ? Brushes.Black : Brushes.White });
            var button = new Button
            {
                Content = row, Tag = f, ToolTip = title + "  " + key, Cursor = Cursors.Hand,
                Template = CaptureButtonTemplate, Margin = new Thickness(2), Padding = new Thickness(8,6,8,6),
                Background = active ? Brushes.White : new SolidColorBrush(Color.FromRgb(60,63,68))
            };
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(button, key.ToString());
            ToolTipService.SetInitialShowDelay(button, 180);
            button.Click += (_, _) => run();
            options.Children.Add(button);
        }
        if (!HasSelection)
        {
            foreach (var (key, next) in Modes)
            {
                var f = Features.Capture(next);
                if (shortcuts.Enabled(f)) Add(f, key, mode == next, () => ChooseMode(next));
            }
            if (original != null && !LiveMode)
            {
                var toggle = new Button
                {
                    Content = (hideOriginal ? L("显示左助", "Show Lefty") : L("隐藏左助", "Hide Lefty")) + "  B",
                    Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(60,63,68)),
                    Template = CaptureButtonTemplate, Margin = new Thickness(2), Padding = new Thickness(9,6,9,6),
                    Cursor = Cursors.Hand
                };
                System.Windows.Automation.AutomationProperties.SetAcceleratorKey(toggle, "B");
                toggle.Click += (_, _) => ToggleOriginal();
                options.Children.Add(toggle);
            }
        }
        else
        {
            if (Allowed(Feature.Scroll)) Add(Feature.Scroll, Key.S, false, () => ChooseMode(CaptureMode.Scroll));
            if (Allowed(Feature.Record)) Add(Feature.Record, Key.R, false, () => ChooseMode(CaptureMode.Record));
        }
        if (mode is not (CaptureMode.Scroll or CaptureMode.Record))
        {
            foreach (var (key, tool) in Outputs)
            {
                if (!Allowed(tool)) continue;
                Add(tool, key, PendingAction == tool, () => Output(tool));
            }
        }
        if (options.Children.Count == 0 && result is { } rect)
        {
            Finish(rect, Feature.Scan);
            return;
        }
        toolbar.Visibility = Visibility.Visible;
        // The action list can wrap differently after drawing. Measure the new
        // children now, before the next layout pass positions the toolbar.
        toolbar.InvalidateMeasure();
        PositionTools();
    }

    private static readonly ControlTemplate CaptureButtonTemplate = ButtonFace();
    private static ControlTemplate ButtonFace()
    {
        var edge = new FrameworkElementFactory(typeof(Border));
        edge.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        edge.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        edge.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        edge.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var face = new ControlTemplate(typeof(Button)) { VisualTree = edge };
        foreach (var property in new[] { IsKeyboardFocusedProperty, IsMouseOverProperty })
        {
            var trigger = new Trigger { Property = property, Value = true };
            trigger.Setters.Add(new Setter(OpacityProperty, .76));
            face.Triggers.Add(trigger);
        }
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

    private void ToggleOriginal()
    {
        if (original == null || HasSelection || LiveMode) return;
        hideOriginal = !hideOriginal;
        ChooseMode(mode);
    }

    private void ChooseMode(CaptureMode next)
    {
        if (!shortcuts.Enabled(Features.Capture(next))) return;
        mode = next;
        if (original != null)
        {
            if (LiveMode || hideOriginal) original.Hide();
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
        // Capture the adjusted physical rectangle after hiding the original window.
        if (LiveMode && result is { } area)
        {
            Finish(area, Features.Capture(next));
            return;
        }
        result = null;
        handles.Data = null;
        Cursor = Cursors.Cross;
        frame.Width = frame.Height = 0;
        shade.Data = new RectangleGeometry(new Rect(RenderSize));
        ShowTools();
        if (!LiveMode && Native.GetCursorPos(out var cursor) && WindowAt(cursor) is { } target)
            Highlight(Local(target));
    }

    private void Highlight(Rect r)
    {
        Canvas.SetLeft(frame, r.Left);
        Canvas.SetTop(frame, r.Top);
        frame.Width = r.Width;
        frame.Height = r.Height;
        shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(RenderSize)), new RectangleGeometry(r));
        if (!HasSelection) return;
        var markers = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int x = 0; x <= 2; x++)
        for (int y = 0; y <= 2; y++)
        {
            if (x == 1 && (y == 1 || r.Width < 24) || y == 1 && r.Height < 24) continue;
            markers.Children.Add(new EllipseGeometry(new Point(r.X + x*r.Width/2, r.Y + y*r.Height/2), 4, 4));
        }
        handles.Data = markers;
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
        drag = HitGrip(point);
        Cursor = Pointer(drag);
        if (drag == Grip.None)
        {
            result = null;
            handles.Data = null;
        }
        toolbar.Visibility = Visibility.Hidden;
        start = PointToScreen(point);
    }

    internal void PreviewSelection(Point point)
    {
        if (start is not { } origin) return;
        Highlight(result is { } area ? Local(Adjusted(point, area)) : new Rect(PointFromScreen(origin), point));
    }

    internal void EndSelection(Point? end)
    {
        if (start is not { } origin) return;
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

    private void Finish(D.Rectangle area, Feature action)
    {
        Choice = new(area, mode, action);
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
        if (mode is CaptureMode.Record or CaptureMode.Scroll) { Finish(rect, Features.Capture(mode)); return; }
        if (PendingAction is { } action) { Finish(rect, action); return; }
        result = rect;
        Highlight(Local(rect));
        ShowTools();
    }

    private void SessionKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(); return; }
        if (start != null || e.IsRepeat) { e.Handled = true; return; }
        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.Control)
        {
            Feature? shortcut = e.Key switch
            {
                Key.C => Feature.CopyCapture, Key.T => Feature.PinCapture, _ => null
            };
            if (shortcut.HasValue) { e.Handled = true; Output(shortcut.Value); }
            return;
        }
        if (modifiers != ModifierKeys.None) return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.H: case Key.F1:
                toolbar.Visibility = toolbar.IsVisible ? Visibility.Hidden : Visibility.Visible;
                if (toolbar.IsVisible) PositionTools();
                return;
            case Key.Back: PendingAction = null; ChooseMode(mode); return;
            case Key.B: ToggleOriginal(); return;
            case Key.S when HasSelection: ChooseMode(CaptureMode.Scroll); return;
            case Key.R when HasSelection: ChooseMode(CaptureMode.Record); return;
            case Key.Enter when HasSelection:
                Output(Allowed(Feature.CopyCapture) ? Feature.CopyCapture : Feature.Scan);
                return;
        }
        if (!HasSelection)
        {
            foreach (var (key, next) in Modes)
                if (key == e.Key) { ChooseMode(next); return; }
        }
        foreach (var (key, tool) in Outputs)
            if (key == e.Key) { Output(tool); return; }
        e.Handled = false;
    }

    internal Snip(D.Rectangle bounds, bool english = false, CaptureMode initial = CaptureMode.Region, KeyMap? map = null,
        Window? original = null)
    {
        this.original = original;
        this.bounds = bounds;
        this.english = english;
        shortcuts = map ?? KeyMap.Default;
        Title = Ui.Translate("左助 · 框选区域", english);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        InputMethod.SetIsInputMethodEnabled(this, false);
        // A zero-alpha hole in a layered window passes pointer events through
        // to the application being selected. Keep the preview clickable.
        Background = new SolidColorBrush(Color.FromArgb(1,0,0,0));
        Cursor = Cursors.Cross;
        toolbar.Child = options;
        Content = new Grid { Children = { shade, new Canvas { Children = { frame, handles, toolbar } } } };
        SourceInitialized += (_, _) => Native.SetWindowPos(this.Handle(), -1, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0040);
        Loaded += (_,_) => ChooseMode(initial);
        SizeChanged += (_, _) => { if (!HasSelection) shade.Data = new RectangleGeometry(new Rect(RenderSize)); };
        PreviewKeyDown += SessionKey;
        MouseRightButtonDown += (_, _) => Close();
        MouseLeftButtonDown += (_, e) =>
        {
            if (toolbar.IsMouseOver) return;
            var point = e.GetPosition(this);
            if (e.ClickCount == 2 && HitGrip(point) == Grip.Move && Allowed(Feature.CopyCapture))
            {
                Output(Feature.CopyCapture);
                return;
            }
            BeginSelection(point);
            if (!CaptureMouse()) EndSelection(null);
        };
        LostMouseCapture += (_, _) =>
        {
            if (IsVisible) EndSelection(null);
        };
        MouseMove += (_, e) =>
        {
            if (start != null) PreviewSelection(e.GetPosition(this));
            else if (HasSelection) Cursor = Pointer(HitGrip(e.GetPosition(this)));
            else if (!LiveMode && !toolbar.IsMouseOver)
            {
                if (Native.GetCursorPos(out var cursor) && WindowAt(cursor) is { } rect) Highlight(Local(rect));
                else
                {
                    frame.Width = frame.Height = 0;
                    shade.Data = new RectangleGeometry(new Rect(RenderSize));
                }
            }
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

    internal static CaptureArea? Choose(bool english, CaptureMode initial, KeyMap map, Window? original)
    {
        var snip = new Snip(Forms.SystemInformation.VirtualScreen, english, initial, map, original);
        snip.ShowDialog();
        return snip.Choice;
    }

    internal static BitmapSource Read(D.Rectangle area)
    {
        if (area.Width > 32767 || area.Height > 32767 || (long)area.Width*area.Height > 24_000_000)
            throw new InvalidOperationException("选区过大，请一次选择较少的内容。");
        // Wait for the compositor to remove our overlay, not an arbitrary
        // delay during which the window underneath can change.
        DwmFlush();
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
        for (int top = 0; top < height; top += edge)
        for (int left = 0; left < width; left += edge)
        {
            cancel.ThrowIfCancellationRequested();
            int w = Math.Min(width-left,edge), h = Math.Min(height-top,edge);
            var pixels = new byte[w*h];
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
