using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static LeftyPet CheckPetFrames()
    {
        var archive = LeftyPet.Load(LeftyPet.Path) ?? throw new InvalidDataException("Missing or damaged Lefty-pet.lzms");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> header = stackalloc byte[12];
        Span<int> pixels = stackalloc int[40 * 36];
        int total = 0;
        for (int index = 0; index <= 63; ++index)
        {
            var clip = archive.Clips[index];
            total += clip.Count;
            BinaryPrimitives.WriteInt32LittleEndian(header, clip.Count);
            BinaryPrimitives.WriteInt32LittleEndian(header[4..], clip.Duration);
            int frame = clip.Count / 2;
            var point = archive.Position(clip, frame);
            BinaryPrimitives.WriteInt16LittleEndian(header[8..], (short)point.X);
            BinaryPrimitives.WriteInt16LittleEndian(header[10..], (short)point.Y);
            hash.AppendData(header);
            for (int skin = 0; skin < 50; ++skin)
            {
                archive.Draw(clip, frame, skin, pixels);
                hash.AppendData(MemoryMarshal.AsBytes(pixels));
            }
        }
        // Independently computed from the original LEFTYP01 palette, before Windows compaction.
        Expect(total == 5194 && Convert.ToHexString(hash.GetHashAndReset()) ==
            "4706CA363D9035B04BBA37A259BA573D42753DB77C72ACF3991F9EED9BC7A369",
            "all 3,200 clip midpoints, offsets, durations and frame counts match the shared source");
        var idle = archive.Clips[0];
        Span<int> shown = stackalloc int[LeftyPet.Width * LeftyPet.Height];
        int ticks = 0, step = idle.Duration / idle.Count;
        for (int ms = 0; ms < idle.Duration;)
        {
            int delay = archive.IdleFrameDelay(ms, long.MaxValue);
            int first = ms / step;
            if (delay <= 0 || ms + delay > idle.Duration || delay % step != 0 ||
                archive.IdleFrameDelay(ms + 1, long.MaxValue) != delay - 1 ||
                archive.IdleFrameDelay(ms, 17) != 17 || archive.IdleFrameDelay(ms, 0) != step)
                throw new InvalidDataException("Idle frame scheduling lost an animation boundary.");
            for (int skin = 0; skin < LeftyPet.Skins; skin++)
            {
                archive.Draw(idle, first, skin, shown);
                for (int i = first + 1; i < (ms + delay) / step; i++)
                {
                    archive.Draw(idle, i, skin, pixels);
                    if (!pixels.SequenceEqual(shown) || archive.Position(idle, first) != archive.Position(idle, i))
                        throw new InvalidDataException("Skipped a changed idle frame.");
                }
            }
            ticks++;
            ms += delay;
        }
        Expect(ticks == 13 && idle.Count == 32, "13 idle updates preserve all 32 frames and the automatic action deadline");
        var packed = File.ReadAllBytes(LeftyPet.Path);
        packed[8] ^= 1;
        using var damaged = new MemoryStream(packed);
        Expect(LeftyPet.Decode(damaged) == null && LeftyPet.Decode(Stream.Null) == null &&
            LeftyPet.Load(LeftyPet.Path + ".missing") == null, "missing and malformed pet data fail closed");
        return archive;
    }

    private static async Task CheckPetCatalog(AvatarWindow pet)
    {
        var archive = await Task.Run(CheckPetFrames);
        static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        static MenuItem Find(ContextMenu menu, string name) =>
            menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, name));
        static MenuItem[] Choices(MenuItem group)
        {
            foreach (var page in group.Items.OfType<MenuItem>())
                page.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            return group.Items.OfType<MenuItem>().SelectMany(page => page.Items.OfType<MenuItem>()).ToArray();
        }
        // Hold the first decoder open so that outfit, action and hide cannot
        // race the machine's disk cache or depend on a particular frame rate.
        var pending = new TaskCompletionSource<LeftyPet?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int loads = 0;
        var delayed = new AvatarWindow(new AvatarOptions { StayPut = true }, true, _ => { })
        {
            Opacity = 0, LoadPet = () => { loads++; return pending.Task; }
        };
        try
        {
            delayed.Show();
            Click(Choices(Find(delayed.BuildOptions(), "Pixel outfits"))[27]);
            Click(Choices(Find(delayed.BuildOptions(), "Pixel actions"))[36]);
            delayed.Hide();
            pending.SetResult(archive);
            for (int i = 0; delayed.PetSkin != 27 && i < 100; ++i) await Task.Delay(15);
            object? sprite = delayed.Content;
            Expect(loads == 1 && delayed.PetSkin == 27 && sprite is Image && !delayed.PetAnimating,
                "hidden first decoder keeps the last requested outfit and never starts a timer");
            for (int i = 0; i < 3; ++i)
            {
                delayed.Show();
                Expect(loads == 1 && ReferenceEquals(sprite, delayed.Content) && delayed.PetSkin == 27 &&
                    delayed.LastPetAction == 37 && delayed.PetAnimating != delayed.Figure.ReducedMotion,
                    "temporary hides reuse the sprite and preserve the action selected during loading");
                delayed.Hide();
                Expect(!delayed.PetAnimating && !delayed.Figure.Running, "both avatar timers stop during capture");
            }
        }
        finally { delayed.Close(); }
        Expect(delayed.PetSkin == -1 && !delayed.PetAnimating && delayed.Content is not Image,
            "closing a hidden pet releases its sprite");
        // Use only synthetic windows. Inject both exclusion results so a
        // desktop that lacks display affinity still tests the rollback path.
        foreach (bool supported in new[] { true, false })
        {
            int excludes = 0;
            var overlay = new AvatarWindow(new AvatarOptions { StayPut = true }, false, _ => { })
            {
                Opacity = 0, LoadPet = () => Task.FromResult<LeftyPet?>(archive),
                ExcludeFromCapture = _ => { excludes++; return supported; }
            };
            try
            {
                overlay.Show();
                var foreground = Native.GetForegroundWindow();
                overlay.ProtectCapture();
                overlay.ProtectCapture();
                overlay.ShuffleOverTools();
                Expect(excludes == 1 && overlay.IsVisible == supported &&
                    (supported ? LaunchSplash.IsPassive(overlay.Handle()) && overlay.PetSkin >= 0 &&
                        overlay.LastPetAction > 0 : !overlay.PetAnimating) &&
                    Native.GetForegroundWindow() == foreground && overlay.Speech == null,
                    $"a capture shuffle cannot take focus or leak a popup, exclusion supported={supported}");
                overlay.RestoreAfterCapture();
                Expect(supported ? LaunchSplash.IsPassive(overlay.Handle()) : !overlay.IsVisible,
                    "closing a nested selector leaves the underlying capture protected");
                overlay.RestoreAfterCapture();
                Expect(overlay.IsVisible && !LaunchSplash.IsPassive(overlay.Handle()) &&
                    Native.GetForegroundWindow() == foreground, "the final capture restores avatar interaction without activation");
            }
            finally { overlay.Close(); }
        }
        var selector = new Snip(new System.Drawing.Rectangle(30,30,480,320), independent: true)
            { ShowActivated = false, Opacity = 0 };
        int preferences = 0;
        bool nativeExclusion = false;
        var temporary = new AvatarWindow(new AvatarOptions(Visible:false, X:50, Y:50) { StayPut = true },
            true, _ => preferences++)
        {
            Opacity = 0, LoadPet = () => Task.FromResult<LeftyPet?>(archive),
            ExcludeFromCapture = hwnd => nativeExclusion = CaptureFrame.Exclude(hwnd)
        };
        try
        {
            selector.Show();
            var area = new System.Drawing.Rectangle(60,60,174,115);
            selector.SelectArea(area);
            temporary.Show();
            temporary.ShuffleOverTools();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Expect(selector.IsVisible && selector.Selection == area && preferences == 0 &&
                (nativeExclusion ? temporary.IsVisible && LaunchSplash.IsPassive(temporary.Handle()) &&
                    temporary.LastPetAction > 0 : !temporary.IsVisible),
                $"a hidden buddy summoned inside a selector respects the actual shell exclusion result ({nativeExclusion})");
            selector.Close();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Expect(temporary.Handle() == 0 && !temporary.PetAnimating && preferences == 0,
                "finishing the tool releases a temporary buddy without changing the hidden preference");
        }
        finally
        {
            if (temporary.Handle() != 0) temporary.Close();
            if (selector.IsVisible) selector.Close();
        }
        foreach (bool en in new[] { false, true })
        {
            pet.Configure(en);
            var menu = pet.BuildOptions();
            var tint = Find(menu, en ? "Color" : "配色");
            var sample = tint.Items.OfType<MenuItem>().Single(i => i.IsChecked);
            // Instantiate the template off-screen. Do not open the popup or move focus.
            var probe = new MenuItem
            {
                Style = (Style)menu.Resources[typeof(MenuItem)], Header = sample.Header,
                Icon = new Border { Background = ((Border)sample.Icon).Background, Width = 14, Height = 14 },
                IsChecked = true, InputGestureText = "Ctrl+Space"
            };
            probe.Items.Add(new MenuItem());
            probe.ApplyTemplate();
            Expect(probe.Template.FindName("Check",probe) is System.Windows.Shapes.Path { Visibility: Visibility.Visible } &&
                probe.Template.FindName("Symbol",probe) is ContentPresenter { Content: Border, Visibility: Visibility.Visible } &&
                probe.Template.FindName("Submenu",probe) is System.Windows.Shapes.Path { Visibility: Visibility.Visible } &&
                probe.Template.FindName("Gesture",probe) is TextBlock { Text: "Ctrl+Space" },
                "the neutral menu keeps the check, swatch, shortcut and submenu indicator together");
            var skins = Choices(Find(menu, en ? "Pixel outfits" : "像素皮肤"));
            var actions = Choices(Find(menu, en ? "Pixel actions" : "像素动作"));
            Expect(skins.Length == 50 && actions.Length == 63 &&
                Equals(skins[0].Header, en ? "Bell Cat" : "黑猫铃铛") &&
                Equals(actions[^1].Header, en ? "Heart loop" : "爱心轨迹"), "localized native pet catalog");
            Click(skins[0]);
            Click(skins[^1]);
            for (int i = 0; pet.PetSkin != 49 && i < 150; i++) await Task.Delay(20);
            Expect(pet.PetSkin == 49 && pet.Content is Image { Source: WriteableBitmap { PixelWidth: 40, PixelHeight: 36 } }
                && !pet.Figure.Running, "last outfit wins the asynchronous first load and suspends classic animation");
            Click(actions[^1]);
            Expect(pet.PetSkin == 49 && pet.LastPetAction == 63 &&
                pet.PetAnimating != pet.Figure.ReducedMotion, "selected action respects reduced motion");
            for (int i = 0; i < 20; ++i)
            {
                int skin = pet.PetSkin, action = pet.LastPetAction;
                pet.ShufflePet();
                Expect(pet.PetSkin != skin && pet.LastPetAction != action, "shuffle avoids both previous choices");
            }
            Click(Find(pet.BuildOptions(), "Lefty"));
            Expect(pet.PetSkin < 0 && !pet.PetAnimating, "classic mode releases the pixel archive and timer");
        }
    }
}
