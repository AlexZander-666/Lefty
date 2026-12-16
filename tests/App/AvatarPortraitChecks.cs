using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckAvatarPortrait()
    {
        CheckIdleMoves();
        var folder = Directory.CreateTempSubdirectory("Lefty-avatar-");
        string source = Path.Combine(folder.FullName, "source.png");
        string saved = Path.Combine(folder.FullName, "avatar.png");
        try
        {
            var wide = PictureTools.Paint(1024, 512, dc =>
            {
                dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 256, 512));
                dc.DrawRectangle(Brushes.Blue, null, new Rect(384, 0, 256, 512));
                dc.DrawRectangle(Brushes.Red, null, new Rect(768, 0, 256, 512));
            });
            CaptureFiles.SaveTo(source, wide);
            var portrait = AvatarPortrait.Decode(source);
            File.Delete(source);
            Expect(portrait is { IsFrozen: true, PixelWidth: 256, PixelHeight: 256 } &&
                PictureTools.ColorAt(portrait, 128, 128) == Colors.Blue,
                "the portrait is independent of its original image");
            AvatarPortrait.Save(wide, saved);
            using (var input = File.OpenRead(saved))
            {
                var frame = new PngBitmapDecoder(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                var edge = new byte[4];
                new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0)
                    .CopyPixels(new Int32Rect(10, 128, 1, 1), edge, 4, 0);
                Expect(frame.PixelWidth == 256 && frame.PixelHeight == 256 && edge[3] == 0 &&
                    PictureTools.ColorAt(frame, 128, 128) == Colors.Blue,
                    "avatar storage keeps only a square center crop with transparency");
                try { AvatarPortrait.Save(PictureTools.Blank(32, 32), saved); }
                catch (IOException) { }
            }
            Expect(folder.GetFiles().Length == 1 && AvatarPortrait.Load(saved) is { } retained &&
                PictureTools.ColorAt(retained, 128, 128) == Colors.Blue,
                "a locked avatar keeps its old pixels without leaving a partial file");
            var jpeg = new JpegBitmapEncoder();
            var metadata = new BitmapMetadata("jpg") { Title = "Synthetic portrait" };
            jpeg.Frames.Add(BitmapFrame.Create(PictureTools.Blank(32, 64), null, metadata, null));
            using (var output = File.Create(source)) jpeg.Save(output);
            var photo = AvatarPortrait.Decode(source);
            Expect(photo.Metadata == null, "the normalized JPEG carries no source metadata");
            AvatarPortrait.Save(photo, saved);
            Expect(AvatarPortrait.Load(saved) is { IsFrozen: true } replaced &&
                PictureTools.ColorAt(replaced, 128, 128) == Colors.White,
                "a JPEG portrait can replace the old avatar");
            using (var file = File.OpenWrite(source)) file.SetLength(16 * 1024 * 1024 + 1);
            Expect(AvatarPortrait.Load(source) == null, "oversized portrait files are refused");
            CaptureFiles.SaveTo(source, PictureTools.Blank(8193, 1));
            Expect(AvatarPortrait.Load(source) == null, "excessive avatar dimensions are refused");
            File.WriteAllBytes(source, [137, 80, 78, 71]);
            Expect(AvatarPortrait.Load(source) == null && AvatarPortrait.Load(saved + ".missing") == null,
                "corrupt or missing portraits fall back to the built-in avatar");
        }
        finally { folder.Delete(true); }
    }

    private static uint SpritePixel(BitmapSource image, Rect bounds, int x, int y)
    {
        int px = (int)(bounds.Left + (x-84)*bounds.Width/1080);
        int py = (int)(bounds.Top + (y-150)*bounds.Height/900);
        var sample = new uint[1];
        image.CopyPixels(new Int32Rect(px,py,1,1),sample,4,0);
        return sample[0];
    }

    private static void CheckIdleMoves()
    {
        var buddy = new TypingAvatar(false);
        buddy.Customize(Colors.White,null);
        buddy.Measure(new Size(180,150));
        buddy.Arrange(new Rect(0,0,180,150));
        RenderTargetBitmap Frame(string? name = null)
        {
            buddy.UpdateLayout();
            var image = new RenderTargetBitmap(180,150,96,96,PixelFormats.Pbgra32);
            image.Render(buddy);
            if (snapshots != null && name != null)
                CaptureFiles.SaveTo(Path.Combine(snapshots,"avatar-lefty-" + name + ".png"),image);
            return image;
        }
        uint At(BitmapSource image, int x, int y) => SpritePixel(image,buddy.SpriteBounds,x,y);
        var rest = Frame("stand");
        Expect(At(rest,155,190) == 0 && At(rest,617,320) == 0xff353535 && At(rest,838,487) == 0 &&
            At(rest,460,977) == 0xffffffff && At(rest,652,977) == 0xffffffff && At(rest,553,988) == 0 &&
            At(rest,510,680) == 0xff000000 && At(rest,715,726) == 0xff000000 &&
            At(rest,600,790) == 0xffffffff && At(rest,570,921) == 0xffc8c8c8,
            "the monochrome bolt has two plain eyes, the lower shadow, two white feet and a clear notch");
        buddy.Customize(Colors.Silver,null);
        Expect(At(Frame(),600,790) == 0xffc0c0c0,"changing tint replaces the resting bolt immediately");
        buddy.Customize(Colors.White,null);
        buddy.Measure(new Size(144,120));
        buddy.Arrange(new Rect(0,0,144,120));
        var resized = Frame();
        Expect(At(resized,617,320) == 0xff353535 && At(resized,600,790) == 0xffffffff,
            "a resized bolt snaps to the new grid without its previous tint");
        buddy.Measure(new Size(180,150));
        buddy.Arrange(new Rect(0,0,180,150));
        var frame = new uint[180*150];
        var costumes = new System.Collections.Generic.HashSet<int>();
        foreach (var costume in Enum.GetValues<TypingAvatar.Outfit>())
        {
            buddy.Costume = costume;
            var image = Frame("outfit-" + costume);
            image.CopyPixels(frame,180*4,0);
            var hash = new HashCode();
            bool color = false;
            foreach (uint pixel in frame)
            {
                hash.Add(pixel);
                color |= (byte)pixel != (byte)(pixel >> 8) || (byte)pixel != (byte)(pixel >> 16);
            }
            Expect(costumes.Add(hash.ToHashCode()) && At(image,510,690) == 0xff000000 &&
                At(image,715,690) == 0xff000000 &&
                color == (costume is TypingAvatar.Outfit.Santa or TypingAvatar.Outfit.Spring),
                $"Lefty {costume} has a distinct silhouette, visible eyes and the intended palette");
        }
        buddy.Costume = TypingAvatar.Outfit.None;
        var jumps = new System.Collections.Generic.List<double>();
        buddy.TravelProgress += jumps.Add;
        foreach (var gesture in Enum.GetValues<TypingAvatar.IdleMove>())
        {
            if (gesture is TypingAvatar.IdleMove.None or TypingAvatar.IdleMove.Extra) continue;
            jumps.Clear();
            Expect(buddy.CanChat && buddy.TryIdle(gesture) && !buddy.CanChat,"Lefty starts " + gesture);
            var poses = new System.Collections.Generic.HashSet<int>();
            bool crisp = true, contact = false;
            for (int i = 1; i <= 40; i++)
            {
                buddy.Advance(.1);
                var image = Frame(i is 4 or 12 or 22 or 32 ? $"{gesture}-{i}" : null);
                image.CopyPixels(frame,180*4,0);
                var hash = new HashCode();
                foreach (uint pixel in frame)
                {
                    crisp &= pixel >> 24 is 0 or 255 && (byte)pixel == (byte)(pixel >> 8) &&
                        (byte)pixel == (byte)(pixel >> 16);
                    hash.Add(pixel);
                }
                poses.Add(hash.ToHashCode());
                if (gesture == TypingAvatar.IdleMove.Sip)
                    contact |= At(image,573,780) == 0xff353535 && At(image,593,780) == 0xffffffff;
                if (gesture == TypingAvatar.IdleMove.Doodle && i == 20)
                    contact = At(image,607,957) == 0xff000000 && At(image,525,933) == 0xff7e7e7e;
            }
            Expect(crisp && poses.Count >= 4 && buddy.CanChat && buddy.LeftPress == 0 && buddy.RightPress == 0,
                $"Lefty {gesture} advances on a crisp grid and finishes without typing ({poses.Count} poses)");
            if (gesture is TypingAvatar.IdleMove.Sip or TypingAvatar.IdleMove.Doodle)
                Expect(contact,"Lefty prop makes contact during " + gesture);
            if (gesture is TypingAvatar.IdleMove.Hop or TypingAvatar.IdleMove.Fly or TypingAvatar.IdleMove.Ride or TypingAvatar.IdleMove.Skate)
            {
                Expect(jumps.Count == 41 && jumps[0] == 0 && jumps[^1] == 1 &&
                    jumps.TrueForAll(value => value is >= 0 and <= 1),"one complete travel timeline lands at home");
                jumps.Clear();
            }
            else Expect(jumps.Count == 0,"a stationary gesture cannot move the window");
            buddy.TryIdle(gesture);
            buddy.Advance(1.2);
            buddy.Tap(true);
            buddy.Advance(.16);
            Expect(buddy.IdleAction == TypingAvatar.IdleMove.None && buddy.LeftPress > .9 && !buddy.CanChat &&
                At(Frame(),448,920) == 0xffffffff && At(Frame(),808,920) == 0xffc8c8c8,
                "typing interrupts " + gesture + " and only the left hand strikes");
            buddy.Advance(2);
        }
        Expect(jumps.Count == 3 && jumps[0] == 0 && jumps[1] is > 0 and < 1 && jumps[2] == 1,
            "typing interrupts a trip and returns home exactly once");
        buddy.TryIdle(TypingAvatar.IdleMove.Nap);
        buddy.Advance(1.4);
        buddy.Pet();
        buddy.Advance(.2);
        Expect(buddy.IdleAction == TypingAvatar.IdleMove.None && !buddy.CanChat &&
            At(Frame("heart"),288,405) == 0xffffffff,"petting wakes Lefty and raises a heart");
        buddy.Advance(2);
        buddy.Advance(45);
        Expect(buddy.IdleAction != TypingAvatar.IdleMove.None,"idle activity starts without user input");
        buddy.IdleMovesEnabled = false;
        buddy.Advance(60);
        Expect(buddy.IdleAction == TypingAvatar.IdleMove.None && !buddy.TryIdle(TypingAvatar.IdleMove.Sip),
            "idle moves can be turned off");
        buddy.IdleMovesEnabled = true;
        buddy.Customize(Colors.Silver,PictureTools.Blank(256,256));
        buddy.Advance(60);
        Expect(buddy.IdleAction == TypingAvatar.IdleMove.None && !buddy.TryIdle(TypingAvatar.IdleMove.Peek),
            "pixel gestures do not cover an imported portrait");
        var still = new TypingAvatar(true);
        still.Tap(true);
        still.Pet();
        still.Advance(.16);
        Expect(!still.Running && !still.TryIdle(TypingAvatar.IdleMove.Nap) && still.BodyBlend == 0 &&
            still.LeftPress == 0,"reduced motion leaves the sprite and clock still");
        var auto = new TypingAvatar(false);
        jumps.Clear();
        auto.TravelProgress += jumps.Add;
        auto.Advance(4);
        Expect(auto.IdleAction == TypingAvatar.IdleMove.Hop && jumps.Count == 1 && jumps[0] == 0,
            "the first idle action is a jump");
        auto.Advance(1);
        auto.IdleMovesEnabled = false;
        Expect(jumps.Count == 3 && jumps[^1] == 1,"disabling motion mid-jump signals a landing");
    }
}
