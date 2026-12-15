using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void CapturePinChecks(Desk panel)
    {
        // A 7-pixel RGB row has padding. Mutating the original checks ownership too.
        using (var source = new System.Drawing.Bitmap(7, 6, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        {
            source.SetPixel(6, 5, System.Drawing.Color.FromArgb(12, 34, 56));
            var frozen = Snip.FreezePixels(source);
            source.SetPixel(6, 5, System.Drawing.Color.White);
            var pixel = new byte[3];
            frozen.CopyPixels(new Int32Rect(6, 5, 1, 1), pixel, 3, 0);
            Expect(frozen.IsFrozen && frozen.Format == PixelFormats.Bgr24 &&
                pixel[0] == 56 && pixel[1] == 34 && pixel[2] == 12,
                "raw capture owns exact full-color pixels across padded scan lines");
        }
        var png = Sample();
        var image = CapturePin.Decode(png);
        Array.Clear(png);
        Expect(image.IsFrozen && image.PixelWidth == 720 && image.PixelHeight == 105,
            "the original image survives disposal of its PNG buffer");
        var draft = panel.Editor.Text;
        CapturePin? pin = null;
        try
        {
            const string text = "First line\r\nSecond line";
            string? copied = null;
            BitmapSource? picture = null;
            panel.ShowWords(text, image);
            panel.Query.Text = "second";
            panel.CopyRecognized(s => copied = s);
            panel.CopyCapture(s => picture = s);
            Expect(copied == text && picture == image && panel.Editor.Text == draft &&
                panel.Results.Children.OfType<Button>().Any(), "copy full OCR and original pixels independently of filter and draft");
            panel.CopyCapture(_ => throw new InvalidOperationException());
            Expect(panel.Status.Text.Contains("剪贴板") && panel.CaptureActions.IsVisible, "clipboard failure keeps capture tools available");
            panel.ShowWords("", image);
            Expect(!panel.CopyFull.IsEnabled && panel.PinCapture.IsEnabled && !panel.Query.IsVisible,
                "the image remains available without OCR text");
            Save(panel, "capture-empty");
            pin = panel.PinCurrent();
            Expect(pin != null && pin.IsVisible && pin.Topmost && pin.Picture.Source == image,
                "pin the original image in an independent always-on-top window");
            panel.Fold();
            picture = null;
            panel.CopyCapture(s => picture = s);
            Expect(picture == null && pin!.IsVisible && !panel.CaptureActions.IsVisible,
                "fold releases the drawer image but not the explicit pin");
            double initialWidth = pin!.Picture.Width;
            pin.ScaleBy(1.25);
            Expect(pin.Picture.Width > initialWidth && pin.Picture.Source == image,
                "scaling the display preserves full-resolution pixels");
            pin.Copy(s => picture = s);
            Expect(picture == image, "copy from the zoomed pin at original resolution");
            double expandedWidth = pin.Picture.Width;
            pin.ToggleThumbnail();
            pin.UpdateLayout();
            Expect(pin.Picture.Width <= 196 && pin.ActualWidth < 255 && !pin.Smaller.IsVisible &&
                pin.CopyImage.IsVisible && pin.Dismiss.IsVisible && pin.Picture.Source == image,
                "thumbnail fits the compact toolbar and retains full resolution");
            if (snapshots != null) SavePin(pin, "pin-thumbnail");
            pin.ToggleThumbnail();
            Expect(pin.Picture.Width == expandedWidth && pin.Smaller.IsVisible,
                "expanding the thumbnail restores the exact previous zoom");
            foreach (var style in new[] { Appearance.Default, Appearance.Default with { English = true, Dark = true },
                Appearance.Default with { English = true, Ivory = true } })
            {
                panel.ApplyAppearance(style);
                pin.UpdateLayout();
                if (style.English) EnglishSurface(pin, "pinned capture");
                Expect(pin.Picture.ActualWidth > 0 && pin.Dismiss.ActualWidth > 0,
                    "pin retains its image and controls across theme changes");
                SavePin(pin, style.Dark ? "pin-dark" : style.Ivory ? "pin-ivory" : "pin");
            }
            Expect(pin.HandleKey(Key.Escape, ModifierKeys.None) && pin.Picture.Source == null && !pin.IsVisible,
                "Escape closes the pin and releases its pixels");
            pin = null;
            panel.Reveal();
            panel.ShowWords("", image);
            pin = panel.PinCurrent()!;
            pin.ToggleThumbnail();
            const ModifierKeys copyAndClose = ModifierKeys.Control | ModifierKeys.Shift;
            Expect(pin.HandleKey(Key.C, copyAndClose, _ => throw new InvalidOperationException()) &&
                pin.IsVisible && pin.Picture.Source == image, "copy-and-close failure preserves the pin");
            picture = null;
            Expect(pin.HandleKey(Key.C, copyAndClose, s => picture = s) && picture == image &&
                !pin.IsVisible && pin.Picture.Source == null, "copy-and-close publishes original pixels before closing");
            pin = null;
            panel.Fold();
        }
        finally
        {
            pin?.Close();
            panel.ApplyAppearance(Appearance.Default);
            panel.Reveal();
        }
    }

    private static void SavePin(CapturePin pin, string name)
    {
        if (snapshots == null) return;
        var bitmap = new RenderTargetBitmap((int)pin.ActualWidth, (int)pin.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pin);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(snapshots, name + ".png"));
        encoder.Save(file);
    }
}
