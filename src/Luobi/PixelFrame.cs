using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Luobi;

// A stepped chrome layer, independent of the content and its input region.
// The shadow is one flat silhouette, so editor and scroll updates don't
// require a blur pass or a cached bitmap of the entire window.
internal sealed class PixelFrame : Border
{
    private static readonly Brush Shadow = Solid(78,0);
    private static readonly Brush Rim = Solid(52,110);
    private static readonly Brush Shine = Solid(52,255);
    public bool Raised { get; set; } = true;

    public PixelFrame()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
    }

    private static Brush Solid(byte alpha,byte value)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha,value,value,value));
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 24 || h < 24) { base.OnRender(dc); return; }
        double s = Math.Min(4, Math.Floor(Math.Min(w,h) / 9));
        // Five bands per layer. Snap the shared edges once for fractional DPI.
        var dpi = VisualTreeHelper.GetDpi(this);
        double X(double x) => Math.Round(x*dpi.DpiScaleX)/dpi.DpiScaleX;
        double Y(double y) => Math.Round(y*dpi.DpiScaleY)/dpi.DpiScaleY;
        void Box(Brush? brush,double x1,double y1,double x2,double y2)
        {
            dc.DrawRectangle(brush,null,new Rect(new Point(X(x1),Y(y1)),new Point(X(x2),Y(y2))));
        }
        void Layer(Brush? brush,double inset,double dx=0,double dy=0)
        {
            if (brush == null) return;
            double l = dx+inset, r = dx+w-inset, t = dy+inset, b = dy+h-inset;
            Box(brush,l+2*s,t,r-2*s,t+s);
            Box(brush,l+s,t+s,r-s,t+2*s);
            Box(brush,l,t+2*s,r,b-2*s);
            Box(brush,l+s,b-2*s,r-s,b-s);
            Box(brush,l+2*s,b-s,r-2*s,b);
        }
        if (Raised) Layer(Shadow,0,4,4);
        if (BorderBrush != null && Background != null)
        {
            Layer(BorderBrush,0);
            Layer(Background,2);
        }
        else Layer(Background,0);
        Box(Shine,2*s+2,2,w-2*s-2,4);
        Box(Rim,2*s+2,h-5,w-2*s-2,h-2);
        Box(Rim,w-5,2*s+2,w-2,h-2*s-2);
    }
}
