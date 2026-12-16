using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luobi;

internal static partial class Checks
{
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
