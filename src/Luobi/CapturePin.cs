using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
    private readonly double minimumScale;
    private bool thumbnail;
    private Point? dragStart;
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
        Picture.Source = image;
        Viewport.MaxWidth = Math.Max(310, area.Width * .80);
        Viewport.MaxHeight = Math.Max(80, area.Height * .75);
        scale = Math.Min(1, Math.Min(Viewport.MaxWidth / image.PixelWidth, Viewport.MaxHeight / image.PixelHeight));
        minimumScale = Math.Min(.05, scale);
        UpdateScale();
        // WPF raises SizeChanged before SizeToContent has committed the
        // new HWND dimensions. Clamp against the final physical rectangle.
        SizeChanged += (_, _) => SchedulePlacement();
        PreviewKeyDown += (_, e) => e.Handled = HandleKey(e.Key, Keyboard.Modifiers);
        MouseMove += DragPin;
        MouseLeftButtonUp += (_, e) =>
        {
            if (dragStart is { } start && MoveFromGrip(e.GetPosition(this) - start)) KeepOnScreen();
            if (IsMouseCaptured) ReleaseMouseCapture();
        };
        LostMouseCapture += (_, _) => dragStart = null;
        feedback.Tick += (_, _) => { feedback.Stop(); CopyImage.Content = this.T("复制截图"); };
        settle.Tick += (_, _) => FinishZoom();
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= RenderZoom;
            settle.Stop();
            feedback.Stop();
            Picture.Source = null;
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
        Title = this.T("置顶贴图");
        CopyImage.Content = this.T("复制截图");
        string guide = this.T("拖动移动，滚轮缩放，双击图片切换缩略图");
        AutomationProperties.SetHelpText(Picture, guide);
        AutomationProperties.SetHelpText(Grip, guide);
        AutomationProperties.SetName(Picture, Title);
        AutomationProperties.SetName(Dismiss, this.T("关闭贴图"));
        void Label(Button button, string text)
        {
            button.ToolTip = this.T(text);
            AutomationProperties.SetName(button, this.T(text));
        }
        Label(Smaller, "缩小");
        Label(Larger, "放大");
        UpdateScale();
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
        Smaller.Visibility = Larger.Visibility = thumbnail ? Visibility.Collapsed : Visibility.Visible;
        Original.Content = thumbnail ? this.T("还原") : (scale * 100).ToString(scale < .05 ? "0.#" : "0") + "%";
        string hint = this.T(thumbnail ? "还原贴图" : "原始大小");
        Original.ToolTip = hint;
        AutomationProperties.SetName(Original, hint);
        Smaller.IsEnabled = scale > minimumScale;
        Larger.IsEnabled = scale < 4;
    }

    internal bool Copy(Action<BitmapSource> write)
    {
        if (Picture.Source is not BitmapSource image) return false;
        feedback.Stop();
        feedback.Start();
        try { write(image); }
        catch (Exception) { CopyImage.Content = this.T("剪贴板忙"); return false; }
        CopyImage.Content = this.T("已复制截图");
        return true;
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, Action<BitmapSource>? write = null)
    {
        const ModifierKeys copyAndClose = ModifierKeys.Control | ModifierKeys.Shift;
        if (key == Key.Escape && modifiers == ModifierKeys.None) Close();
        else if (key == Key.C && modifiers is ModifierKeys.Control or copyAndClose)
        {
            if (Copy(write ?? Clipboard.SetImage) && modifiers == copyAndClose) Close();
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
        else if (CaptureMouse()) dragStart = e.GetPosition(this);
        e.Handled = true;
    }

    private void DragPin(object sender, MouseEventArgs e)
    {
        if (dragStart is not { } origin || e.LeftButton != MouseButtonState.Pressed) return;
        if (!MoveFromGrip(e.GetPosition(this) - origin)) return;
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
        else ScaleBy(1 / (pendingScale ?? scale));
    }
    private void LargerClick(object sender, RoutedEventArgs e) => ScaleBy(1.2);
    private void CopyClick(object sender, RoutedEventArgs e) => Copy(Clipboard.SetImage);
    private void DismissClick(object sender, RoutedEventArgs e) => Close();
}
