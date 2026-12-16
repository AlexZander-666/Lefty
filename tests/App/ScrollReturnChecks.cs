using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckLongCanvas(Desk owner)
    {
        var area = Forms.Screen.FromHandle(owner.Handle()).WorkingArea;
        var source = PictureTools.Paint(720, 6200, dc =>
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0,0,720,6200));
            var line = CapturePin.Decode(Sample());
            for (int y = 30; y < 6200; y += 240) dc.DrawImage(line, new Rect(0,y,720,105));
        });
        foreach (var style in new[] { Appearance.Default, Appearance.Default with { Dark=true, English=true },
            Appearance.Default with { Ivory=true } })
        {
            var canvas = new CaptureEditor(owner, source, style, scrollArea: area);
            try
            {
                canvas.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                canvas.UpdateLayout();
                Expect(canvas.Owner == null && canvas.WindowStyle == WindowStyle.None &&
                    canvas.ImageBounds.Height > canvas.ActualHeight * 2 && canvas.ImageBounds.Width > 300 &&
                    canvas.RecognizeButton?.IsVisible == true && canvas.CopyButton?.IsVisible == true &&
                    canvas.PinButton?.IsVisible == true, "long canvas opens at a readable width with direct output actions");
                var view = ((System.Windows.Controls.DockPanel)canvas.Content).Children.OfType<System.Windows.Controls.ScrollViewer>().Last();
                view.ScrollToBottom();
                canvas.UpdateLayout();
                Expect(view.VerticalOffset > 0 && view.VerticalOffset == view.ScrollableHeight,
                    "the final row is reachable without fitting the entire page");
                var ink = canvas.Inline!;
                ink.Select(MarkKind.Mask);
                ink.Begin(new Point(43,6104));
                ink.End(new Point(180,6170));
                ink.Select(MarkKind.Text);
                ink.Begin(new Point(230,6135));
                ink.Label.Text = style.English ? "Notes" : "备注";
                canvas.UpdateLayout();
                Expect(ink.Label.IsVisible && ink.Label.TranslatePoint(new Point(),canvas).Y < canvas.ActualHeight,
                    "text is typed directly on the scrolled image");
                if (snapshots != null) SaveCaptureEditor(canvas,style.English ? "scroll-en" : style.Ivory ? "scroll-ivory" : "scroll-zh");
                canvas.Zoom.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                canvas.UpdateLayout();
                Expect(canvas.ImageBounds.Height <= view.ActualHeight && view.ScrollableHeight == 0,
                    "overview fits every row without changing image data");
                canvas.Zoom.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                canvas.UpdateLayout();
                Expect(view.VerticalOffset > 0 && Math.Abs(view.VerticalOffset - view.ScrollableHeight) < 2,
                    "leaving overview restores the last edited part of the image");
                canvas.RecognizeButton!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Expect(canvas.Output is { PixelHeight: 6200, PixelWidth: 720 } rendered &&
                    PictureTools.ColorAt(rendered,100,6130) == System.Windows.Media.Colors.Black &&
                    ink.Label.Visibility == Visibility.Collapsed && !canvas.PinOutput,
                    "explicit OCR receives full-size edited pixels, including the last screen");
            }
            finally { if (canvas.IsVisible) canvas.Close(); }
        }
    }

    private static async Task CheckScrollOutputRecovery()
    {
        // Use the tray route, including the modal settings window. No registered
        // hotkeys, desktop pixels, OCR engine or system clipboard are involved.
        var map = KeyMap.Default.WithPins([Feature.Scan, Feature.Scroll]).WithRemoval(true)
            .WithKeys(Feature.Scan, []).WithKeys(Feature.Scroll, []);
        var profile = new AppearanceProfile(Appearance.Default, map) { AutoTranslate = false };
        var desk = new Desk(profile);
        using var session = new DesktopSession(profile, desk);
        try
        {
            desk.Reveal();
            var image = PictureTools.Blank(64, 156);
            await desk.ReadCapture(image, (_, _, _) => Task.FromResult(""), scrolling: true);
            Expect(!desk.CopyPicture.IsVisible && !desk.PinCapture.IsVisible &&
                desk.PicturePreview.Source == image, "a text-only scroll with no OCR result still has its pixels");
            foreach (bool apply in new[] { false, true })
            {
                var favorites = session.PrepareTrayMenu()!.Items.OfType<Forms.ToolStripMenuItem>()
                    .Single(item => item.Tag is Feature.Favorites);
                var edit = desk.Dispatcher.InvokeAsync(() =>
                {
                    var dialog = Application.Current.Windows.OfType<ShortcutEditor>().Single(w => w.IsVisible);
                    try
                    {
                        Expect(dialog.Owner == desk && desk.IsVisible && desk.PicturePreview.Source == image,
                            "tray Favorites leaves the pending scroll in the workspace");
                        if (!apply) return;
                        dialog.RestoreFeature(Feature.CopyCapture);
                        Expect(dialog.TryApply(), "restore the scroll image output from Favorites");
                    }
                    finally { dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle);
                favorites.PerformClick();
                await edit;
                Expect(desk.IsVisible && desk.PicturePreview.Source == image && desk.CopyPicture.IsVisible == apply &&
                    desk.DrawerTitle.Text.Contains("64 × 156"), "cancel and apply both preserve the original scroll");
            }
            BitmapSource? copied = null;
            desk.CopyCapture(value => copied = value);
            Expect(copied == image, "the restored action copies the original scroll without recapturing");
        }
        finally
        {
            desk.CleanUp();
            desk.Close();
        }
    }
}
