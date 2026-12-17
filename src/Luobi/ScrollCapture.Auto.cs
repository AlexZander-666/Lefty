using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class ScrollCapture
{
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);

    internal readonly record struct WheelTarget(nint Root, nint Child, uint Pid, uint Tid, Rectangle Bounds);

    // Automatic sampling is always on. Moving the document is separate,
    // opt-in and strictly one wheel request per confirmed advance.
    internal sealed class WheelDriver(int viewportHeight)
    {
        private WheelTarget? bound;
        private long due, sent;
        internal bool Active => bound != null;
        internal void Start(WheelTarget original, WheelTarget? currentTarget, long now)
        {
            bound = currentTarget == original ? original : null;
            due = now + 250;
            sent = 0;
        }
        internal void Stop() => bound = null;
        internal void Progress(long now)
        {
            if (!Active) return;
            sent = 0;
            due = Math.Max(due, now + 220);
        }
        internal void Tick(WheelTarget? currentTarget, long now, bool idle, Func<WheelTarget, bool> post)
        {
            if (bound is not { } target) return;
            if (target != currentTarget || (sent != 0 && now - sent > 2100)) { Stop(); return; }
            if (!idle || now < due || sent != 0) return;
            if (!post(target)) { Stop(); return; }
            sent = now;
            // Short selections have less spare overlap. Let each detent
            // settle before requesting another, even on a fast machine.
            due = now + Math.Clamp(700 - viewportHeight / 4, 480, 660);
        }
    }

    // The sampler is single-flight. Keep the previous sample untouched for
    // comparison and reuse the other array, without pooling desktop pixels.
    internal sealed class ProbeBuffers
    {
        private byte[]? current, previous;

        internal byte[] Next(int size)
        {
            (previous, current) = (current, previous);
            if (current == null || current.Length != size) current = new byte[size];
            return current;
        }
    }

    internal sealed partial class Session
    {
        private readonly WheelDriver wheel;
        private WheelTarget? originalTarget;
        private static readonly int[] WheelModifiers = [2, 16, 17, 18, 91, 92];
        private System.Drawing.Point Center => new(area.Left + area.Width / 2, area.Top + area.Height / 2);

        private WheelTarget? WheelReceiver(bool requireForeground = true)
        {
            if (Program.Testing || read != Snip.Read || Center.X is < short.MinValue or > short.MaxValue ||
                Center.Y is < short.MinValue or > short.MaxValue) return null;
            var root = DocumentAt(area);
            if (root == 0 || (requireForeground && root != Native.GetForegroundWindow()) || IsIconic(root) ||
                !IsWindowVisible(root) || !IsWindowEnabled(root) || !Native.GetWindowRect(root, out var r)) return null;
            var child = WindowFromPoint(Center);
            if (child == 0 || GetAncestor(child, 2) != root || !IsWindowEnabled(child)) return null;
            uint tid = Native.GetWindowThreadProcessId(child, out uint pid);
            if (tid == 0 || pid == 0 || pid == Environment.ProcessId ||
                Native.GetWindowThreadProcessId(root, out uint owner) == 0 || owner != pid) return null;
            return new(root, child, pid, tid, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
        }

        private bool PostWheel(WheelTarget target)
        {
            // Never send system-wide input or move the actual pointer.
            int point = Center.Y << 16 | (Center.X & 0xffff);
            return target == WheelReceiver() && PostMessageW(target.Child, 0x020A, -120 << 16, point);
        }

        private void ToggleWheel()
        {
            if (wheel.Active) wheel.Stop();
            else if (IsCurrent && autoScroll.IsEnabled && originalTarget is { } target)
                wheel.Start(target, WheelReceiver(), Environment.TickCount64);
            UpdateButtons();
        }

        private DispatcherTimer? sampler;
        private byte[]? lastProbe;
        private bool probing, tracking;
        private CancellationTokenSource? collecting;
        private int unchanged;
        private static readonly TimeSpan ActiveInterval = TimeSpan.FromMilliseconds(18);
        private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(42);

        // Use one serial screen reader independent of WPF's dispatcher and
        // the stitcher. When full, wait for space BEFORE taking another frame.
        // A completed read always has a slot, even when Finish stops collection.
        private async Task CollectFrames(ChannelWriter<BitmapSource> writer, CancellationToken stop)
        {
            Exception? failure = null;
            int interval = Math.Clamp(area.Width * area.Height / 300_000, 16, 40);
            try
            {
                while (await writer.WaitToWriteAsync(stop).ConfigureAwait(false))
                {
                    stop.ThrowIfCancellationRequested();
                    long start = Environment.TickCount64;
                    var frame = read(area);
                    if (!frame.IsFrozen || !writer.TryWrite(frame)) throw new InvalidOperationException();
                    int delay = interval - (int)(Environment.TickCount64 - start);
                    if (delay > 0) await Task.Delay(delay, stop).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex) { failure = ex; }
            finally { writer.TryComplete(failure); }
        }

        private async Task CaptureBurst()
        {
            // Without capture exclusion the controller may cover the document.
            // The dispatcher must hide it before each read in that case.
            if (!backgroundReader || (!controlsExcluded && read == Snip.Read))
            {
                await ReadAndJoin();
                return;
            }
            long bytes = ((area.Width * 3L + 3) & ~3L) * area.Height;
            int capacity = (int)Math.Clamp(64L * 1024 * 1024 / bytes, 1, 4);
            var queue = Channel.CreateBounded<BitmapSource>(new BoundedChannelOptions(capacity)
                { SingleReader = true, SingleWriter = true });
            using var stop = collecting = new CancellationTokenSource();
            var reader = Task.Run(() => CollectFrames(queue.Writer, stop.Token));
            try
            {
                int still = 0;
                await foreach (var frame in queue.Reader.ReadAllAsync())
                {
                    if (!IsCurrent || limitReached) break;
                    tracking = false;
                    await ReadAndJoin(buffered:frame);
                    if (tracking) still = 0;
                    else if (retryNeeded || ++still >= 2) stop.Cancel();
                }
            }
            catch (Exception) { ReadFailed(); }
            finally
            {
                stop.Cancel();
                await reader;
                collecting = null;
            }
        }

        private void StartAuto()
        {
            if (sampler != null || current != this) return;
            lastProbe = null;
            unchanged = 0;
            sampler = new DispatcherTimer(DispatcherPriority.Input) { Interval = ActiveInterval };
            sampler.Tick += Sample;
            sampler.Start();
        }

        private void StopAuto()
        {
            collecting?.Cancel();
            wheel.Stop();
            UpdateButtons();
            if (sampler == null) return;
            sampler.Stop();
            sampler.Tick -= Sample;
            sampler = null;
            lastProbe = null;
            tracking = false;
        }

        private async void Sample(object? sender, EventArgs args)
        {
            if (sampler == null || sampler != sender) return;
            if (wheel.Active)
            {
                foreach (int key in WheelModifiers)
                    if ((Native.GetAsyncKeyState(key) & 0x8000) != 0) { wheel.Stop(); break; }
                if (!autoScroll.IsPressed && Native.LeftDown) wheel.Stop();
                wheel.Tick(WheelReceiver(), Environment.TickCount64,
                    CanSample && !probing && !tracking && !retryNeeded && !autoScroll.IsPressed, PostWheel);
                if (!wheel.Active) UpdateButtons();
            }
            if (probing || !CanSample) return;
            probing = true;
            try
            {
                // While rows keep arriving take the next frame directly.
                // Waiting for the wheel to stop can skip a whole viewport.
                if (!tracking && !wheel.Active && sequence != null && probe is { } sample)
                {
                    if (!Native.GetWindowRect(this.Handle(), out var r)) return;
                    var bar = controlsExcluded ? Rectangle.Empty : Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    if (bar.Contains(area)) { Place(); await CaptureView(); return; }
                    var pixels = await Task.Run(() => sample(area, bar), closed.Token);
                    if (sampler == null || sampler != sender) return;
                    if (!CanSample) { lastProbe = null; return; }
                    if (lastProbe != null && pixels.AsSpan().SequenceEqual(lastProbe))
                    {
                        lastProbe = pixels;
                        if (++unchanged == 6) sampler.Interval = IdleInterval;
                        // A full refresh also catches movement between probe bands.
                        if (unchanged < 10) return;
                    }
                    lastProbe = pixels;
                }
                else lastProbe = null;
                unchanged = 0;
                var interval = probe == null && !tracking && !wheel.Active ? IdleInterval : ActiveInterval;
                if (sampler.Interval != interval) sampler.Interval = interval;
                tracking = false;
                await CaptureView();
            }
            catch (Exception)
            {
                if (sampler != sender || current != this) return;
                // A driver may reject narrow GDI+ reads while BitBlt works.
                // Fall back to full frames without asking for a manual click.
                probe = null;
                lastProbe = null;
                await CaptureView();
            }
            finally { probing = false; }
        }

    }

    internal static byte[] ProbeScreen(Rectangle area, Rectangle bar, ProbeBuffers? buffers = null)
    {
        // Read only inside the selected rectangle. Ignore our own preview
        // so that each successful append cannot trigger another one.
        const int bands = 5;
        int h = Math.Min(12, area.Height / bands);
        using var probe = new System.Drawing.Bitmap(area.Width, h * bands, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = System.Drawing.Graphics.FromImage(probe))
        {
            for (int i = 0; i < bands; ++i)
            {
                int y = area.Top + (2 * i + 1) * area.Height / (2 * bands) - h / 2;
                var strip = new Rectangle(area.Left, y, area.Width, h);
                graphics.CopyFromScreen(area.Left, y, 0, i * h, strip.Size);
                var cover = Rectangle.Intersect(strip, bar);
                if (cover.Width > 0 && cover.Height > 0)
                    graphics.FillRectangle(System.Drawing.Brushes.Black, cover.Left - area.Left, i * h, cover.Width, h);
            }
        }
        // A page with regular line spacing can put *every* horizontal
        // sample in the whitespace. Cross those gaps with vertical samples.
        int w = Math.Min(10, area.Width / 3);
        using var columns = new System.Drawing.Bitmap(w * 3, area.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = System.Drawing.Graphics.FromImage(columns))
        {
            for (int i = 0; i < 3; i++)
            {
                int x = area.Left + (2 * i + 1) * area.Width / 6 - w / 2;
                var strip = new Rectangle(x, area.Top, w, area.Height);
                graphics.CopyFromScreen(x, area.Top, i * w, 0, strip.Size);
                var cover = Rectangle.Intersect(strip, bar);
                if (cover.Width > 0 && cover.Height > 0)
                    graphics.FillRectangle(System.Drawing.Brushes.Black, i * w, cover.Top - area.Top, w, cover.Height);
            }
        }
        int offset = probe.Width * probe.Height * 3;
        int size = offset + columns.Width * columns.Height * 3;
        var pixels = buffers?.Next(size) ?? new byte[size];
        Snip.FreezePixels(probe).CopyPixels(pixels, probe.Width * 3, 0);
        Snip.FreezePixels(columns).CopyPixels(pixels, columns.Width * 3, offset);
        return pixels;
    }
}
