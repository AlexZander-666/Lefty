using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using D = System.Drawing;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckLeftyMotion()
    {
        var work = new D.Rectangle(-1920,-120,1920,1080);
        var size = new D.Size(156,130);
        foreach (var origin in new[] { work.Location, new D.Point(-156,830),new D.Point(-1000,390) })
        {
            var home = new D.Rectangle(origin,size);
            foreach (var action in new[] { TypingAvatar.IdleMove.Ride, TypingAvatar.IdleMove.Skate, TypingAvatar.IdleMove.Fly })
            {
                var trip = Enumerable.Range(0,121).Select(i => AvatarWindow.TripPosition(home,work,i/120d,action)).ToArray();
                Expect(trip[0] == origin && trip[^1] == origin && trip.All(p => work.Contains(new D.Rectangle(p,size))) &&
                    trip.Max(p => Math.Abs(p.X-origin.X)) >= size.Width*4 &&
                    (action != TypingAvatar.IdleMove.Fly || trip.Max(p => Math.Abs(p.Y-origin.Y)) > size.Height*2),
                    "dash and flight traverse the monitor without crossing a screen edge");
            }
            var path = Enumerable.Range(0,121).Select(i => AvatarWindow.HopPosition(home,work,i/120d)).ToArray();
            Expect(path[0] == origin && path[^1] == origin && path.All(p => work.Contains(new D.Rectangle(p,size))) &&
                path.Max(p => Math.Abs(p.X-origin.X)) >= size.Width &&
                path.Max(p => Math.Abs(p.Y-origin.Y)) >= size.Height*.8,
                "Lefty makes broad arcs inside the work area and lands at the original pixel");
        }
        var invalid = new AvatarOptions { Costume = (TypingAvatar.Outfit)999 };
        Expect(invalid.Normalized().Costume == TypingAvatar.Outfit.None, "unknown outfits safely fall back to the original");
        using var temp = new TemporaryOutfitFile();
        AvatarOptions options = new();
        int writes = 0;
        var pet = new AvatarWindow(options,false,value => { options = value; writes++; }, temp.Settings+".png")
            { Opacity = 0 };
        try
        {
            CaptureFiles.SaveTo(temp.Settings+".png",PictureTools.Blank(256,256));
            Expect(pet.BuildOptions().Items.OfType<MenuItem>().Any(b => Equals(b.Header,"我的人物")) &&
                !options.Portrait && writes == 0,"the first menu discovers a dormant portrait without selecting it");
            pet.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            D.Rectangle Where()
            {
                if (!Native.GetWindowRect(pet.Handle(),out var r)) throw new InvalidOperationException();
                return D.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
            }
            var home = Where();
            int recorded = writes;
            if (!pet.Figure.ReducedMotion)
            {
                var before = Native.GetForegroundWindow();
                Expect(pet.Figure.TryIdle(TypingAvatar.IdleMove.Hop), "a desktop jump starts while idle");
                pet.Figure.Advance(1);
                var peak = Where();
                Expect(peak.Top < home.Top && peak.Left != home.Left && before == Native.GetForegroundWindow(),
                    "the actual window travels without taking focus");
                pet.Figure.Advance(3);
                Expect(Where() == home && writes == recorded, "animation never persists temporary screen positions");
                pet.Figure.TryIdle(TypingAvatar.IdleMove.Hop);
                pet.Figure.Advance(1);
                pet.Strike();
                Expect(Where() == home && writes == recorded, "typing interrupts a jump at the saved position");
                var tricks = pet.BuildOptions().Items.OfType<MenuItem>().Single(b => Equals(b.Header,"来个活儿"));
                Expect(tricks.Items.Count == 18, "all eighteen built-in gestures can be requested");
                foreach (var choice in tricks.Items.OfType<MenuItem>().Take(3))
                {
                    choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    pet.Figure.Advance(1.6);
                    Expect(Where().Left != home.Left, "on-demand ride and flight move the desktop window");
                    pet.Figure.Advance(2.4);
                    Expect(Where() == home && writes == recorded,"on-demand trips land without moving the saved anchor");
                }
            }
            foreach (bool en in new[] { false,true })
            {
                pet.Configure(en);
                var wardrobe = pet.BuildOptions().Items.OfType<MenuItem>().Single(b => Equals(b.Header,en ? "Wardrobe" : "换装"));
                Expect(wardrobe.Items.Count == 9, "the original and eight outfits are reachable");
                foreach (MenuItem option in wardrobe.Items)
                {
                    option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Expect(option.Tag is TypingAvatar.Outfit outfit && options.Costume == outfit &&
                        pet.Figure.Costume == outfit && !options.Portrait,
                        "switch outfit without changing the saved portrait");
                }
            }
            Expect(AppearanceStore.Save(temp.Settings, AppearanceProfile.Default with { Avatar = options }) &&
                AppearanceStore.Load(temp.Settings).Avatar.Costume == TypingAvatar.Outfit.Headphones,
                "outfit selection survives relaunch");
            int classicWrites = writes;
            await CheckPetCatalog(pet);
            Expect(options.Costume == TypingAvatar.Outfit.Headphones && classicWrites == writes &&
                ReferenceEquals(pet.Content, pet.Figure) && Where() == home,
                "switching back preserves the classic outfit, saved anchor and settings");
            var rows = Enumerable.Repeat(new string('W',36),30).ToArray();
            var clip = new LeftyClip("sample","示例","Sample",1,[rows]);
            var bundle = new LeftyPack(1,[clip],[clip with { Id = "demo" }]);
            await pet.RefreshPack((_,_) => Task.FromResult<LeftyPack?>(bundle));
            await pet.RefreshPack((_,_) => throw new IOException());
            var groups = pet.BuildOptions().Items.OfType<MenuItem>().ToArray();
            var downloaded = groups.Single(b => Equals(b.Header,"Wardrobe")).Items.OfType<MenuItem>()
                .Single(b => Equals(b.Tag,"sample"));
            downloaded.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(options.ExtraOutfit == "sample","a failed update keeps the previous pack usable");
            if (!pet.Figure.ReducedMotion)
            {
                groups.Single(b => Equals(b.Header,"Do a trick")).Items.OfType<MenuItem>()
                    .Single(b => Equals(b.Tag,"demo")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Expect(pet.Figure.IdleAction == TypingAvatar.IdleMove.Extra,"downloaded animations play without restarting");
                pet.Strike();
                Expect(pet.Figure.IdleAction == TypingAvatar.IdleMove.None,"typing overrides downloaded motion");
            }
        }
        finally { pet.Close(); }
    }

    private sealed class TemporaryOutfitFile : IDisposable
    {
        private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("Lefty-outfit-");
        internal string Settings => Path.Combine(folder.FullName,"settings.json");
        public void Dispose() => folder.Delete(true);
    }
}
