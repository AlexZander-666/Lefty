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

    private static async Task CheckNativeMp4()
    {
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
            foreach (var size in new[] { new Size(903, 541), new Size(2560, 1440) })
            {
                string first = RegionRecorder.NewRecordingPath(folder.FullName, "mp4", DateTime.Now);
                using var shortStop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                bool saved = await Task.Run(() => NativeMp4.RecordAsync(new Rectangle(Point.Empty, size),
                    first, shortStop.Token, (g, index) =>
                    {
                        g.Clear(Color.SteelBlue);
                        if (index == 2) shortStop.Cancel();
                    }));
                Expect(saved, $"first short worker recording saves {size.Width} x {size.Height}");
                var properties = await VideoInfo(first);
                Expect(properties.Width == size.Width + size.Width % 2 && properties.Height == size.Height + size.Height % 2 &&
                    properties.Duration.TotalMilliseconds >= 100, "short recording has readable dimensions and duration");
            }
            string slow = RegionRecorder.NewRecordingPath(folder.FullName, "mp4", DateTime.Now);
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
            }
            using (var stream = await Thumbnail(path, 955))
            using (var image = new Bitmap(stream))
            {
                Expect(image.GetPixel(192, 24).R > 180 && image.GetPixel(16, 24).R < 60 &&
                    image.GetPixel(192, 156).R < 60, "the moving tile reaches the right side without a stale first frame");
            }
            long length = new FileInfo(path).Length;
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
