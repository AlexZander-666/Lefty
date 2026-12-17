using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

// Windows' built-in H.264 pipeline. Stop by ending the sample stream so the MP4 index is flushed.
internal static class NativeMp4
{
    private const int Fps = 24;
    internal const int MaxSeconds = 600;
    private static TimeSpan Time(int frame) => TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / Fps);

    // The native bridge serializes frame requests. Keep slow driver calls
    // outside the clock lock so the dispatcher can always pause or stop.
    internal sealed class Timeline
    {
        private readonly Stopwatch clock = new();
        private bool reading;
        private TaskCompletionSource? draining;
        internal TimeSpan Elapsed { get { lock (clock) return clock.Elapsed; } }
        internal bool Paused { get { lock (clock) return !clock.IsRunning; } }
        internal Task PauseAsync()
        {
            lock (clock)
            {
                clock.Stop();
                if (!reading) return Task.CompletedTask;
                return (draining ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
        }
        internal void Resume()
        {
            lock (clock)
            {
                if (draining != null) return;
                clock.Start();
                Monitor.PulseAll(clock);
            }
        }
        internal bool Read(Action capture, CancellationToken token)
        {
            while (true)
            {
                lock (clock)
                {
                    while (!clock.IsRunning && !token.IsCancellationRequested) Monitor.Wait(clock, 50);
                    if (token.IsCancellationRequested || clock.Elapsed.TotalSeconds >= MaxSeconds) return false;
                    reading = true;
                }
                bool accepted;
                try { capture(); }
                finally
                {
                    lock (clock)
                    {
                        reading = false;
                        accepted = draining == null;
                        draining?.TrySetResult();
                        draining = null;
                    }
                }
                // A pause crossed this read. Never publish its pixels, even if
                // the user immediately resumes. Overwrite them after resume.
                if (accepted) return true;
            }
        }
    }

    private delegate int SupplyFrame(nint pixels, int size, out long start, out long duration);

    [DllImport("Lefty.Windows.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int EncodeMp4(string path, int width, int height, int fps, SupplyFrame supply,
        Microsoft.Win32.SafeHandles.SafeWaitHandle abort, out int created);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern void RtlMoveMemory(nint destination, nint source, nuint bytes);

    // The Windows H.264 encoder can reject widths <= 144, heights <= 48 or sides > 4096
    // with MF_E_TRANSFORM_TYPE_NOT_SET before it requests a single frame.
    private static Size ContentSize(Size source)
    {
        int edge = Math.Max(source.Width, source.Height);
        if (edge <= 4096) return source;
        int Fit(int side) => Math.Max(1, (side * 4096 + edge / 2) / edge);
        return new Size(Fit(source.Width), Fit(source.Height));
    }

    internal static Size OutputSize(Size source)
    {
        var content = ContentSize(source);
        return new Size(Math.Max(146, (content.Width + 1) & ~1), Math.Max(50, (content.Height + 1) & ~1));
    }

    internal static async Task<bool> RecordAsync(Rectangle area, string path, CancellationToken token,
        Action<Graphics, int>? draw = null, Action? firstFrame = null, Func<TimeSpan>? elapsed = null,
        Func<bool>? discard = null, Timeline? timeline = null)
    {
        if (token.IsCancellationRequested || !RegionRecorder.ValidOutput(path, "mp4") ||
            !CaptureArea.ValidRecording(area)) return false;
        string folder = RegionRecorder.LocalRecordingFolder(Path.GetDirectoryName(path)!);
        path = Path.Combine(folder, Path.GetFileName(path));
        // Normal stop ends the sample stream. Only abort WinRT if the encoder fails to finish.
        using var abort = new CancellationTokenSource();
        using var watchdog = token.Register(() => abort.CancelAfter(TimeSpan.FromSeconds(4)));
        // The capture never reads outside the selected rectangle, even for odd dimensions.
        var content = ContentSize(area.Size);
        var output = OutputSize(area.Size);
        int w = output.Width, h = output.Height;
        timeline ??= new Timeline();
        elapsed ??= () => timeline.Elapsed;
        using var capture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        // Allocate a second canvas only for selections outside the codec limits.
        using var canvas = content != area.Size || w - content.Width > 1 || h - content.Height > 1
            ? new Bitmap(Math.Max(146, content.Width), Math.Max(50, content.Height), PixelFormat.Format32bppRgb) : null;
        var bitmap = canvas ?? capture;
        int frame = 0, slot = 0;
        void Capture()
        {
            using (var graphics = Graphics.FromImage(capture))
            {
                if (draw != null) draw(graphics, frame);
                else graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            }
            if (canvas == null) return;
            using var fit = Graphics.FromImage(canvas);
            var target = new Rectangle((canvas.Width - content.Width) / 2, (canvas.Height - content.Height) / 2,
                content.Width, content.Height);
            fit.DrawImage(capture, target, 0, 0, area.Width, area.Height, GraphicsUnit.Pixel);
        }

        // Windows can take longer to prepare a cold encoder than the user
        // spends recording. Keep one selected frame before the first await.
        // A stop during setup may drain this frame, never take another one.
        token.ThrowIfCancellationRequested();
        Capture();
        timeline.Resume();
        firstFrame?.Invoke();
        int Supply(nint pixels, int size, out long start, out long duration)
        {
            start = duration = 0;
            if (pixels == 0 || size != w * h * 4) return -1;
            try
            {
                if (frame > 0)
                {
                    var delay = Time(slot) - elapsed();
                    if (!token.IsCancellationRequested && delay > TimeSpan.Zero) token.WaitHandle.WaitOne(delay);
                    // Advance the timeline past missed samples instead of
                    // taking a burst of duplicate frames to catch up.
                    slot = Math.Max(slot, (int)(elapsed().Ticks * Fps / TimeSpan.TicksPerSecond));
                    if (token.IsCancellationRequested || slot >= MaxSeconds * Fps) return 0;
                    if (!timeline.Read(Capture, token)) return 0;
                }
                var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try
                {
                    // Bottom-up BGRA. As in native/media/framecopy.h, extend
                    // odd edges from inside the selection, never from the desktop.
                    for (int y = 0; y < h; y++)
                    {
                        nint row = pixels + (h - 1 - y) * w * 4;
                        nint source = data.Scan0 + Math.Min(y, data.Height - 1) * data.Stride;
                        RtlMoveMemory(row, source, (nuint)(data.Width * 4));
                        if (data.Width < w)
                            Marshal.WriteInt32(row, data.Width * 4, Marshal.ReadInt32(row, (data.Width - 1) * 4));
                    }
                }
                finally { bitmap.UnlockBits(data); }
                start = Time(slot).Ticks;
                duration = Time(slot + 1).Ticks - start;
                frame++;
                slot++;
                return 1;
            }
            catch (Exception) { return -1; } // No exception crosses the native callback.
        }

        string temp = Path.Combine(folder, Path.GetRandomFileName());
        int created = 0;
        bool published = false;
        try
        {
            // WinRT blocking waits require an MTA. The native call owns each buffer
            // until Processed and drains any active callback before returning.
            int status = await Task.Run(() => EncodeMp4(temp, w, h, Fps, Supply,
                abort.Token.WaitHandle.SafeWaitHandle, out created)).ConfigureAwait(false);
            if (status != 0 || abort.IsCancellationRequested || frame == 0) return false;
            if (!RegionRecorder.LocalRecordingFolder(folder).Equals(folder, StringComparison.OrdinalIgnoreCase) ||
                discard?.Invoke() == true) return false;
            try { File.Move(temp, path); }
            catch (IOException) when (File.Exists(path)) { return false; }
            published = true;
            return true;
        }
        finally
        {
            if (!published && created != 0) File.Delete(temp);
        }
    }
}
