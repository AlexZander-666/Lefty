using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D = System.Drawing;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckThanksAnimation(Desk desk)
    {
        new System.Windows.Interop.WindowInteropHelper(desk).EnsureHandle();
        foreach (bool english in new[] { false, true })
        {
            var tip = new TipWindow(desk, Appearance.Default with { English = english, Dark = english });
            try
            {
                // Only render the header. No QR images, system input or actual payment.
                var view = (FrameworkElement)tip.Content;
                var size = new Size(390,550);
                view.Measure(size);
                view.Arrange(new Rect(size));
                tip.PlayThanks();
                Expect(tip.HeartField.Children.Count == 6 && tip.Thanks.HasAnimatedProperties,
                    "one opening starts a single heart and five sparks");
                for (int i = 0; i < 2; i++)
                {
                    await Task.Delay(i == 0 ? 365 : 715);
                    view.UpdateLayout();
                    if (snapshots == null) continue;
                    var bitmap = new RenderTargetBitmap(390,86,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    CaptureFiles.SaveTo(Path.Combine(snapshots,$"thanks-{english}-{i}.png"),bitmap);
                }
                Expect(tip.HeartField.Children.Count == 1 && tip.Thanks.Opacity == 1,
                    "sparks retire and the greeting stays visible");
            }
            finally { tip.Close(); }
        }
    }

    private static async Task CheckMarkupOutput()
    {
        var bounds = new D.Rectangle(20,20,1300,640);
        var area = new D.Rectangle(390,110,730,350);
        var neutral = FrozenDesktop.Capture(bounds, r =>
        {
            var buffer = new byte[r.Width * r.Height * 3];
            Array.Fill(buffer, (byte)128);
            var bitmap = BitmapSource.Create(r.Width,r.Height,96,96,PixelFormats.Bgr24,null,buffer,r.Width * 3);
            bitmap.Freeze();
            return bitmap;
        });
        var grayscale = new Snip(bounds, false, frozenPreview:true) { Opacity = 0, ShowActivated = false };
        try
        {
            await grayscale.PreparePreview(CaptureMode.Region,Task.FromResult(neutral));
            grayscale.Show();
            grayscale.SelectArea(area);
            grayscale.HandleKey(Key.T);
            var label = grayscale.ActiveMarkup!;
            var canvas = ((Grid)grayscale.Content).Children.OfType<Canvas>().Single();
            var toolbar = (WrapPanel)canvas.Children.OfType<Border>().Single().Child;
            var palette = toolbar.Children.OfType<Button>().Single(b => b.Tag is Key.I);
            var swatches = palette.ContextMenu!.Items.OfType<MenuItem>().Where(i => i.Icon is System.Windows.Shapes.Ellipse).ToArray();
            void Pick(Color value) => swatches.Single(i => i.Icon is System.Windows.Shapes.Ellipse
                { Fill: SolidColorBrush b } && b.Color == value).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            void Tool(MarkKind kind) => toolbar.Children.OfType<Button>().Single(b => Equals(b.Tag,kind))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(swatches.Length == SnipMarkup.InkPalette.Length && label.Ink == SnipMarkup.DefaultInk,
                "the color indicator starts red and the complete palette is selectable");
            Pick(Colors.DodgerBlue);
            Tool(MarkKind.Highlight);
            Expect(label.Ink == Colors.Gold, "the highlighter has its own yellow preset");
            Pick(Colors.SpringGreen);
            Tool(MarkKind.Text);
            Expect(label.Ink == Colors.DodgerBlue, "returning to text restores the previous drawing color");
            Tool(MarkKind.Highlight);
            Expect(label.Ink == Colors.SpringGreen, "custom highlighter color survives switching tools");
            Tool(MarkKind.Text);
            Pick(Colors.Black);
            label.Begin(new Point(100,70));
            label.Label.Text = "左助 Lefty";
            label.Label.Select(0,2);
            grayscale.UpdateLayout();
            var view = (FrameworkElement)grayscale.Content;
            var bitmap = new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(view);
            var buffer = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(buffer,bitmap.PixelWidth*4,0);
            int colored = 0, ink = 0;
            for (int i = 0; i < buffer.Length; i += 4)
            {
                if (buffer[i] != buffer[i+1] || buffer[i+1] != buffer[i+2]) colored++;
                if (buffer[i] < 48 && buffer[i+3] == 255) ink++;
            }
            if (snapshots != null) CaptureFiles.SaveTo(Path.Combine(snapshots,"selection-neutral.png"),bitmap);
            Expect(label.Label.IsVisible && ink > 100 && colored == 0,
                $"every rendered pixel of the selection, text field, handles and toolbar is neutral with black ink ({colored} chromatic pixels)");
        }
        finally { grayscale.Close(); }
        var desktop = FrozenDesktop.Capture(bounds, r =>
        {
            var bytes = new byte[r.Width*r.Height*3];
            for (int i = 0; i < bytes.Length; i += 3)
            {
                int x = i / 3 % r.Width;
                bytes[i] = (byte)(x is >= 660 and < 820 ? 55 + (x % 8) * 20 : 60 + x / 16);
                bytes[i + 1] = 56;
                bytes[i + 2] = 47;
            }
            var pixels = BitmapSource.Create(r.Width,r.Height,96,96,PixelFormats.Bgr24,null,bytes,r.Width*3);
            pixels.Freeze();
            return pixels;
        });
        foreach (bool en in new[] { false,true })
        {
            var glass = new Snip(bounds,en,frozenPreview:true) { Opacity = 0, ShowActivated = false };
            try
            {
                await glass.PreparePreview(CaptureMode.Region,Task.FromResult(desktop));
                glass.Show();
                glass.SelectArea(area);
                glass.HandleKey(Key.M);
                var mark = glass.ActiveMarkup!;
                mark.Begin(new Point(290,125));
                mark.End(new Point(450,186));
                glass.HandleKey(Key.T);
                mark.Begin(new Point(110,78));
                mark.Label.Text = en ? "Project notes" : "项目笔记";
                glass.UpdateLayout();
                Expect(glass.HandleKey(Key.Escape,repeat:true) && glass.IsVisible,
                    "holding Escape after leaving a label does not dismiss the screenshot");
                if (snapshots != null)
                {
                    var view = (FrameworkElement)glass.Content;
                    var bitmap = new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    CaptureFiles.SaveTo(Path.Combine(snapshots,en ? "typing-en.png" : "typing-zh.png"),bitmap);
                }
                glass.HandleKey(Key.S);
                Expect(glass.IsVisible && glass.Selection == area && glass.Choice == null,
                    "a mode switch never drops pending markup");
                BitmapSource? saved = null;
                glass.SaveSelection(picture => { saved = picture; return false; });
                Expect(glass.IsVisible && saved is { PixelWidth: 730, PixelHeight: 350 } &&
                    PictureTools.ColorAt(saved,304,130) != PictureTools.ColorAt(desktop.Crop(area),304,130),
                    "cancelled PNG export keeps the edited region open at native resolution");
                mark.Select(MarkKind.Arrow);
                mark.Begin(new Point(260,204));
                mark.End(new Point(164,123));
                glass.UpdateLayout();
                if (snapshots != null)
                {
                    var view = (FrameworkElement)glass.Content;
                    var bitmap = new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    CaptureFiles.SaveTo(Path.Combine(snapshots,en ? "inline-en.png" : "inline-zh.png"),bitmap);
                }
                if (!en)
                {
                    glass.HandleKey(Key.C);
                    Expect(glass.Choice?.Frozen is { } image && image.PixelWidth == area.Width &&
                        PictureTools.ColorAt(image,212,164) == SnipMarkup.DefaultInk &&
                        PictureTools.ColorAt(image,8,8) == PictureTools.ColorAt(desktop.Crop(area),8,8),
                        "copy combines red annotations with unchanged color pixels");
                }
                else
                {
                    var file = Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".png");
                    try
                    {
                        glass.SaveSelection(image => { CaptureFiles.SaveTo(file,image); return true; });
                        var image = CapturePin.Decode(File.ReadAllBytes(file));
                        Expect(!glass.IsVisible && glass.Choice == null && image.PixelHeight == area.Height &&
                            PictureTools.ColorAt(image,212,164) == SnipMarkup.DefaultInk &&
                            PictureTools.ColorAt(image,8,8) == PictureTools.ColorAt(desktop.Crop(area),8,8),
                            "local save round-trips the red mark and original color pixels without copying");
                    }
                    finally { File.Delete(file); }
                }
            }
            finally { if (glass.IsVisible) glass.Close(); }
        }
    }
}
