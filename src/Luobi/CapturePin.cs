using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

// Independent of the drawer's lifetime. Keep only the original pixels, never
// the OCR text, draft, target or an on-disk copy of the user's selection.
internal partial class CapturePin : Window
{
    private double scale;
    private double minimumScale;
    private BitmapSource? original;
    private Matrix orientation = Matrix.Identity;
    private bool english;
    private double opacity = 1;
    internal bool ClickThrough { get; private set; }
    private bool thumbnail;
    private Point? dragStart;
    private Point? panStart;
    private double? pendingScale;
    private Point pendingPoint;
    private bool placementQueued;
    private (Point Relative, Point Screen)? zoomAnchor;
    private readonly DispatcherTimer feedback = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(150) };

    internal static BitmapSource Decode(byte[] png)
    {
        using var stream = new MemoryStream(png, writable: false);
        // A frozen BitmapFrame still points at its STA decoder. Detach the
        // pixels before a worker wraps them in another frozen conversion.
        var decoded = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        PictureTools.CheckSize(decoded.PixelWidth,decoded.PixelHeight);
        var frame = new WriteableBitmap(decoded);
        frame.Freeze();
        return frame;
    }

    internal CapturePin(BitmapSource image, Appearance style, Style buttons, Size area)
    {
        InitializeComponent();
        Resources[typeof(Button)] = buttons;
        Configure(style);
        Picture.Source = original = image;
        Fit(area);
        // WPF raises SizeChanged before SizeToContent has committed the
        // new HWND dimensions. Clamp against the final physical rectangle.
        SizeChanged += (_, _) => SchedulePlacement();
        PreviewKeyDown += (_, e) => e.Handled = HandleKey(e.Key, Keyboard.Modifiers);
        MouseMove += DragPin;
        MouseLeftButtonUp += (_, e) =>
        {
            if (panStart == null && dragStart is { } start && MoveFromGrip(e.GetPosition(this) - start)) KeepOnScreen();
            if (IsMouseCaptured) ReleaseMouseCapture();
        };
        LostMouseCapture += (_, _) => panStart = dragStart = null;
        feedback.Tick += (_, _) => ResetCopy();
        settle.Tick += (_, _) => FinishZoom();
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= RenderZoom;
            settle.Stop();
            feedback.Stop();
            Frame.ContextMenu.IsOpen = false;
            Frame.ContextMenu = null;
            Picture.Source = original = null;
        };
    }

    private void SchedulePlacement()
    {
        if (placementQueued) return;
        placementQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            placementQueued = false;
            KeepOnScreen();
        }));
    }

    // SizeToContent expands down and right from the thumbnail's position.
    // Keep the close and zoom buttons on the monitor where the pin started.
    private void KeepOnScreen()
    {
        if (!IsVisible || !Native.GetWindowRect(this.Handle(), out var r)) return;
        var work = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(r.Left, r.Top)).WorkingArea;
        int x = r.Left, y = r.Top;
        if (zoomAnchor is { } anchor)
        {
            zoomAnchor = null;
            // Scroll the clipped portion first. Only move the window by what
            // remains, keeping the same source pixel under the pointer.
            var point = new Point(anchor.Relative.X * Picture.ActualWidth, anchor.Relative.Y * Picture.ActualHeight);
            var delta = Picture.PointToScreen(point) - anchor.Screen;
            var dpi = VisualTreeHelper.GetDpi(Picture);
            static int Shift(double pixels, double dpi, double offset, double max, Action<double> scroll)
            {
                double value = Math.Clamp(offset + pixels / dpi, 0, max);
                if (Math.Abs(value - offset) >= .01) scroll(value);
                return (int)Math.Round(pixels - (value - offset) * dpi);
            }
            x -= Shift(delta.X, dpi.DpiScaleX, Viewport.HorizontalOffset, Viewport.ScrollableWidth, Viewport.ScrollToHorizontalOffset);
            y -= Shift(delta.Y, dpi.DpiScaleY, Viewport.VerticalOffset, Viewport.ScrollableHeight, Viewport.ScrollToVerticalOffset);
        }
        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - (r.Right - r.Left)));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - (r.Bottom - r.Top)));
        if (x != r.Left || y != r.Top) Native.SetWindowPos(this.Handle(), 0, x, y, 0, 0, 0x15);
    }

    internal void Configure(Appearance style)
    {
        Palette.Apply(this, style);
        english = style.English;
        Title = this.T("置顶贴图");
        ResetCopy();
        RestoreHint.Text = english ? "Click through · Restore from tray" : "点击穿透中 · 右击托盘恢复贴图";
        string guide = this.T("拖动移动，滚轮缩放，双击图片切换缩略图");
        AutomationProperties.SetHelpText(Picture, guide);
        AutomationProperties.SetHelpText(Grip, guide);
        AutomationProperties.SetName(Picture, Title);
        SymbolButtons.Set(Dismiss, "×", this.T("关闭贴图"));
        SymbolButtons.Set(Smaller, "−", this.T("缩小"));
        SymbolButtons.Set(Larger, "+", this.T("放大"));
        SymbolButtons.Set(More, "…", this.T("更多"));
        AutomationProperties.SetAcceleratorKey(Dismiss, "Esc");
        AutomationProperties.SetAcceleratorKey(CopyImage, "Ctrl+C");
        AutomationProperties.SetAcceleratorKey(Original, "Ctrl+0");
        if (Frame.ContextMenu is { } previous) previous.IsOpen = false;
        Frame.ContextMenu = BuildMenu();
        CaptureEditor.StyleMenu(Frame.ContextMenu, style);
        UpdateScale();
    }

    private void ResetCopy()
    {
        feedback.Stop();
        string title = this.T("复制截图");
        SymbolButtons.Set(CopyImage, "⧉", title);
        CopyImage.ToolTip = title + "  Ctrl+C";
        AutomationProperties.SetHelpText(CopyImage, title);
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize };
        MenuItem Add(string title, string gesture, Action run)
        {
            var item = new MenuItem { Header = title, InputGestureText = gesture };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
            return item;
        }
        Add(this.T("复制截图"), "Ctrl+C", () => HandleKey(Key.C, ModifierKeys.Control));
        Add(english ? "Copy and close" : "复制并关闭", "Ctrl+Shift+C", () => HandleKey(Key.C, ModifierKeys.Control | ModifierKeys.Shift));
        Add(this.T("保存 PNG…"), "Ctrl+S", () => SavePng());
        menu.Items.Add(new Separator());
        var larger = Add(this.T("放大"), "+", () => ScaleBy(1.2));
        var smaller = Add(this.T("缩小"), "−", () => ScaleBy(1 / 1.2));
        Add(this.T("原始大小"), "Ctrl+0", ActualSize);
        Add(english ? "Fit to screen" : "适应屏幕", "", () => Fit(ShapeLayout.WorkArea(this)));
        var thumb = Add(english ? "Thumbnail" : "缩略图", english ? "Double-click" : "双击", ToggleThumbnail);
        menu.Items.Add(new Separator());
        Add(english ? "Rotate 90° clockwise" : "顺时针旋转 90°", "R", () => Orient(Key.R));
        Add(english ? "Flip horizontally" : "水平翻转", "H", () => Orient(Key.H));
        Add(english ? "Flip vertically" : "垂直翻转", "V", () => Orient(Key.V));
        var reset = Add(english ? "Reset orientation" : "恢复原图方向", "", () => Orient(Key.None));
        menu.Items.Add(new Separator());
        var levels = new MenuItem { Header = english ? "Opacity" : "不透明度" };
        menu.Items.Add(levels);
        foreach (int percent in new[] { 100, 85, 65, 40 })
        {
            var level = new MenuItem { Header = $"{percent}%" };
            level.Click += (_, _) => Opacity = opacity = percent / 100d;
            levels.Items.Add(level);
            menu.Opened += (_, _) => level.IsChecked = opacity == percent / 100d;
        }
        Add(english ? "Click through (restore from tray)" : "点击穿透（从托盘恢复）", "", () => SetClickThrough(true));
        menu.Items.Add(new Separator());
        Add(this.T("关闭贴图"), "Esc", Close);
        menu.Opened += (_, _) =>
        {
            thumb.IsChecked = thumbnail;
            larger.IsEnabled = Larger.IsEnabled;
            smaller.IsEnabled = Smaller.IsEnabled;
            reset.IsEnabled = !orientation.IsIdentity;
        };
        menu.Closed += (_, _) =>
        {
            menu.ClearValue(ContextMenu.PlacementTargetProperty);
            menu.ClearValue(ContextMenu.PlacementProperty);
        };
        return menu;
    }

    private void MoreClick(object sender, RoutedEventArgs e)
    {
        var menu = Frame.ContextMenu;
        menu.PlacementTarget = More;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint hwnd, int index, int value);

    internal void SetClickThrough(bool value)
    {
        if (ClickThrough == value || this.Handle() == 0) return;
        const int exStyle = -20, passive = 0x20 | 0x08000000; // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE
        nint handle = this.Handle();
        int flags = GetWindowLongW(handle, exStyle);
        SetWindowLongW(handle, exStyle, value ? flags | passive : flags & ~passive);
        if ((GetWindowLongW(handle, exStyle) & passive) != (value ? passive : 0))
        {
            Report(english ? "Try again" : "请重试");
            return;
        }
        ClickThrough = value;
        Toolbar.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        RestoreHint.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        Opacity = value ? Math.Min(opacity, .65) : opacity;
    }

    private static double FitScale(BitmapSource image, ScrollViewer viewport) =>
        Math.Min(1, Math.Min(viewport.MaxWidth / image.PixelWidth, viewport.MaxHeight / image.PixelHeight));

    private void Fit(Size area)
    {
        FinishZoom();
        zoomAnchor = null;
        thumbnail = false;
        Viewport.MaxWidth = Math.Max(310, area.Width * .80);
        Viewport.MaxHeight = Math.Max(80, area.Height * .75);
        scale = FitScale((BitmapSource)Picture.Source, Viewport);
        minimumScale = Math.Min(.05, scale);
        UpdateScale();
    }

    private void ActualSize() => ScaleBy(1 / (pendingScale ?? scale));

    // Compose exact quarter turns/reflections and always derive the export
    // from the original, without accumulating resampling or decoder chains.
    private void Orient(Key key)
    {
        if (original == null) return;
        FinishZoom();
        zoomAnchor = null;
        Matrix next = orientation;
        switch (key)
        {
            case Key.R: next.Append(new Matrix(0, 1, -1, 0, 0, 0)); break;
            case Key.H: next.Scale(-1, 1); break;
            case Key.V: next.Scale(1, -1); break;
            default: next = Matrix.Identity; break;
        }
        try
        {
            BitmapSource image = original;
            if (!next.IsIdentity)
            {
                image = new TransformedBitmap(original, new MatrixTransform(next));
                image.Freeze();
            }
            orientation = next;
            Picture.Source = image;
            minimumScale = Math.Min(.05, FitScale(image, Viewport));
            scale = Math.Max(minimumScale, scale);
            UpdateScale();
            Viewport.ScrollToHome();
        }
        catch (Exception) { Report(english ? "Failed" : "处理失败"); }
    }

    internal void ScaleBy(double factor)
    {
        FinishZoom();
        zoomAnchor = null;
        double next = Math.Clamp(scale * factor, minimumScale, 4);
        if (!thumbnail && next == scale) return;
        thumbnail = false;
        scale = next;
        UpdateScale();
    }

    internal void ToggleThumbnail()
    {
        FinishZoom();
        zoomAnchor = null;
        thumbnail = !thumbnail;
        UpdateScale();
    }

    private void UpdateScale()
    {
        if (Picture.Source is not BitmapSource image) return;
        double display = thumbnail ? Math.Min(scale, Math.Min(196d / image.PixelWidth, 106d / image.PixelHeight)) : scale;
        Picture.Width = Math.Max(1, image.PixelWidth * display);
        Picture.Height = Math.Max(1, image.PixelHeight * display);
        Frame.MinWidth = thumbnail ? 210 : 322;
        More.Visibility = Smaller.Visibility = Larger.Visibility = thumbnail ? Visibility.Collapsed : Visibility.Visible;
        string hint = this.T(thumbnail ? "还原贴图" : "原始大小");
        if (thumbnail) SymbolButtons.Set(Original, "↩", hint);
        else
        {
            Original.MinWidth = 54;
            Original.ContentTemplate = null;
            Original.Content = (scale * 100).ToString(scale < .05 ? "0.#" : "0") + "%";
        }
        Original.ToolTip = hint;
        AutomationProperties.SetName(Original, hint);
        Smaller.IsEnabled = scale > minimumScale;
        Larger.IsEnabled = scale < 4;
    }

    private void Report(string message, bool success = false)
    {
        if (original == null) return;
        feedback.Stop();
        feedback.Start();
        SymbolButtons.Set(CopyImage, success ? "✓" : "!", this.T("复制截图"));
        CopyImage.ToolTip = message;
        AutomationProperties.SetHelpText(CopyImage, message);
    }

    private void SavePng(Func<BitmapSource, bool>? save = null)
    {
        if (Picture.Source is not BitmapSource image) return;
        try
        {
            if (save?.Invoke(image) ?? CaptureFiles.Save(this, image))
                Report(english ? "PNG saved" : "已保存 PNG", true);
        }
        catch (Exception) { Report(english ? "Save failed" : "保存失败"); }
    }

    internal bool Copy(Action<BitmapSource> write)
    {
        if (Picture.Source is not BitmapSource image) return false;
        try { write(image); }
        catch (Exception) { Report(this.T("剪贴板忙")); return false; }
        Report(this.T("已复制截图"), true);
        return true;
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, Action<BitmapSource>? write = null,
        Func<BitmapSource, bool>? save = null)
    {
        if (ClickThrough || original == null) return false;
        const ModifierKeys copyAndClose = ModifierKeys.Control | ModifierKeys.Shift;
        if (key == Key.Escape && modifiers == ModifierKeys.None) Close();
        else if (key == Key.S && modifiers == ModifierKeys.Control) SavePng(save);
        else if (key is Key.D0 or Key.NumPad0 && modifiers == ModifierKeys.Control) ActualSize();
        else if (key is Key.R or Key.H or Key.V && modifiers == ModifierKeys.None) Orient(key);
        else if (key is Key.OemPlus or Key.Add && modifiers is ModifierKeys.None or ModifierKeys.Shift) ScaleBy(1.2);
        else if (key is Key.OemMinus or Key.Subtract && modifiers == ModifierKeys.None) ScaleBy(1 / 1.2);
        else if (key == Key.C && modifiers is ModifierKeys.Control or copyAndClose)
        {
            if (Copy(write ?? CaptureFiles.CopyImage) && modifiers == copyAndClose) Close();
        }
        else return false;
        return true;
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || e.Handled) return;
        FinishZoom();
        zoomAnchor = null;
        if (sender == Picture && e.ClickCount == 2 && Keyboard.Modifiers == ModifierKeys.None)
            ToggleThumbnail();
        else if (CaptureMouse())
        {
            dragStart = e.GetPosition(this);
            panStart = sender == Picture && (Viewport.ScrollableWidth > 0 || Viewport.ScrollableHeight > 0)
                ? new Point(Viewport.HorizontalOffset, Viewport.VerticalOffset) : null;
        }
        e.Handled = true;
    }

    private void DragPin(object sender, MouseEventArgs e)
    {
        if (dragStart is not { } origin || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = e.GetPosition(this) - origin;
        if (panStart is { } offset)
        {
            Viewport.ScrollToHorizontalOffset(offset.X - delta.X);
            Viewport.ScrollToVerticalOffset(offset.Y - delta.Y);
            return;
        }
        if (!MoveFromGrip(delta)) return;
        ReleaseMouseCapture();
        if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
        KeepOnScreen();
    }

    // Hand off to the native move loop at the original grip. A fast flick
    // can already be many pixels away by the first MouseMove, or end first.
    private bool MoveFromGrip(Vector delta)
    {
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return false;
        dragStart = null;
        var dpi = VisualTreeHelper.GetDpi(this);
        if (Native.GetWindowRect(this.Handle(), out var r))
            Native.SetWindowPos(this.Handle(), 0, r.Left + (int)Math.Round(delta.X * dpi.DpiScaleX),
                r.Top + (int)Math.Round(delta.Y * dpi.DpiScaleY), 0, 0, 0x15);
        return true;
    }

    private void Zoom(object sender, MouseWheelEventArgs e)
    {
        QueueZoom(e.Delta, e.GetPosition(Picture));
        e.Handled = true;
    }

    internal void QueueZoom(int delta, Point point)
    {
        if (delta == 0 || !Picture.IsVisible || Picture.ActualWidth <= 0 || Picture.ActualHeight <= 0) return;
        double start = pendingScale ?? scale;
        double next = Math.Clamp(start * Math.Pow(1.2, delta / 120d), minimumScale, 4);
        if (start == next && !thumbnail) return;
        if (pendingScale == null) CompositionTarget.Rendering += RenderZoom;
        pendingScale = next;
        pendingPoint = point;
        if (!settle.IsEnabled) settle.Start();
    }

    private void RenderZoom(object? sender, EventArgs e)
    {
        if (pendingScale is not { } next) return;
        CompositionTarget.Rendering -= RenderZoom;
        pendingScale = null;
        if (Picture.IsVisible && Picture.ActualWidth > 0 && Picture.ActualHeight > 0)
            zoomAnchor = (new Point(pendingPoint.X / Picture.ActualWidth, pendingPoint.Y / Picture.ActualHeight),
                Picture.PointToScreen(pendingPoint));
        if (settle.IsEnabled) { settle.Stop(); settle.Start(); }
        RenderOptions.SetBitmapScalingMode(Picture, BitmapScalingMode.LowQuality);
        thumbnail = false;
        scale = next;
        UpdateScale();
        SchedulePlacement();
    }

    private void FinishZoom()
    {
        if (!settle.IsEnabled) return;
        settle.Stop();
        RenderZoom(null, EventArgs.Empty);
        RenderOptions.SetBitmapScalingMode(Picture, BitmapScalingMode.HighQuality);
    }

    private void SmallerClick(object sender, RoutedEventArgs e) => ScaleBy(1 / 1.2);
    private void OriginalClick(object sender, RoutedEventArgs e)
    {
        if (thumbnail) ToggleThumbnail();
        else ActualSize();
    }
    private void LargerClick(object sender, RoutedEventArgs e) => ScaleBy(1.2);
    private void CopyClick(object sender, RoutedEventArgs e) => Copy(CaptureFiles.CopyImage);
    private void DismissClick(object sender, RoutedEventArgs e) => Close();
}
