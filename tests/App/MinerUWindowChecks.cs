using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static void MinerUWindowChecks(Desk desk)
    {
        if (!Features.MinerUAvailable)
        {
            var key = new Chord(Key.F21, ModifierKeys.Control);
            var legacy = KeyMap.Default.WithPins([Feature.MinerU, Feature.Scan])
                .WithKeys(Feature.MinerU, [key]).ChangePin(Feature.Voice, true);
            Expect(legacy.Valid && legacy.Favorites?[0] == Feature.MinerU &&
                legacy.KeysFor(Feature.MinerU).SequenceEqual(new[] { key }) &&
                !legacy.Pins.Contains(Feature.MinerU) && !legacy.Enabled(Feature.MinerU) &&
                !legacy.Local(KeyScope.Workspace).ContainsKey(key) && !Features.All.Contains(Feature.MinerU) &&
                !desk.Favorites.Children.OfType<Button>().Any(b => b.Tag is Feature.MinerU),
                "paused MinerU keeps saved preferences without exposing a command");
            return;
        }
        var draft = desk.Editor.Text;
        const string parsed = "# Sample";
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            foreach (bool english in new[] { false, true })
            foreach (string theme in new[] { "light", "dark", "ivory" })
            {
                desk.ApplyAppearance(Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" });
                desk.Editor.Text = "a-b";
                desk.Editor.Select(1, 1);
                var icon = desk.Favorites.Children.OfType<Button>().Single(b => b.Tag is Feature.MinerU);
                bool insert = theme == "light";
                Exception? error = null;
                bool shown = false;
                var exercise = desk.Dispatcher.InvokeAsync(async () =>
                {
                    var dialog = desk.OwnedWindows.OfType<MinerUWindow>().Single();
                    try
                    {
                        shown = true;
                        dialog.UpdateLayout();
                        Expect(dialog.ApiKey.Password.Length == 0 && dialog.PreviewBox.IsReadOnly &&
                            dialog.SourceBox.ActualWidth > 100 && dialog.Dismiss.IsVisible &&
                            dialog.Dismiss.TranslatePoint(new Point(0, dialog.Dismiss.ActualHeight), dialog).Y <= dialog.ActualHeight,
                            "MinerU opens without credentials or draft data and fits the work area");
                        if (snapshots != null)
                        {
                            var image = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight,
                                96, 96, PixelFormats.Pbgra32);
                            image.Render(dialog);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            using var file = File.Create(Path.Combine(snapshots, $"mineru-{(english ? "en" : "zh")}-{theme}.png"));
                            encoder.Save(file);
                        }
                        dialog.SourceBox.Text = "https://example.org/sample.pdf";
                        dialog.ApiKey.Password = "fixture";
                        int calls = 0;
                        var confirm = dialog.Dispatcher.InvokeAsync(() =>
                        {
                            var prompt = dialog.OwnedWindows.OfType<Confirmation.Dialog>().Single();
                            Click(insert ? prompt.AcceptAction : prompt.CancelAction);
                        }, DispatcherPriority.ApplicationIdle);
                        await dialog.ParseAsync((source, key, progress, token) =>
                        {
                            calls++;
                            return Task.FromResult(parsed);
                        });
                        confirm.Abort();
                        Expect(calls == (insert ? 1 : 0) && desk.Editor.Text == "a-b",
                            "MinerU requires confirmation and keeps results out of the draft until insertion");
                        if (insert)
                        {
                            Expect(dialog.PreviewBox.Text == parsed && dialog.Insert.IsEnabled, "MinerU previews Markdown");
                            Click(dialog.Insert);
                        }
                    }
                    catch (Exception ex) { error = ex; }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle);
                Click(icon);
                exercise.Abort();
                if (error != null) throw error;
                Expect(shown && desk.Editor.Text == (insert ? "a" + parsed + "b" : "a-b"), "MinerU only replaces the selection on request");
                if (insert)
                {
                    desk.Editor.Undo();
                    Expect(desk.Editor.Text == "a-b", "MinerU insertion undoes in one step");
                }
            }
        }
        finally
        {
            desk.Editor.Text = draft;
            desk.ApplyAppearance(Appearance.Default);
            desk.Editor.Focus();
        }
    }
}
