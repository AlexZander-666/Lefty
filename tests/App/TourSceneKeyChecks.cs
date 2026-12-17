using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckTourSceneKeys()
    {
        // Keep these offscreen. Comparing the same frame before and after a
        // remap catches a stale drawn label even when the lesson text changed.
        var scene = new TourScene();
        scene.Resources["Ink"] = Brushes.Black;
        scene.Resources["Paper"] = Brushes.White;
        scene.Resources["Secondary"] = Brushes.DimGray;
        scene.Resources["Edge"] = Brushes.Gray;
        scene.Resources["TipRed"] = new SolidColorBrush(Palette.TipRed);
        byte[] Render(double progress = .5)
        {
            scene.Progress = progress;
            scene.Measure(new Size(466,178));
            scene.Arrange(new Rect(0,0,466,178));
            scene.UpdateLayout();
            var bitmap = new RenderTargetBitmap(466,178,96,96,PixelFormats.Pbgra32);
            bitmap.Render(scene);
            var pixels = new byte[466*178*4];
            bitmap.CopyPixels(pixels,466*4,0);
            return pixels;
        }
        var chord = new Chord(Key.NumPad9, ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift);
        static bool CorrectColors(byte[] frame, TourPage page, double time)
        {
            int red = 0, blue = 0, gold = 0, miniature = 0;
            for (int i = 0; i < frame.Length; i += 4)
            {
                int b = frame[i], g = frame[i+1], r = frame[i+2];
                if (r == g && g == b) continue;
                int x = i/4 % 466, y = i/4 / 466;
                // Only the ink on the document may carry color. The text
                // frame, its grip, the toolbars and the preview stay neutral.
                if (page == TourPage.Capture)
                {
                    if (time >= .32 && x is >= 130 and <= 224 && y is >= 33 and <= 74)
                    {
                        if (r > g+40 && r > b+40) red++;
                    }
                    else if (time >= .53 && x is >= 230 and <= 323 && y is >= 32 and <= 52)
                    {
                        if (b > r+40 && b > g) blue++;
                    }
                    else return false;
                }
                else if (page == TourPage.Scroll && time >= .85)
                {
                    if (x is >= 298 and <= 424 && y is >= 100 and <= 134) miniature++;
                    else if (x is >= 22 and <= 255 && y is >= 62 and <= 114)
                    {
                        if (r > g+60 && r > b+60) red++;
                        if (r > b+60 && g > b+60) gold++;
                    }
                    else return false;
                }
                else return false;
            }
            if (page == TourPage.Capture && time >= .58) return red > 30 && blue > 15;
            if (page == TourPage.Scroll && time == 1) return red > 30 && gold > 60 && miniature > 30;
            return true;
        }
        foreach (bool en in new[] { false, true })
        {
            var favorites = KeyMap.Default.WithPins([Feature.Scroll, Feature.Pin, Feature.CopyNote, Feature.CopyFull]) with
            {
                InHeader = new() { [Feature.Scroll] = true, [Feature.Pin] = false }
            };
            scene.ShowStep(TourPage.Workspace,en,favorites,false,false);
            Expect(scene.ShowsHeaderIcon(Feature.Scroll) && !scene.ShowsHeaderIcon(Feature.Pin) &&
                !scene.ShowsHeaderIcon(Feature.FileSearch) && !scene.ShowsHeaderIcon(Feature.Translate),
                "the illustrated header follows stars and saved toolbar placement");
            var withPins = Render();
            scene.ShowStep(TourPage.Workspace,en,favorites.WithPins([Feature.CopyNote, Feature.CopyFull]),false,false);
            var contextOnly = Render();
            scene.ShowStep(TourPage.Workspace,en,favorites.WithPins([]),false,false);
            Expect(!withPins.AsSpan().SequenceEqual(contextOnly) && contextOnly.AsSpan().SequenceEqual(Render()),
                "the workspace illustration omits context commands when favorites are empty");
            var arranged = KeyMap.Default with { MoreOrder = [Feature.VoiceSettings, Feature.Record] };
            scene.ShowStep(TourPage.Arrange,en,arranged,false,false);
            var menu = Render(.15);
            scene.ShowStep(TourPage.Arrange,en,arranged.ChangePin(Feature.VoiceSettings,true),false,false);
            Expect(!menu.AsSpan().SequenceEqual(Render(.15)), "the dragging example updates when its tool leaves More");
            foreach (var (page, command) in new[]
            {
                (TourPage.QuickNote, Feature.Save), (TourPage.Recent, Feature.CopyNote),
                (TourPage.Typing, Feature.Simulate)
            })
            {
                var custom = KeyMap.Default.WithKeys(command, [chord]);
                scene.ShowStep(page,en,KeyMap.Default,false,false);
                var before = Render();
                scene.ShowStep(page,en,custom,false,false,custom.Hint);
                var after = Render();
                Expect(scene.ActionKey == chord.ToString() && !before.AsSpan().SequenceEqual(after),
                    $"animated {command} label follows the remapped key");
                scene.ShowStep(page,en,custom.WithKeys(command,[]),false,false);
                Expect(scene.ActionKey.Length == 0 && !after.AsSpan().SequenceEqual(Render()),
                    $"clearing {command} removes the old animated key");
                scene.ShowStep(page,en,custom,false,true,custom.Hint);
                Expect(scene.ActionKey.Length == 0, $"a removed {command} never advertises a shortcut");
            }

            var remappedSave = KeyMap.Default.WithKeys(Feature.Save, [chord]);
            scene.ShowStep(TourPage.Capture,en,remappedSave,false,false);
            Expect(scene.ActionKey == "Ctrl+S", "PNG export does not inherit the quick-note shortcut");
            scene.ShowStep(TourPage.Capture,en,remappedSave,false,false,
                feature => feature == Feature.SaveImage ? "" : remappedSave.Hint(feature));
            Expect(scene.ActionKey.Length == 0, "the PNG label omits an unavailable capture shortcut");

            foreach (var page in new[] { TourPage.Capture, TourPage.Scroll, TourPage.Recording })
            {
                scene.ShowStep(page,en,KeyMap.Default,false,false);
                foreach (double time in new[] { .15, .35, .58, .8, .93, 1.0 })
                    Expect(CorrectColors(Render(time),page,time), $"{page} confines colored ink to annotations at {time}");
            }

            scene.ShowStep(TourPage.VoiceModels,en,KeyMap.Default,false,false);
            var initial = Render(0);
            var source = Render(.3);
            var installed = Render(1);
            static bool Accent(byte[] frame, int x, int y)
            {
                int i = (y*466+x)*4;
                return frame[i] == 0 && frame[i+1] == 0 && frame[i+2] == 0 && frame[i+3] == 255;
            }
            Expect(Accent(initial,355,61) && Accent(initial,355,99) && !Accent(initial,355,141) &&
                !Accent(installed,355,61) && !Accent(installed,355,99) && Accent(installed,355,141) &&
                Accent(source,en ? 247 : 99,106), "voice setup shows per-row downloads, a source choice and final Apply");
        }
    }
}
