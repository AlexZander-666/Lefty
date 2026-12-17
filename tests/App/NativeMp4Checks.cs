using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace Luobi;

internal static partial class Checks
{
    [DllImport("Lefty.Windows.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int InspectMp4(string path, out int width, out int height, out long duration,
        long ticks, [Out] byte[]? image, int capacity);

    private static Task<(int Width, int Height, TimeSpan Duration)> VideoInfo(string path, bool clip = false) =>
        Task.Run(() =>
        {
            Marshal.ThrowExceptionForHR(InspectMp4(path, out int width, out int height, out long duration,
                clip ? -2 : -1, null, 0));
            return (width, height, TimeSpan.FromTicks(duration));
        });

    private static Task<MemoryStream> Thumbnail(string path, int milliseconds) => Task.Run(() =>
    {
        var bytes = new byte[512 * 1024];
        int size = InspectMp4(path, out _, out _, out _, TimeSpan.FromMilliseconds(milliseconds).Ticks, bytes, bytes.Length);
        Marshal.ThrowExceptionForHR(size);
        return new MemoryStream(bytes, 0, size, writable: false);
    });

    private static async Task CheckSlowFramePause()
    {
        var timeline = new NativeMp4.Timeline();
        using var release = new ManualResetEventSlim();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        timeline.Resume();
        var pending = Task.Run(() => timeline.Read(() =>
        {
            if (Interlocked.Increment(ref reads) != 1) return;
            entered.SetResult();
            release.Wait(stop.Token);
        }, stop.Token));
        try
        {
            await entered.Task.WaitAsync(stop.Token);
            var paused = timeline.PauseAsync();
            var position = timeline.Elapsed;
            Expect(!paused.IsCompleted && timeline.Paused && !pending.IsCompleted,
                "pause and status return while a synthetic capture is still blocked");
            release.Set();
            await paused.WaitAsync(stop.Token);
            Expect(!pending.IsCompleted && timeline.Elapsed == position && reads == 1,
                "the frame overlapping pause is never delivered to the encoder");
            timeline.Resume();
            Expect(await pending.WaitAsync(stop.Token) && reads == 2,
                "resume reads fresh pixels before supplying the next sample");
        }
        finally { release.Set(); stop.Cancel(); }
    }

    private static async Task CheckNativeMp4()
    {
        await CheckSlowFramePause();
        var folder = Directory.CreateTempSubdirectory("Lefty-native-mp4-");
        string path = Path.Combine(folder.FullName, "synthetic.mp4");
        try
        {
            // Follow the production path on a worker, including first-use folder creation.
            string instant = RegionRecorder.NewRecordingPath(folder.FullName, "mp4", DateTime.Now);
            using (var done = new CancellationTokenSource())
            {
                int drawn = 0;
                bool saved = await Task.Run(async () =>
                {
                    // Stop exactly after the first read. WinRT can complete the
                    // preparation await synchronously on a warmed-up machine.
                    return await NativeMp4.RecordAsync(new Rectangle(0, 0, 641, 359), instant, done.Token,
                        (graphics, _) =>
                        {
                            Interlocked.Increment(ref drawn);
                            graphics.Clear(Color.Gold);
                        }, firstFrame: done.Cancel);
                });
                Expect(saved && drawn == 1, $"stop during cold encoder setup finalizes only the pre-stop frame (saved={saved}, reads={drawn})");
                var firstClip = await VideoInfo(instant, clip: true);
                Expect(firstClip.Duration.Ticks > 0, "an immediate stop creates a playable MP4");
            }
            // The Windows encoder rejects tiny and ultra-wide frame sizes
            // before asking for a single sample. Never enlarge the screen read.
            foreach (var (size, encoded) in new[]
            {
                (new Size(127, 47), new Size(146, 50)),
                (new Size(4608, 576), new Size(4096, 512)),
                (new Size(903, 541), new Size(904, 542)),
                (new Size(2560, 1440), new Size(2560, 1440))
            })
            {
                string first = RegionRecorder.NewRecordingPath(folder.FullName, "mp4", DateTime.Now);
                using var shortStop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                bool exact = true;
                bool saved = await Task.Run(() => NativeMp4.RecordAsync(new Rectangle(Point.Empty, size),
                    first, shortStop.Token, (g, index) =>
                    {
                        exact &= g.VisibleClipBounds.Size == size;
                        g.Clear(Color.SteelBlue);
                        if (index == 2) shortStop.Cancel();
                    }));
                Expect(saved && exact, $"short recording reads exactly {size.Width} x {size.Height} pixels");
                var properties = await VideoInfo(first);
                Expect(properties.Width == encoded.Width && properties.Height == encoded.Height &&
                    properties.Duration.TotalMilliseconds >= 100, "short recording has readable dimensions and duration");
            }
            string slow = RegionRecorder.NewRecordingPath(folder.FullName, "mp4", DateTime.Now);
            var timeline = new NativeMp4.Timeline();
            using (var pauseStop = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
            {
                int captured = 0;
                var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                string pausedFile = RegionRecorder.NewRecordingPath(folder.FullName, "mp4", DateTime.Now.AddHours(1));
                var clip = Task.Run(() => NativeMp4.RecordAsync(new Rectangle(0,0,320,180), pausedFile,
                    pauseStop.Token, (g,index) =>
                    {
                        g.Clear(Color.Navy);
                        if (Interlocked.Increment(ref captured) == 2)
                        {
                            _ = timeline.PauseAsync();
                            paused.TrySetResult();
                        }
                        if (index == 4) pauseStop.Cancel();
                    }, timeline: timeline));
                await paused.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var frozen = timeline.Elapsed;
                await Task.Delay(300);
                bool stopped = Volatile.Read(ref captured) == 2 && timeline.Elapsed == frozen;
                timeline.Resume();
                Expect(await clip && stopped && captured == 6,
                    "pause freezes the MP4 clock and replaces the interrupted frame on resume");
                using var pausedEnd = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var second = new NativeMp4.Timeline();
                int count = 0;
                string stoppedFile = RegionRecorder.NewRecordingPath(folder.FullName,"mp4",DateTime.Now.AddHours(2));
                bool saved = await Task.Run(() => NativeMp4.RecordAsync(new Rectangle(0,0,320,180),stoppedFile,
                    pausedEnd.Token, (g,_) => { count++; g.Clear(Color.Teal); },
                    () => { _ = second.PauseAsync(); pausedEnd.CancelAfter(180); }, timeline: second));
                Expect(saved && count == 1, "stop during pause drains the first frame without another capture");
            }
            using (var delayed = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                bool saved = await Task.Run(() => NativeMp4.RecordAsync(new Rectangle(0, 0, 320, 180), slow,
                    delayed.Token, (g, index) =>
                    {
                        if (index == 1) Thread.Sleep(350); // Synthetic one-off capture stall.
                        g.Clear(index < 2 ? Color.Blue : Color.Gold);
                        if (index == 4) delayed.Cancel();
                    }));
                var duration = (await VideoInfo(slow)).Duration;
                Expect(saved && duration.TotalMilliseconds >= 400,
                    $"late frames keep wall time instead of compressing the recording ({duration.TotalMilliseconds:F0} ms)");
            }
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var area = new Rectangle(-100, -80, 319, 179);
            int frames = 0;
            void Draw(Graphics g, int index)
            {
                g.Clear(Color.DarkBlue);
                g.FillRectangle(Brushes.White, 298, 158, 21, 21);
                g.FillRectangle(Brushes.Gold, index * 8, 12, 32, 24);
                if (++frames == 24) stop.Cancel();
            }
            // Supply an exact 24 fps source for the frame-by-frame decode check.
            // Real elapsed time and skipped slots are tested by the stalled source above.
            TimeSpan SourceTime() => TimeSpan.FromTicks(frames * TimeSpan.TicksPerSecond / 24);
            Expect(await NativeMp4.RecordAsync(area, path, stop.Token, Draw, elapsed: SourceTime) && frames == 24,
                "Windows encodes a silent synthetic clip and flushes on stop");
            var info = await VideoInfo(path);
            Expect(info.Width == 320 && info.Height == 180 && info.Duration.TotalMilliseconds is >= 900 and <= 1100,
                "odd dimensions are padded and 24 synthetic frames last one second");
            using (var stream = await Thumbnail(path, 0))
            using (var image = new Bitmap(stream))
            {
                Expect(image.GetPixel(16, 24).R > 180 && image.GetPixel(16, 156).R < 60,
                    "first frame keeps the gold tile at the top of the selected region");
                Expect(image.GetPixel(319, 179).R > 180 && image.GetPixel(319, 168).R > 180 &&
                    image.GetPixel(308, 179).R > 180, "odd right and bottom edges repeat the final selected pixels");
            }
            using (var stream = await Thumbnail(path, 955))
            using (var image = new Bitmap(stream))
            {
                Expect(image.GetPixel(192, 24).R > 180 && image.GetPixel(16, 24).R < 60 &&
                    image.GetPixel(192, 156).R < 60, "the moving tile reaches the right side without a stale first frame");
            }
            long length = new FileInfo(path).Length;
            string cancelled = Path.Combine(folder.FullName, "cancelled.mp4");
            Expect(!await NativeMp4.RecordAsync(area, cancelled, new CancellationToken(true), Draw) &&
                !File.Exists(cancelled) && frames == 24, "cancel before start reads no pixels and writes no file");
            using (var changed = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                bool kept = await NativeMp4.RecordAsync(area, cancelled, changed.Token,
                    (g, _) => g.Clear(Color.Black), firstFrame: changed.Cancel, discard: () => true);
                Expect(!kept && !File.Exists(cancelled) && folder.GetFiles().Length == 1,
                    "display change discards a pending MP4 and removes its staging file");
            }
            using (var discard = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                var choice = new RegionRecorder.RecordingDecision();
                var clock = new NativeMp4.Timeline();
                bool kept = await NativeMp4.RecordAsync(area, cancelled, discard.Token, (g, _) => g.Clear(Color.Teal),
                    firstFrame: () =>
                    {
                        _ = clock.PauseAsync();
                        choice.TryDiscard();
                        discard.Cancel();
                    }, discard: choice.ShouldDiscard, timeline: clock);
                Expect(choice.Discarded && !kept && !File.Exists(cancelled) && folder.GetFiles().Length == 1 &&
                    new FileInfo(path).Length == length, "discard during pause preserves earlier videos and leaves no new file");
            }
            Expect(!await NativeMp4.RecordAsync(area, path, CancellationToken.None, Draw) &&
                frames == 24 && new FileInfo(path).Length == length, "native encoding refuses an existing destination");
            string collision = Path.Combine(folder.FullName, "late.mp4");
            using var end = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            bool written = await NativeMp4.RecordAsync(area, collision, end.Token, (g, index) =>
            {
                g.Clear(Color.Blue);
                if (index == 2)
                {
                    File.WriteAllText(collision, "keep");
                    end.Cancel();
                }
            });
            Expect(!written && File.ReadAllText(collision) == "keep" && folder.GetFiles().Length == 2,
                "a destination created during recording is preserved and staging files are removed");
        }
        finally { folder.Delete(true); }
    }
}
