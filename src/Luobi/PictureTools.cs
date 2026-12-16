using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;

namespace Luobi;

internal static class PictureTools
{
    internal static void CheckSize(int width, int height)
    {
        if (width is < 1 or > 32767 || height is < 1 or > 32767 || (long)width * height > 24_000_000)
            throw new InvalidDataException();
    }

    internal static BitmapSource Blank(int width, int height) =>
        Paint(width, height, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0,0,width,height)));

    internal static BitmapSource TextCard(string text, Brush paper, Brush ink)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) throw new InvalidDataException();
        var card = new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface("Segoe UI, Microsoft YaHei UI"),18,ink,1) { MaxTextWidth = 480 };
        if (card.Height > 6000) throw new InvalidDataException();
        int width = Math.Max(180,(int)Math.Ceiling(card.Width)+32), height = (int)Math.Ceiling(card.Height)+32;
        return Paint(width,height,dc =>
        {
            dc.DrawRectangle(paper,null,new Rect(0,0,width,height));
            dc.DrawText(card,new Point(16,16));
        });
    }

    internal static BitmapSource Paint(int width, int height, Action<DrawingContext> draw)
    {
        CheckSize(width,height);
        var layer = new DrawingVisual();
        using (var context = layer.RenderOpen()) draw(context);
        var result = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        result.Render(layer);
        result.Freeze();
        return result;
    }

    private static Int32Rect Region(BitmapSource source, Rect bounds)
    {
        bounds.Intersect(new Rect(0,0,source.PixelWidth,source.PixelHeight));
        if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1) throw new InvalidDataException();
        int x = (int)bounds.Left, y = (int)bounds.Top;
        return new Int32Rect(x,y,(int)Math.Ceiling(bounds.Right)-x,(int)Math.Ceiling(bounds.Bottom)-y);
    }

    internal static BitmapSource Crop(BitmapSource source, Rect bounds)
    {
        var region = Region(source,bounds);
        // Detach the crop from both the original image and any decoder metadata.
        var pixels = new WriteableBitmap(new CroppedBitmap(source,region));
        pixels.Freeze();
        return pixels;
    }

    internal static Color ColorAt(BitmapSource source, int x, int y)
    {
        var pixel = new byte[4];
        var bgra = new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        bgra.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
        return Color.FromRgb(pixel[2],pixel[1],pixel[0]);
    }

    internal static string? DecodeQr(BitmapSource source)
    {
        CheckSize(source.PixelWidth,source.PixelHeight);
        var gray = new FormatConvertedBitmap(source,PixelFormats.Gray8,null,0);
        var buffer = new byte[gray.PixelWidth * gray.PixelHeight];
        try
        {
            gray.CopyPixels(buffer,gray.PixelWidth,0);
            var reader = new BarcodeReaderGeneric { AutoRotate = true };
            reader.Options.PossibleFormats = new[] { BarcodeFormat.QR_CODE };
            reader.Options.TryHarder = true;
            reader.Options.TryInverted = true;
            return reader.Decode(buffer,gray.PixelWidth,gray.PixelHeight,RGBLuminanceSource.BitmapFormat.Gray8)?.Text;
        }
        finally { Array.Clear(buffer); }
    }

    // DrawingVisual doesn't apply the FrameworkElement scaling property.
    // Set its visual scaling mode directly so the mosaic stays blocky.
    private sealed class TileVisual : DrawingVisual
    {
        internal TileVisual(bool soft) =>
            VisualBitmapScalingMode = soft ? BitmapScalingMode.Linear : BitmapScalingMode.NearestNeighbor;
    }

    // Average each tile. Interpolate the smaller image for soft focus or expand
    // with nearest-neighbor sampling for mosaic. Only Mask is meant for redaction.
    internal static BitmapSource Obscure(BitmapSource source, Rect bounds, int step, bool soft)
    {
        var region = Region(source,bounds);
        int w = region.Width, h = region.Height;
        var bgra = new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int cols = (w+step-1)/step, rows = (h+step-1)/step;
        int stride = w*4;
        var strip = new byte[checked(Math.Min(h,step)*stride)];
        var pixels = new byte[cols*rows*4];
        for (int y = 0; y < h; y += step)
        {
            int dy = Math.Min(step,h-y);
            bgra.CopyPixels(new Int32Rect(region.X,region.Y+y,w,dy),strip,stride,0);
            for (int x = 0; x < w; x += step)
            {
                int dx = Math.Min(step,w-x), index = ((y/step)*cols + x/step)*4;
                int blue = 0, green = 0, red = 0;
                for (int row = 0; row < dy; row++)
                for (int i = row*stride+x*4; i < row*stride+(x+dx)*4; i += 4)
                {
                    blue += strip[i];
                    green += strip[i+1];
                    red += strip[i+2];
                }
                int count = dx*dy;
                pixels[index] = (byte)(blue/count);
                pixels[index+1] = (byte)(green/count);
                pixels[index+2] = (byte)(red/count);
                pixels[index+3] = 255;
            }
        }
        Array.Clear(strip);
        var small = BitmapSource.Create(cols,rows,96,96,PixelFormats.Bgra32,null,pixels,cols*4);
        small.Freeze();
        var visual = new TileVisual(soft);
        // A partial tile must be clipped at the edge, not scaled to the same
        // width as a full tile. Otherwise even a one-pixel remainder can
        // displace several pixels from every preceding tile.
        using (var dc = visual.RenderOpen())
            dc.DrawImage(small,new Rect(0,0,soft ? w : cols*step,soft ? h : rows*step));
        var bitmap = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}

internal enum MarkKind { Pen, Arrow, Rectangle, Ellipse, Text, Number, Highlight, Mask, Mosaic, Blur }

internal sealed record CaptureMark(MarkKind Kind, Color Color, double Size, IList<Point> Points, string Text)
{
    internal bool HasExtent
    {
        get
        {
            var delta = Points[^1] - Points[0];
            return Kind switch
            {
                MarkKind.Text => !string.IsNullOrWhiteSpace(Text),
                MarkKind.Pen or MarkKind.Number => true,
                MarkKind.Arrow => delta.LengthSquared >= 1,
                _ => Math.Abs(delta.X) >= 1 && Math.Abs(delta.Y) >= 1
            };
        }
    }

    internal static FormattedText LabelText(string text, double size, Brush brush, double width) =>
        new(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface("Segoe UI, Microsoft YaHei UI"),14+size*2,brush,1)
            { MaxTextWidth = width > 0 ? Math.Max(1,width-10) : 0, Trimming = TextTrimming.None };

    internal void Draw(DrawingContext dc, bool preview = false, System.Windows.Size canvas = default)
    {
        var a = Points[0];
        var b = Points[^1];
        var rect = new Rect(a,b);
        var brush = new SolidColorBrush(Color);
        var pen = new Pen(brush,Size) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        switch (Kind)
        {
            case MarkKind.Pen:
                if (Points.Count == 1) { dc.DrawEllipse(brush,null,a,Size/2,Size/2); break; }
                var geometry = new StreamGeometry();
                using (var path = geometry.Open())
                {
                    path.BeginFigure(a,false,false);
                    path.PolyLineTo(Points,true,false);
                }
                dc.DrawGeometry(null,pen,geometry);
                break;
            case MarkKind.Arrow:
                Vector v = a-b;
                if (v.Length < 1) return;
                v *= Math.Min(.55,(10+Size*2)/v.Length);
                Vector wing = new(-v.Y*.47,v.X*.47);
                dc.DrawLine(pen,a,b);
                dc.DrawLine(pen,b,b+v+wing);
                dc.DrawLine(pen,b,b+v-wing);
                break;
            case MarkKind.Rectangle: dc.DrawRectangle(null,pen,rect); break;
            case MarkKind.Ellipse: dc.DrawEllipse(null,pen,rect.TopLeft+(rect.BottomRight-rect.TopLeft)/2,rect.Width/2,rect.Height/2); break;
            case MarkKind.Mask:
                dc.DrawRectangle(Brushes.Black,null,new Rect(
                    new Point(Math.Floor(rect.Left),Math.Floor(rect.Top)),
                    new Point(Math.Ceiling(rect.Right),Math.Ceiling(rect.Bottom))));
                break;
            case MarkKind.Highlight:
                dc.PushOpacity(.35);
                dc.DrawRectangle(brush,null,rect);
                dc.Pop();
                break;
            case MarkKind.Text:
            case MarkKind.Number:
                bool number = Kind == MarkKind.Number;
                var text = LabelText(Text,Size,number ? new SolidColorBrush(Palette.OnAccent(Color)) : brush,
                    number ? 0 : canvas.Width);
                if (number)
                {
                    double radius = Math.Max(text.Width,text.Height)*.65;
                    double Center(double p, double length) => length < 2*radius
                        ? length/2 : Math.Clamp(p,radius,length-radius);
                    a = new Point(Center(a.X,canvas.Width),Center(a.Y,canvas.Height));
                    dc.DrawEllipse(brush,null,a,radius,radius);
                    a -= new Vector(text.Width/2,text.Height/2);
                }
                else
                {
                    a.X = Math.Clamp(a.X,0,Math.Max(0,canvas.Width-text.WidthIncludingTrailingWhitespace));
                    a.Y = Math.Clamp(a.Y,0,Math.Max(0,canvas.Height-text.Height));
                }
                dc.DrawText(text,a);
                break;
            default:
                if (preview) dc.DrawRectangle(null,pen,rect);
                break;
        }
    }
}

// Vector edits share one immutable source. Raster changes (crop, composite,
// mosaic) have a separate memory budget, so a long capture cannot multiply
// into an unbounded sequence of full-size bitmaps.
internal sealed class CaptureHistory(BitmapSource initial)
{
    private sealed record State(BitmapSource Image, CaptureMark[] Marks, int Number);
    private readonly List<State> states = new() { new(initial,Array.Empty<CaptureMark>(),1) };
    private int index;
    private State Current => states[index];
    internal BitmapSource BaseImage => Current.Image;
    internal void DrawMarks(DrawingContext dc)
    {
        DrawMarks(dc,Current.Image,Current.Marks);
    }
    private static void DrawMarks(DrawingContext dc, BitmapSource source, CaptureMark[] marks)
    {
        var canvas = new Size(source.PixelWidth,source.PixelHeight);
        foreach (var mark in marks) mark.Draw(dc,canvas:canvas);
    }
    internal bool CanUndo => index > 0;
    internal bool CanRedo => index+1 < states.Count;
    internal int NextNumber => Current.Number;
    internal void Undo() { if (CanUndo) index--; }
    internal void Redo() { if (CanRedo) index++; }

    private void Push(State next)
    {
        states.RemoveRange(index+1, states.Count-index-1);
        states.Add(next);
        index++;
        while (states.Count > 65 || states.Select(s => s.Image).Distinct().Sum(b => (long)b.PixelWidth*b.PixelHeight) > 48_000_000)
        {
            states.RemoveAt(0);
            index--;
        }
    }

    internal void Replace(BitmapSource image)
    {
        PictureTools.CheckSize(image.PixelWidth,image.PixelHeight);
        Push(new State(image,Array.Empty<CaptureMark>(),NextNumber));
    }

    internal bool Mark(CaptureMark mark)
    {
        if (!mark.HasExtent) return false;
        if (mark.Kind is MarkKind.Mosaic or MarkKind.Blur)
        {
            var bounds = new Rect(mark.Points[0],mark.Points[^1]);
            var image = Render();
            var patch = PictureTools.Obscure(image,bounds,6+(int)mark.Size*2,mark.Kind == MarkKind.Blur);
            Replace(PictureTools.Paint(image.PixelWidth,image.PixelHeight,dc =>
            {
                dc.DrawImage(image,new Rect(0,0,image.PixelWidth,image.PixelHeight));
                dc.DrawImage(patch,new Rect((int)bounds.X,(int)bounds.Y,patch.PixelWidth,patch.PixelHeight));
            }));
            return true;
        }
        if (mark.Kind == MarkKind.Pen)
            mark = mark with { Points = SnowStroke.Filter(mark.Points as Point[] ?? mark.Points.ToArray()) };
        var marks = Current.Marks.Append(mark).ToArray();
        if (marks.Length >= 128) Push(new State(Render(Current.Image,marks),Array.Empty<CaptureMark>(),NextNumber + (mark.Kind == MarkKind.Number ? 1 : 0)));
        else Push(new State(Current.Image,marks,NextNumber + (mark.Kind == MarkKind.Number ? 1 : 0)));
        return true;
    }

    internal BitmapSource Render() => Render(Current.Image,Current.Marks);

    private static BitmapSource Render(BitmapSource source, CaptureMark[] marks) =>
        marks.Length == 0 ? source : PictureTools.Paint(source.PixelWidth,source.PixelHeight,dc =>
        {
            dc.DrawImage(source,new Rect(0,0,source.PixelWidth,source.PixelHeight));
            DrawMarks(dc,source,marks);
        });
}
