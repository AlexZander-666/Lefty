using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckAvatarWindow()
    {
        var folder = Directory.CreateTempSubdirectory("Lefty-animation-");
        var file = Path.Combine(folder.FullName, "avatar.png");
        var settings = Path.Combine(folder.FullName, "appearance.json");
        AvatarOptions current = new();
        int writes = 0;
        using var stats = new DailyKeyStats();
        var pet = new AvatarWindow(current, false, value => { current = value; ++writes; }, file) { Stats = stats };
        (bool Left, bool Right, bool Heart) Frame(string name)
        {
            pet.UpdateLayout();
            var image = new RenderTargetBitmap((int)pet.ActualWidth, (int)pet.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(pet);
            var corner = new byte[4];
            image.CopyPixels(new Int32Rect(0, 0, 1, 1), corner, 4, 0);
            Expect(corner[3] == 0, "transparent avatar background " + name);
            if (snapshots != null) CaptureFiles.SaveTo(Path.Combine(snapshots, name + ".png"), image);
            uint At(int x,int y) => SpritePixel(image,pet.Figure.SpriteBounds,x,y);
            // A depressed hand covers the key face, the adjacent key remains exposed.
            bool Down(int x) => At(x,920) == 0xffffffff && At(568,920) == 0xffc8c8c8;
            bool heart = At(288,405) == 0xffffffff;
            return (Down(448),Down(808),heart);
        }
        try
        {
            var legacy = new AvatarOptions(Visible: false);
            Expect(legacy.Normalized().Visible && !(legacy with { X = 100, Y = 200 }).Normalized().Visible,
                "upgrade shows a never-used character and preserves an explicit hide");
            var profile = AppearanceProfile.Default with { AutoTranslate = false };
            using (var removed = new DesktopSession(profile with { Shortcuts = KeyMap.Default.WithPins([]).WithRemoval(true) }))
            {
                removed.RestoreAvatar(file);
                Expect(!Application.Current.Windows.OfType<AvatarWindow>().Any(w => w.IsVisible),
                    "removing the buddy prevents automatic and explicit activation");
            }
            var workspace = new Desk(profile) { Opacity = 0, ShowActivated = false };
            using (var session = new DesktopSession(profile, workspace))
            {
                static void Press(TextBox field)
                {
                    var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(field)!, 0, Key.A)
                        { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    field.RaiseEvent(key);
                }
                session.RestoreAvatar(file);
                var restored = Application.Current.Windows.OfType<AvatarWindow>().Single(w => w.IsVisible);
                Expect(restored.Figure.IsVisible && !restored.ShowActivated, "startup shows Lefty without stealing focus");
                workspace.Show();
                Press(workspace.Editor);
                var counter = (MenuItem)restored.BuildOptions().Items[0];
                Expect(counter.Header is "左助今日按键  ·  1" && counter.IsChecked,
                    "an editor press reaches the buddy count exactly once");
                counter.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Press(workspace.Editor);
                restored.Configure(true);
                var paused = (MenuItem)restored.BuildOptions().Items[0];
                Expect(paused.Header is "Lefty keys today  ·  1 (paused)" && !paused.IsChecked,
                    "the menu pauses counting independently of animation and language");
                paused.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                restored.Close();
                session.ShowEntry();
                var quick = Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible);
                Press(quick.Entry);
                Expect(restored.Stats!.Today == 2, "Quick Note shares the same daily total while the character is hidden");
                quick.Hide();
                session.RestoreAvatar(file);
                Expect(!Application.Current.Windows.OfType<AvatarWindow>().Any(w => w.IsVisible),
                    "closing a visible character persists the hidden preference");
            }
            workspace.Close();
            pet.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(current.Visible && pet.Topmost && !pet.ShowActivated && !pet.ShowInTaskbar,
                "typing character appears without activating");
            Expect(!current.Portrait, "the default character is Lefty");
            // Advance the actual animation clock without depending on the monitor refresh rate.
            var figure = pet.Figure;
            long now = Environment.TickCount64;
            pet.SetMoves(false);
            figure.Advance(6);
            var focus = Native.GetForegroundWindow();
            pet.ChatTick(now + 90_000);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(pet.Speech is { IsOpen: true, IsHitTestVisible: false, Focusable: false } &&
                PresentationSource.FromVisual(pet.Speech.Child) is System.Windows.Interop.HwndSource sourceWindow &&
                LaunchSplash.IsPassive(sourceWindow.Handle) &&
                Native.GetForegroundWindow() == focus, "idle chat is click-through and cannot activate the buddy");
            if (snapshots != null && pet.Speech?.Child is FrameworkElement card)
            {
                var image = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth),
                    (int)Math.Ceiling(card.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                image.Render(card);
                CaptureFiles.SaveTo(Path.Combine(snapshots, "avatar-chat.png"), image);
            }
            pet.ChatTick(now + 95_000);
            Expect(pet.Speech == null, "idle chat closes without user interaction");
            pet.ChatTick(now + 400_000);
            Expect(pet.Speech != null, "chat can return on the next idle interval");
            pet.Strike();
            Expect(pet.Speech == null && stats.Today == 0, "animation interrupts chat without counting a synthetic strike");
            pet.Strike(); // Complete the pair before testing the left and right contacts.
            figure.Advance(2);
            pet.SetChat(false);
            pet.SetMoves(false);
            pet.ChatTick(now + 900_000);
            Expect(pet.Speech == null && current.Quiet && current.Still && !figure.IdleMovesEnabled,
                "independent quiet and idle preferences survive avatar updates");
            pet.SetMoves(true);
            pet.SetChat(true);
            if (!figure.ReducedMotion)
            {
                var rest = Frame("avatar-lefty-idle");
                pet.Strike();
                figure.Advance(.08);
                var middle = Frame("avatar-lefty-reaching");
                Expect(figure.BodyBlend is > .2 and < .9 && !middle.Left && !middle.Right, "hand reaches for the keyboard before contact");
                figure.Advance(.08);
                var left = Frame("avatar-lefty-left");
                pet.Strike();
                figure.Advance(.085);
                var right = Frame("avatar-lefty-right");
                Expect(left.Left && figure.BodyBlend > .95 && !rest.Left && !rest.Right && !left.Right,
                    "Lefty lowers its resting hand onto the left key only");
                Expect(right.Right && !right.Left && figure.RightPress > .9 && figure.LeftPress < .1,
                    "the left hand releases before right contact");
                figure.Advance(1.6);
                var returned = Frame("avatar-lefty-rest");
                Expect(figure.BodyBlend == 0 && !returned.Left && !returned.Right, "hands return to rest after typing");
                figure.Pet();
                figure.Advance(.2);
                var happy = Frame("avatar-lefty-happy");
                Expect(happy.Heart && !happy.Left && !happy.Right,
                    "petting produces a separate expression without typing");
                Expect(SendControllerMessage(pet.Handle(), 0x21, 0, (0x201 << 16) | 1) == 3, "petting leaves the editor active");
                figure.Advance(1.6);
                double largestJump = 0;
                int contacts = 0;
                for (int i = 0; i < 75; i++)
                {
                    if (i < 50 && i % 5 == 0) pet.Strike();
                    double l = figure.LeftPress, r = figure.RightPress;
                    figure.Advance(.016);
                    largestJump = Math.Max(largestJump, Math.Max(Math.Abs(l - figure.LeftPress), Math.Abs(r - figure.RightPress)));
                    if (l < .5 && figure.LeftPress >= .5 || r < .5 && figure.RightPress >= .5) contacts++;
                }
                Expect(largestJump < .7 && contacts >= 8 && figure.LeftPress == 0 && figure.RightPress == 0,
                    $"rapid typing keeps smooth, separate contacts ({contacts}, max step {largestJump:F2})");
                figure.Advance(.85);
                double returning = figure.BodyBlend;
                figure.Tap(true);
                figure.Advance(.016);
                Expect(returning is > 0 and < 1 && figure.BodyBlend >= returning && figure.BodyBlend - returning < .2,
                    "resuming during the return stroke reverses the hand without snapping");
            }
            else Expect(!figure.Running,"reduced motion does not start a sprite timer");
            pet.Configure(true);
            Expect(pet.ToolTip == null && AutomationProperties.GetHelpText(pet).Contains("Scroll"),
                "avatar instructions remain accessible without a hover popup");
            int before = writes;
            double bottom = pet.Top + pet.Height, center = pet.Left + pet.Width / 2;
            for (int i = 0; i < 20; i++) pet.ScrollAvatar(6);
            pet.ScrollAvatar(240);
            Expect(pet.Width == 156 && writes == before,
                "high resolution wheel bursts do not trigger per-event window updates or disk writes");
            for (int n = 0; n < 80 && writes == before; n++) await Task.Delay(20);
            Expect(current.Size == 192 && pet.Width == 192 && writes == before + 1 &&
                Math.Abs(pet.Top + pet.Height - bottom) <= 2 && Math.Abs(pet.Left + pet.Width / 2 - center) <= 2,
                "avatar wheel zoom preserves its base and saves a full burst once");
            pet.ResizeAvatar(400);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(current.Size == 336 && pet.Title == Features.Name(Feature.Avatar,true), "bounded zoom and language switch");
            before = writes;
            pet.ScrollAvatar(120);
            pet.ResizeAvatar(400);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(writes == before, "zoom at the upper limit does not rewrite settings");
            figure.Advance(2);
            Frame("avatar-lefty-large");
            figure.Pet();
            figure.Advance(.24);
            Frame("avatar-lefty-smile");
            var source = Path.Combine(folder.FullName, "source.png");
            CaptureFiles.SaveTo(source, PictureTools.Paint(256, 256, dc =>
            {
                dc.DrawEllipse(Brushes.Orange, null, new Point(128, 128), 118, 118);
                foreach (int x in new[] { 88, 168 }) dc.DrawEllipse(Brushes.Black, null, new Point(x, 130), 11, 18);
            }));
            pet.Import(source);
            Frame("avatar-import");
            Expect(current.Portrait && File.Exists(file) && AppearanceStore.Save(settings, AppearanceProfile.Default with { Avatar = current }) &&
                AppearanceStore.Load(settings).Avatar == current && !File.ReadAllText(settings).Contains("source.png"),
                "custom character persists without a source path");
            pet.ScrollAvatar(-120);
            pet.Hide();
            Expect(current.Size == 324 && !figure.Running, "hiding the avatar commits the final queued wheel step");
        }
        finally { pet.Close(); folder.Delete(true); }
    }
}
