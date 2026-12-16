using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static async Task StudioChecks()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        // An old profile can contain a sliver that cannot hold an editor.
        // Changing themes must not try to fit it or overwrite the saved layout.
        var initial = Appearance.Default with
        {
            Outline = [new(0, 0), new(1, .99), new(1, 1), new(0, .01)], Aspect = 3,
            Clay = true, Places = new() { [Feature.Edit] = new(.2, .85, .85) }, Accent = "#2E619A"
        };
        var studio = new Studio(initial) { ShowActivated = false, Opacity = 0 };
        var view = (FrameworkElement)studio.Content;
        double normalWidth = studio.Width, normalHeight = studio.Height;
        async Task Render(string file, double width, double height)
        {
            studio.Width = width;
            studio.Height = height;
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
            Expect(studio.Preview.ActualWidth > 40 && studio.Preview.ActualHeight > 40 &&
                !studio.Preview.IsHitTestVisible && studio.Apply.ActualWidth > 40 &&
                studio.TranslationPreview.IsVisible == Features.TranslationAvailable,
                "studio layout " + file);
            Rect Bounds(FrameworkElement part) => new(part.TranslatePoint(new Point(), view), part.RenderSize);
            var themes = Bounds(studio.Themes);
            var languages = Bounds(studio.Languages);
            var apply = Bounds(studio.Apply);
            var reset = Bounds(studio.Reset);
            Expect(reset.Bottom <= Bounds(studio.Preview).Top && Math.Abs(reset.Right - apply.Right) <= 1 &&
                Math.Abs(themes.Width - languages.Width) <= 1 && themes.Height == languages.Height &&
                themes.Right <= languages.Left && apply.Bottom <= view.ActualHeight &&
                (width < 550 ? apply.Top >= languages.Bottom :
                    Math.Abs(apply.Top - themes.Top) <= 1 && languages.Right < Bounds(studio.Cancel).Left),
                "reset above preview, equal selector groups and aligned actions " + file);
            if (snapshots == null) return;
            var image = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var fileStream = File.Create(Path.Combine(snapshots, file + ".png"));
            encoder.Save(fileStream);
        }
        try
        {
            studio.Show();
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Render("editor", normalWidth, normalHeight);
            Expect(studio.Result == initial && studio.Apply.IsEnabled && !studio.AllowDrop &&
                studio.Title == "左助 · 皮肤" && studio.TypingPreview.IsVisible, "legacy shape opens with a static preview");
            Expect(studio.FindName("Hex") == null && studio.FindName("ColorsRow") == null &&
                studio.FindName("AccentSample") == null, "only themes and languages are editable");
            foreach (var name in new[] { "Board", "Guide", "Round", "Oval", "Bubble", "Undo", "Import", "ClaySwitch", "ClayLayer" })
                Expect(studio.FindName(name) == null, "no shape editing control " + name);
            Click(studio.English);
            Click(studio.IvoryMode);
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Render("editor-en", normalWidth, normalHeight);
            EnglishSurface(studio, "editor-en");
            Expect(studio.Result == (initial with { English = true, Ivory = true }) && studio.Apply.Content is "Apply" &&
                studio.Title == "Lefty · Make It Mine" && studio.Apply.IsEnabled, "language and ivory leave old profiles intact");
            Click(studio.Chinese);
            Click(studio.LightMode);
            Click(studio.DarkMode);
            await Render("editor-dark", normalWidth, normalHeight);
            Expect(studio.Result == (initial with { Dark = true }) &&
                ((SolidColorBrush)studio.Preview.Background).Color == Color.FromRgb(18, 18, 18),
                "live dark theme preserves the legacy profile");
            Click(studio.Reset);
            var reset = initial with { Accent = Appearance.Default.Accent };
            Expect(studio.Apply.IsEnabled && studio.Result == reset, "reset restores the default palette and preserves old layout data");
            Click(studio.English);
            Click(studio.DarkMode);
            await Render("editor-small", 390, 390);
            EnglishSurface(studio, "editor-small");
            Expect(studio.Result == (reset with { English = true, Dark = true }) &&
                studio.English.IsVisible && studio.DarkMode.IsVisible && studio.Apply.IsEnabled && studio.FindName("Pro") == null,
                "theme and language controls remain available in a narrow window");
            Click(studio.Reset);
            Expect(studio.Result == (reset with { English = true }) && studio.Apply.IsEnabled,
                "reset keeps the selected language and the legacy profile");
        }
        finally { studio.Close(); }
    }
}
