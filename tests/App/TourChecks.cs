using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private static async Task TourChecks()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var folder = Directory.CreateTempSubdirectory("Zephyr-tour-");
        var marker = Path.Combine(folder.FullName, "tour-seen");
        try
        {
            using var session = new DesktopSession(AppearanceProfile.Default);
            session.StartWelcome(marker);
            var first = session.Tutorial!;
            Expect((session.Launch != null) == (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast),
                "first-run tour uses the same launch sequence");
            Expect(first.IsVisible && !session.WorkbenchLoaded && !File.Exists(marker), "first launch offers a tour without loading the desk");
            if (session.Launch != null)
            {
                await Task.Delay(180);
                Expect(first.DeferDemo && first.Scene.Progress == 0 && first.Opacity == 0,
                    "the tutorial does not play behind the startup logo");
                for (int i = 0; i < 125 && session.Launch != null; i++) await Task.Delay(25);
                Expect(session.Launch == null && !first.DeferDemo && first.Scene.HasAnimatedProperties &&
                    first.Opacity == 1 && first.Next.IsKeyboardFocused, "tour starts in focus after the logo");
            }
            session.OpenTutorial();
            Expect(first == session.Tutorial && session.Launch == null && first.Opacity == 1,
                "opening the tutorial again retains one visible tour");
            Click(first.Switch);
            Expect(first.Title == "Zephyr · Getting Started" && first.Description.Text.Contains("tray"),
                "language switch uses the tray fallback for unregistered keys");
            Click(first.Next);
            Click(first.Switch);
            Expect(first.Step == 1 && first.Description.Text.Contains("50") && first.Title == "纸波纹 · 新手教程",
                "switching tour language keeps current step");
            Click(first.Skip);
            Expect(session.Tutorial == null && new FileInfo(marker).Length == 0, "skip saves an empty marker");
            session.StartWelcome(marker);
            Expect(session.Tutorial == null && !session.WorkbenchLoaded, "returning users go directly to quick entry");
            if (session.Launch != null)
            {
                var editor = Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible).Entry;
                Expect(editor.IsKeyboardFocused, "synthetic composition targets only the focused test editor");
                var input = new TextComposition(InputManager.Current, editor, "Z");
                TextCompositionManager.StartComposition(input);
                Expect(session.Launch == null && editor.Text == "Z" && editor.IsKeyboardFocused,
                    "typing through the intro keeps the first character and editing focus");
                editor.Clear();
                session.StartWelcome(marker);
            }
            session.ShowRecent();
            Expect(session.Launch == null && !session.WorkbenchLoaded, "history interrupts launch without a delayed return");
            session.OpenTutorial();
            Expect(session.Tutorial!.Step == 0 && session.Tutorial.HandleKey(Key.Escape) &&
                session.Tutorial == null, "reopen from the beginning and dismiss with Escape");
            session.OpenTutorial();
            session.ShowRecent();
            Expect(session.Tutorial == null && !session.WorkbenchLoaded, "recent shortcut interrupts the demo without opening the desk");
            Expect(!Tour.MarkSeen(Path.Combine(marker, "blocked")), "unwritable preferences do not prevent dismissal");
        }
        finally { File.Delete(marker); folder.Delete(); }

        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "dark", "ivory" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            var map = KeyMap.Default with
            {
                Entry = new Chord(Key.D2, ModifierKeys.Control), Recent = new Chord(Key.D1, ModifierKeys.Control),
                Save = new Chord(Key.B, ModifierKeys.Control | ModifierKeys.Shift)
            };
            var tour = new Tour(style, map, id => id != 'O', motion: theme == "light")
                { ShowActivated = false, Opacity = 0, Topmost = false };
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            tour.Loaded += (_, _) => loaded.TrySetResult();
            tour.Show();
            try
            {
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(4));
                Expect(!tour.Back.IsEnabled && tour.Description.Text.Contains("Ctrl+2") &&
                    tour.Description.Text.Contains("Ctrl+Shift+B"), "tour uses active and customized keys");
                Expect(tour.Scene.HasAnimatedProperties == (theme == "light"), "tour respects reduced motion");
                if (theme == "dark" && !english)
                {
                    Click(tour.Replay);
                    await Task.Delay(260);
                    double t = tour.Scene.Progress;
                    await Task.Delay(180);
                    Expect(t > 0 && tour.Scene.Progress > t && tour.Step == 0, "explicit replay advances the animation without changing steps");
                }
                tour.HandleKey(Key.Right);
                Click(tour.Back);
                Expect(tour.Step == 0, "keyboard navigation goes back");
                for (int i = 0; i < Tour.Count; i++)
                {
                    var name = $"tour-{(english ? "en" : "zh")}-{theme}-{i+1}";
                    tour.UpdateLayout();
                    Expect(tour.Step == i && tour.Description.DesiredSize.Height <= tour.CopyArea.ActualHeight &&
                        tour.Next.IsVisible && tour.Skip.IsVisible, "tour navigation and layout " + name);
                    if (english) EnglishSurface(tour, name);
                    if (i == 2) Expect(tour.Description.Text.Contains(english ? "transcribe offline" : "离线语音包") &&
                        tour.Description.Text.Contains("Ctrl+E") && tour.Description.Text.Contains("Ctrl+Z") &&
                        !tour.Description.Text.Contains("Ctrl+Q"), "tour describes offline dictation and editable results");
                    if (i == 3) Expect(!tour.Description.Text.Contains("Ctrl+4") &&
                        tour.Description.Text.Contains(english ? "tray" : "托盘"), "unavailable capture shortcut uses menu");
                    if (i == 4) Expect(tour.Description.Text.Contains("Ctrl+5") && tour.Description.Text.Contains("Ctrl+D"),
                        "tour shows the separate pick and insert steps");
                    if (i == 5) Expect(tour.Description.Text.Contains("Ctrl+G"), "tour shows temporary confirmation key");
                    if (i == 6) Expect(tour.Description.Text.Contains("Ctrl+B"), "tour uses the local appearance shortcut");
                    if (snapshots != null)
                    {
                        var view = (FrameworkElement)tour.Content;
                        foreach (var progress in new[] { .35, 1.0 })
                        {
                            tour.Scene.Progress = progress;
                            tour.UpdateLayout();
                            var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight,
                                96, 96, PixelFormats.Pbgra32);
                            image.Render(view);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            using var stream = File.Create(Path.Combine(snapshots, name + (progress < 1 ? "-mid" : "") + ".png"));
                            encoder.Save(stream);
                        }
                    }
                    Click(tour.Next);
                }
                Expect(!tour.IsVisible && !tour.Scene.HasAnimatedProperties, "finish closes tour and releases animation");
            }
            finally { if (tour.IsVisible) tour.Close(); }
        }
    }
}
