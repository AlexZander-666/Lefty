using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;
using Forms = System.Windows.Forms;

namespace Luobi;

internal sealed partial class AvatarWindow
{
    // The native wardrobe is session-only. Keep the classic figure, local
    // portrait and downloaded outfit intact while a different visual is shown.
    private sealed class PetSprite
    {
        private readonly WriteableBitmap bitmap = new(LeftyPet.Width, LeftyPet.Height, 96, 96, PixelFormats.Bgra32, null);
        private readonly int[] shown = new int[LeftyPet.Width * LeftyPet.Height];
        internal readonly Image Visual;
        internal readonly LeftyPet Archive;
        internal PetSprite(LeftyPet archive)
        {
            Archive = archive;
            Visual = new Image { Source = bitmap, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(Visual, BitmapScalingMode.NearestNeighbor);
        }

        internal void Paint(LeftyPet.Clip clip, int frame, int skin, bool mirror)
        {
            Span<int> pixels = stackalloc int[LeftyPet.Width * LeftyPet.Height];
            Archive.Draw(clip, frame, skin, pixels);
            if (mirror)
                for (int i = 0; i < pixels.Length; i += LeftyPet.Width) pixels.Slice(i, LeftyPet.Width).Reverse();
            if (pixels.SequenceEqual(shown)) return;
            pixels.CopyTo(shown);
            bitmap.WritePixels(new Int32Rect(0, 0, LeftyPet.Width, LeftyPet.Height), shown, LeftyPet.Width * 4, 0);
        }
    }

    private readonly DispatcherTimer petTimer = new(DispatcherPriority.Background);
    internal Func<Task<LeftyPet?>> LoadPet { get; init; } = static () => Task.Run(() => LeftyPet.Load(LeftyPet.Path));
    private Task<LeftyPet?>? petLoad;
    private PetSprite? pet;
    private int petRequest, petAction, requestedSkin = -1, nextIdleAction;
    private long? pausedElapsed;
    private double petScaleX, petScaleY;
    private long petStart, petIdleDue;
    internal string? TrickHint { get; set; }
    internal int PetSkin { get; private set; } = -1;
    internal int LastPetAction { get; private set; }
    internal bool PetAnimating => petTimer.IsEnabled;

    private static int Different(int count, int previous)
    {
        if ((uint)previous >= count) return Random.Shared.Next(count);
        int value = Random.Shared.Next(count - 1);
        return value < previous ? value : value + 1;
    }

    internal void ShufflePet()
    {
        if (!IsVisible || press != null) return;
        _ = ChoosePet(Different(LeftyPet.Skins, requestedSkin), 1 + Different(LeftyPet.Actions, LastPetAction - 1), shuffle: true);
    }

    private async Task ChoosePet(int skin, int action, bool shuffle = false)
    {
        if (!IsVisible || press != null) return;
        int request = ++petRequest;
        requestedSkin = skin;
        if (pet == null)
        {
            // Never block editing or startup on LZMS. Rapid selections share
            // one decoder and only the most recent request may change Content.
            var pending = petLoad ??= LoadPet();
            var archive = await pending;
            if (request != petRequest) return;
            petLoad = null;
            if (archive == null)
            {
                requestedSkin = -1;
                if (!IsVisible) return;
                if (shuffle && !options.Portrait && !figure.ReducedMotion)
                    figure.TryIdle((TypingAvatar.IdleMove)Random.Shared.Next(1, (int)TypingAvatar.IdleMove.Extra), requested: true);
                else Say(L("请检查程序旁的 Lefty-pet.lzms。", "Check Lefty-pet.lzms next to Lefty.exe."),
                    Environment.TickCount64, updateStatus: true);
                return;
            }
            figure.InterruptIdle();
            pet = new PetSprite(archive);
            Content = pet.Visual;
        }
        PetSkin = skin;
        if (!IsVisible || press != null)
        {
            petAction = action;
            pausedElapsed = 0;
            return;
        }
        StartPetAction(action);
    }

    // A recording or scrolling snip hides this window temporarily. Keep
    // the decoded frames and the pose, but never run a hidden animation.
    private void PausePet()
    {
        petTimer.Stop();
        if (pet != null) pausedElapsed ??= Environment.TickCount64 - petStart;
    }

    private void ResumePet()
    {
        if (pet != null && IsVisible && press == null && pausedElapsed is { } elapsed)
            StartPetAction(petAction, automatic: true, elapsed: elapsed);
    }

    private void UseClassic(bool closing = false)
    {
        ++petRequest;
        requestedSkin = -1;
        petLoad = null;
        pausedElapsed = null;
        petTimer.Stop();
        if (pet == null) return;
        Land();
        pet = null;
        PetSkin = -1;
        petAction = 0;
        Content = closing ? null : figure;
    }

    private void PlayClassic(TypingAvatar.IdleMove move, LeftyClip? clip = null)
    {
        PauseChat();
        bool switching = pet != null;
        if (options.Portrait && portrait != null) Change(options with { Portrait = false });
        else UseClassic();
        int request = petRequest;
        void Play()
        {
            if (IsVisible && request == petRequest) figure.TryIdle(move, requested: true, clip: clip);
        }
        // Loaded reinitializes the classic clock. Start the requested trick after it.
        if (switching) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(Play));
        else Play();
    }

    private void InterruptAvatar()
    {
        // Opening the next menu interrupts motion, not an outfit still
        // decoding. Explicitly returning to classic invalidates the request.
        if (petLoad == null) ++petRequest;
        if (pet == null) figure.InterruptIdle();
        else StartPetAction(0);
    }

    private void PetHead()
    {
        if (pet == null) figure.Pet();
        else if (petAction == 0 && !figure.ReducedMotion) StartPetAction(11);
    }

    private void StartPetAction(int action, bool automatic = false, long elapsed = 0)
    {
        if (pet == null || !IsVisible) return;
        if (press == null) Land();
        if (!automatic) PauseChat();
        petAction = action;
        if (action != 0) LastPetAction = action;
        pausedElapsed = null;
        petStart = Environment.TickCount64 - elapsed;
        petIdleDue = petStart + 23_000;
        petScaleX = petScaleY = 0;
        if (action != 0 && !options.StayPut && !figure.ReducedMotion && Native.GetWindowRect(this.Handle(), out var r))
        {
            var home = D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            var work = Forms.Screen.FromRectangle(home).WorkingArea;
            if (work.Contains(home))
            {
                var clip = pet.Archive.Clips[action];
                double unit = home.Height / (double)LeftyPet.Height;
                static double Fit(int low, int high, int before, int after, double unit)
                {
                    int span = Math.Max(-low, high);
                    if (span == 0) return 0;
                    double scale = Math.Min(unit, Math.Max(before, after) / (double)span);
                    return (before > after) == (-low > high) ? scale : -scale;
                }
                petScaleX = Fit(clip.Left, clip.Right, home.Left - work.Left, work.Right - home.Right, unit);
                petScaleY = Fit(clip.Top, clip.Bottom, home.Top - work.Top, work.Bottom - home.Bottom, unit);
                if (petScaleX != 0 || petScaleY != 0)
                {
                    hopHome = home;
                    hopWork = work;
                    lastPosition = home.Location;
                }
            }
        }
        StepPet();
    }

    private void StepPet()
    {
        petTimer.Stop();
        if (pet == null || !IsVisible) return;
        long now = Environment.TickCount64;
        var clip = pet.Archive.Clips[petAction];
        long elapsed = now - petStart;
        bool still = figure.ReducedMotion;
        if (!still && petAction != 0 && elapsed >= clip.Duration)
        {
            StartPetAction(0, automatic: true);
            return;
        }
        if (!still && petAction == 0 && now >= petIdleDue && !options.Still && !menuOpen &&
            press == null && !zoomQueued && !saveZoom.IsEnabled && Speech == null)
        {
            StartPetAction(1 + nextIdleAction++ % LeftyPet.Actions, automatic: true);
            return;
        }
        // Use elapsed time instead of advancing by one frame per dispatcher
        // tick. Delayed callbacks skip stale frames rather than stretch a trick.
        int ms = still ? clip.Duration / 2 : (int)(elapsed % clip.Duration);
        int interval = clip.Duration / clip.Count;
        int index = ms / interval;
        if (hopHome is { } home && petAction != 0)
        {
            var delta = pet.Archive.Position(clip, index);
            double gain = Math.Min(1, (clip.Duration - ms) / (.16 * clip.Duration));
            gain = gain * gain * (3 - 2 * gain);
            MoveWithoutFocus(new D.Point(
                Math.Clamp(home.Left + (int)Math.Round(delta.X * petScaleX * gain), hopWork.Left, hopWork.Right - home.Width),
                Math.Clamp(home.Top + (int)Math.Round(delta.Y * petScaleY * gain), hopWork.Top, hopWork.Bottom - home.Height)));
        }
        pet.Paint(clip, index, PetSkin, petScaleX < 0);
        if (still) return;
        int delay = petAction == 0
            ? pet.Archive.IdleFrameDelay(ms, options.Still ? long.MaxValue : petIdleDue - now)
            : interval - ms % interval;
        petTimer.Interval = TimeSpan.FromMilliseconds(delay);
        petTimer.Start();
    }
}
