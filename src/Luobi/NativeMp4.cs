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
    private static TimeSpan Time(int frame) => TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / Fps);

    private delegate int SupplyFrame(nint pixels, int size, out long start, out long duration);

    [DllImport("Lefty.Windows.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int EncodeMp4(string path, int width, int height, int fps, SupplyFrame supply,
        Microsoft.Win32.SafeHandles.SafeWaitHandle abort, out int created);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern void RtlMoveMemory(nint destination, nint source, nuint bytes);

    internal static async Task<bool> RecordAsync(Rectangle area, string path, CancellationToken token,
        Action<Graphics, int>? draw = null, Action? firstFrame = null, Func<TimeSpan>? elapsed = null)
    {
        if (token.IsCancellationRequested || !RegionRecorder.ValidOutput(path, "mp4") ||
            area.Width is < 6 or > 8192 || area.Height is < 6 or > 8192 ||
            (long)area.Width * area.Height > 9_000_000) return false;
        string folder = RegionRecorder.LocalRecordingFolder(Path.GetDirectoryName(path)!);
        path = Path.Combine(folder, Path.GetFileName(path));
        // Normal stop ends the sample stream. Only abort WinRT if the encoder fails to finish.
        using var abort = new CancellationTokenSource();
        using var watchdog = token.Register(() => abort.CancelAfter(TimeSpan.FromSeconds(4)));
        // The capture never reads outside the selected rectangle, even for odd dimensions.
        int w = (area.Width + 1) & ~1, h = (area.Height + 1) & ~1;
        var clock = new Stopwatch();
        elapsed ??= () => clock.Elapsed;
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        int frame = 0, slot = 0;
        void Capture()
        {
            using var graphics = Graphics.FromImage(bitmap);
            if (draw != null) draw(graphics, frame);
            else graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
        }

        // Windows can take longer to prepare a cold encoder than the user
        // spends recording. Keep one selected frame before the first await.
        // A stop during setup may drain this frame, never take another one.
        token.ThrowIfCancellationRequested();
        Capture();
        clock.Start();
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
                    if (token.IsCancellationRequested || slot >= 600 * Fps) return 0;
                    Capture();
                }
                var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try
                {
                    // The Media Foundation RGB source is bottom-up. Read only the selected pixels.
                    for (int y = 0; y < h; y++)
                        RtlMoveMemory(pixels + (h - 1 - y) * w * 4, data.Scan0 + y * data.Stride, (nuint)(w * 4));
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
            if (!RegionRecorder.LocalRecordingFolder(folder).Equals(folder, StringComparison.OrdinalIgnoreCase)) return false;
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
