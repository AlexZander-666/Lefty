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

internal enum CaptureMode { Region, Window, Monitor, Delay, Scroll, Record }
internal readonly record struct CaptureArea(D.Rectangle Area, CaptureMode Mode);

internal sealed class Snip : Window
{
    private readonly System.Windows.Shapes.Path shade = new()
        { Fill = new SolidColorBrush(Color.FromArgb(104, 0, 0, 0)), IsHitTestVisible = false };
    private readonly System.Windows.Shapes.Rectangle frame = new()
        { Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private Point? start;
    private D.Rectangle? result;
    private CaptureMode mode;
    internal CaptureMode SelectedMode => mode;
    private readonly D.Rectangle bounds;

    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Native.WinRect value, int size);

    // Inspect only on explicit window selection. No titles or contents are read.
    private D.Rectangle? WindowAt(D.Point cursor)
    {
        var window = this.Handle();
        for (int i = 0; i < 512 && (window = GetWindow(window,2)) != 0; i++)
        {
            if (!IsWindowVisible(window) || IsIconic(window) || Native.IsOurWindow(window)) continue;
            if (DwmGetWindowAttribute(window,14,out var cloaked,4) == 0 && cloaked.Left != 0) continue;
            if (DwmGetWindowAttribute(window,9,out var r,16) != 0 && !Native.GetWindowRect(window,out r)) continue;
            var rect = D.Rectangle.Intersect(D.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom),bounds);
            if (rect.Contains(cursor) && rect.Width >= 6 && rect.Height >= 6) return rect;
        }
        return null;
    }

    internal Snip(D.Rectangle bounds, bool english = false, CaptureMode initial = CaptureMode.Region)
    {
        this.bounds = bounds;
        Title = Ui.Translate("纸波纹 · 框选区域", english);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        // A zero-alpha hole in a layered window passes pointer events through
        // to the application being selected. Keep the preview clickable.
        Background = new SolidColorBrush(Color.FromArgb(1,0,0,0));
        Cursor = Cursors.Cross;
        var layer = new Canvas { Children = { frame } };
        var options = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var prompt = new TextBlock { Foreground = Brushes.White, Margin = new Thickness(4,0,4,7),
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var hint = new Border
        {
            Margin = new Thickness(12), Padding = new Thickness(14,9,14,9),
            Background = new SolidColorBrush(Color.FromRgb(32,32,32)),
            CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new StackPanel { Children = { prompt,options } }
        };
        string L(string zh,string en) => english ? en : zh;
        void ChooseMode(CaptureMode next)
        {
            mode = next;
            result = null;
            frame.Width = frame.Height = 0;
            shade.Data = new RectangleGeometry(new Rect(RenderSize));
            prompt.Text = (mode switch
            {
                CaptureMode.Window => L("移动鼠标并单击窗口的可见区域","Move and click to capture visible window bounds"),
                CaptureMode.Monitor => L("单击要截取的屏幕","Click the monitor to capture"),
                CaptureMode.Delay => L("框选后 3 秒截图","Drag to capture after 3 seconds"),
                CaptureMode.Scroll => L("框选滚动内容，避开固定栏","Drag over scrolling content, excluding fixed bars"),
                CaptureMode.Record => L("框选录屏区域，下一步确认","Drag a recording region, then confirm"),
                _ => L("拖动框选文字或图片","Drag over text or an image")
            }) + L("    ·    H 隐藏工具栏    ·    Esc 或右键取消","    ·    H hide toolbar    ·    Esc or right-click to cancel");
            foreach (Button item in options.Children)
            {
                bool active = (CaptureMode)item.Tag == next;
                item.Background = active ? Brushes.White : Brushes.DimGray;
                item.Foreground = active ? Brushes.Black : Brushes.White;
            }
        }
        void Add(CaptureMode type,string title)
        {
            var button = new Button { Tag = type, Content = title, BorderThickness = new Thickness(0),
                Padding = new Thickness(10,6,10,6), Margin = new Thickness(2), Cursor = Cursors.Hand };
            button.Click += (_,_) => ChooseMode(type);
            options.Children.Add(button);
        }
        Add(CaptureMode.Region,L("区域 A","Area A"));
        Add(CaptureMode.Window,L("窗口 W","Window W"));
        Add(CaptureMode.Monitor,L("屏幕 F","Screen F"));
        Add(CaptureMode.Delay,L("延时 D","Delay D"));
        Add(CaptureMode.Scroll,L("长图 S","Scroll S"));
        Add(CaptureMode.Record,L("录屏 R","Record R"));
        ChooseMode(initial);
        Content = new Grid { Children = { shade, layer, hint } };
        SourceInitialized += (_, _) => Native.SetWindowPos(this.Handle(), -1, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0040);
        Loaded += (_,_) =>
        {
            if (!Native.GetCursorPos(out var cursor) || !bounds.Contains(cursor)) return;
            var monitor = D.Rectangle.Intersect(bounds,Forms.Screen.FromPoint(cursor).Bounds);
            Point tl = PointFromScreen(new Point(monitor.Left,monitor.Top));
            Point br = PointFromScreen(new Point(monitor.Right,monitor.Bottom));
            hint.Margin = new Thickness(Math.Max(0,tl.X)+12,Math.Max(0,tl.Y)+12,
                Math.Max(0,ActualWidth-br.X)+12,12);
        };
        SizeChanged += (_, _) => shade.Data = new RectangleGeometry(new Rect(RenderSize));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { result = null; Close(); return; }
            if (start != null || Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.H)
            {
                hint.Visibility = hint.IsVisible ? Visibility.Hidden : Visibility.Visible;
                e.Handled = true;
                return;
            }
            CaptureMode? next = e.Key switch
            {
                Key.A => CaptureMode.Region, Key.W => CaptureMode.Window, Key.F => CaptureMode.Monitor,
                Key.D => CaptureMode.Delay, Key.S => CaptureMode.Scroll, Key.R => CaptureMode.Record, _ => null
            };
            if (next != null) { ChooseMode(next.Value); e.Handled = true; }
        };
        MouseRightButtonDown += (_, _) => { result = null; Close(); };
        D.Rectangle? Target()
        {
            if (!Native.GetCursorPos(out var cursor)) return null;
            return mode == CaptureMode.Monitor ? Forms.Screen.FromPoint(cursor).Bounds : WindowAt(cursor);
        }
        MouseLeftButtonDown += (_, e) =>
        {
            if (hint.IsMouseOver) return;
            if (mode is CaptureMode.Window or CaptureMode.Monitor)
            {
                result = Target();
                if (result != null) Close();
                return;
            }
            hint.Visibility = Visibility.Hidden;
            start = e.GetPosition(this);
            CaptureMouse();
        };
        MouseMove += (_, e) =>
        {
            Rect r;
            if (start is { } a) r = new Rect(a,e.GetPosition(this));
            else if (mode is CaptureMode.Window or CaptureMode.Monitor)
            {
                if (Target() is not { } rect)
                {
                    frame.Width = frame.Height = 0;
                    shade.Data = new RectangleGeometry(new Rect(RenderSize));
                    return;
                }
                r = new Rect(PointFromScreen(new Point(rect.Left,rect.Top)),PointFromScreen(new Point(rect.Right,rect.Bottom)));
            }
            else return;
            Canvas.SetLeft(frame, r.Left); Canvas.SetTop(frame, r.Top);
            frame.Width = r.Width; frame.Height = r.Height;
            shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(RenderSize)), new RectangleGeometry(r));
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (start is not { } a) return;
            ReleaseMouseCapture();
            result = Normalize(PointToScreen(a), PointToScreen(e.GetPosition(this)), bounds);
            Close();
        };
    }

    internal static D.Rectangle? Normalize(Point a, Point b, D.Rectangle bounds)
    {
        var r = D.Rectangle.FromLTRB((int)Math.Min(a.X,b.X), (int)Math.Min(a.Y,b.Y),
            (int)Math.Max(a.X,b.X), (int)Math.Max(a.Y,b.Y));
        r.Intersect(bounds);
        return r.Width < 6 || r.Height < 6 ? null : r;
    }

    internal static CaptureArea? Choose(bool english, CaptureMode initial)
    {
        var snip = new Snip(Forms.SystemInformation.VirtualScreen, english, initial);
        snip.ShowDialog();
        return snip.result is { } rect ? new CaptureArea(rect,snip.mode) : null;
    }

    internal static BitmapSource Read(D.Rectangle area)
    {
        if (area.Width > 32767 || area.Height > 32767 || (long)area.Width*area.Height > 24_000_000)
            throw new InvalidOperationException("选区过大，请一次选择较少的内容。");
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
