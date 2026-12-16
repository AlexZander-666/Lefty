using System;
using System.IO;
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
                        PictureTools.ColorAt(image,212,164).R > 160, "copy uses the composite including annotations");
                }
                else
                {
                    var file = Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".png");
                    try
                    {
                        glass.SaveSelection(image => { CaptureFiles.SaveTo(file,image); return true; });
                        var image = CapturePin.Decode(File.ReadAllBytes(file));
                        Expect(!glass.IsVisible && glass.Choice == null && image.PixelHeight == area.Height &&
                            PictureTools.ColorAt(image,212,164).R > 160, "local save round-trips the marked PNG without copying");
                    }
                    finally { File.Delete(file); }
                }
            }
            finally { if (glass.IsVisible) glass.Close(); }
        }
    }
}
