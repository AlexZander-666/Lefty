using System;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using D = System.Drawing;
using Forms = System.Windows.Forms;

namespace Luobi;

internal sealed class Snip : Window
{
    private readonly System.Windows.Shapes.Path shade = new()
        { Fill = new SolidColorBrush(Color.FromArgb(104, 0, 0, 0)), IsHitTestVisible = false };
    private readonly System.Windows.Shapes.Rectangle frame = new()
        { Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private Point? start;
    private D.Rectangle? result;

    internal Snip(D.Rectangle bounds, bool english = false)
    {
        Title = Ui.Translate("纸波纹 · 框选文字", english);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Transparent;
        Cursor = Cursors.Cross;
        var layer = new Canvas { Children = { frame } };
        var hint = new Border
        {
            Margin = new Thickness(12), Padding = new Thickness(14,9,14,9),
            Background = new SolidColorBrush(Color.FromRgb(32,32,32)),
            CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock { Text = Ui.Translate("拖动框选文字     ·     Esc 或右键取消", english), FontSize = 15, Foreground = Brushes.White }
        };
        Content = new Grid { Children = { shade, layer, hint } };
        SourceInitialized += (_, _) => Native.SetWindowPos(this.Handle(), -1, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0040);
        SizeChanged += (_, _) => shade.Data = new RectangleGeometry(new Rect(RenderSize));
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        MouseRightButtonDown += (_, _) => Close();
        MouseLeftButtonDown += (_, e) =>
        {
            hint.Visibility = Visibility.Collapsed;
            start = e.GetPosition(this);
            CaptureMouse();
        };
        MouseMove += (_, e) =>
        {
            if (start is not { } a) return;
            var r = new Rect(a, e.GetPosition(this));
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

    internal static D.Rectangle? Choose(bool english)
    {
        var snip = new Snip(Forms.SystemInformation.VirtualScreen, english);
        snip.ShowDialog();
        return snip.result;
    }

    internal static byte[] Read(D.Rectangle area)
    {
        if (area.Width > 5000 || area.Height > 5000)
            throw new InvalidOperationException("选区过大，请一次选择较少的内容。");
        using var image = new D.Bitmap(area.Width, area.Height, D.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = D.Graphics.FromImage(image))
            graphics.CopyFromScreen(area.Location, D.Point.Empty, area.Size);
        using var encoded = new MemoryStream();
        image.Save(encoded, ImageFormat.Png);
        return encoded.ToArray();
    }
}
