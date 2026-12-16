using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static class ScrollControllerChecks
{
    internal static async Task Run()
    {
        static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Scroll controller: " + name);
            Console.WriteLine("PASS scroll controller " + name);
        }
        static async Task Wait(Func<bool> ready, string name)
        {
            for (int n = 0; n < 200 && !ready(); n++) await Task.Delay(20);
            Require(ready(), name);
        }
        static ScrollCapture.Session Current() => Application.Current.Windows.OfType<ScrollCapture.Session>().Single();
        var area = new Rectangle(40, 40, 160, 96);
        var buffers = new ScrollCapture.ProbeBuffers();
        var a = buffers.Next(160_000);
        a[0] = 4;
        var b = buffers.Next(160_000);
        b[0] = 5;
        Require(a[0] == 4 && ReferenceEquals(a, buffers.Next(160_000)) &&
            ReferenceEquals(b, buffers.Next(160_000)), "idle probes use only two independent sample buffers");
        Require(buffers.Next(30).Length == 30, "probe buffers honor the requested dimensions");
        int top = 0, reads = 0;
        BitmapSource Read(Rectangle selected)
        {
            if (selected != area) throw new InvalidOperationException("Unexpected area.");
            reads++;
            if (top < 0) throw new InvalidDataException();
            var data = new byte[area.Width * area.Height * 3];
            for (int y = 0; y < area.Height; y++)
                for (int x = 0; x < area.Width; x++)
                    data[(y * area.Width + x) * 3] = (byte)(y + top);
            var image = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr24, null, data, area.Width * 3);
            image.Freeze();
            return image;
        }
        try
        {
            var invalid = ScrollCapture.RunAsync(new Rectangle(40,40,160,18), Appearance.Default, Read);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Current().Finish();
            await Task.Delay(120);
            Require(!invalid.IsCompleted && reads == 0, "invalid selection cannot start even via Enter");
            ScrollCapture.StopAll();
            var automatic = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            var bar = Current();
            await Wait(() => bar.Views == 1, "first view without clicking");
            var body = (StackPanel)((Border)bar.Content).Child;
            Require(!body.Children.OfType<Button>().Any() &&
                !body.Children.OfType<Panel>().Any(p => p.Children.OfType<Button>().Any()),
                "no start, add, finish or cancel buttons");
            bar.UpdateLayout();
            Require(Native.GetWindowRect(bar.Handle(),out var placed) && placed.Left >= area.Right,
                "preview sits to the right when space permits");
            top = 52;
            await Wait(() => bar.Views == 2, "wheel movement advances preview");
            Require(bar.Preview is { Width: 160, Height: 148 } && bar.LatestHeight > 0,
                "only committed pixels and the current viewport are shown");
            bar.Finish();
            var stitched = await automatic.WaitAsync(TimeSpan.FromSeconds(5));
            Require(stitched is { PixelWidth: 160, PixelHeight: 148 }, "unchanged last view skipped");
            var output = new byte[160 * 148 * 3];
            stitched!.CopyPixels(output, 160 * 3, 0);
            Require(Enumerable.Range(0, 148).All(y => Enumerable.Range(0, 160).All(x =>
                output[(y * 160 + x) * 3] == y)), "all automatic rows match the synthetic document");
            top = 0;
            BitmapSource Rolling(Rectangle region)
            {
                var frame = Read(region);
                top = Math.Min(320, top + 32);
                return frame;
            }
            var rolling = ScrollCapture.RunAsync(area, Appearance.Default, Rolling);
            bar = Current();
            await Wait(() => bar.Views == 11, "continuous scrolling keeps intermediate frames");
            bar.Finish();
            stitched = await rolling.WaitAsync(TimeSpan.FromSeconds(5));
            Require(stitched is { PixelWidth: 160, PixelHeight: 416 }, "continuous scrolling keeps every view");
            output = new byte[160 * 416 * 3];
            stitched!.CopyPixels(output, 160 * 3, 0);
            Require(Enumerable.Range(0, 416).All(y => Enumerable.Range(0, 160).All(x =>
                output[(y * 160 + x) * 3] == (byte)y)), "continuous scroll has no gaps or duplicate rows");

            reads = 0;
            top = -1;
            int probes = 0;
            var result = ScrollCapture.RunAsync(area, Appearance.Default, Read, (_,_) =>
            {
                System.Threading.Interlocked.Increment(ref probes);
                throw new IOException();
            });
            bar = Current();
            await Wait(() => reads > 0 && bar.Notice.Contains("重试"), "first read failure remains recoverable");
            top = 0;
            await Wait(() => bar.Views == 1 && probes > 0, "first frame retries and idle sampler runs");
            top = 52;
            await Wait(() => bar.Views == 2, "failed idle probes fall back to full frames");
            top = 0;
            await Wait(() => bar.Notice.Contains("重叠"), "reverse scrolling keeps the last committed preview");
            bar.Finish();
            await Wait(() => bar.AwaitingAcceptance, "mismatched final frame requires confirmation");
            await Task.Delay(270);
            Require(bar.Notice.Contains("末屏未接入") && !result.IsCompleted, "resampling never hides the partial-image warning");
            top = 52;
            await Wait(() => !bar.AwaitingAcceptance && bar.Notice.Length == 0 && bar.Views == 2,
                "returning to last accepted view resumes automatically without duplication");
            top = 104;
            bar.Finish();
            bar.Finish();
            Require(await result.WaitAsync(TimeSpan.FromSeconds(5)) is { PixelHeight: 200 },
                "finish captures the final scroll exactly once");

            top = 0;
            var failed = ScrollCapture.RunAsync(area, Appearance.Default with { English = true }, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "English preview ready");
            top = -1;
            bar.Finish();
            await Wait(() => bar.AwaitingAcceptance && bar.Notice.Contains("Last view"), "failed final read retains preview");
            int paused = reads;
            bar.Finish();
            Require(await failed.WaitAsync(TimeSpan.FromSeconds(5)) is { PixelHeight: 96 } && reads == paused,
                "accepting existing image does not capture again");

            top = 0;
            var cancel = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "cancel fixture ready");
            int before = reads;
            bar.Finish();
            bar.Close();
            await Task.Delay(370);
            Require(await cancel.WaitAsync(TimeSpan.FromSeconds(2)) == null && reads == before,
                "cancel during finish stops pending read and sampler");
        }
        finally { ScrollCapture.StopAll(); }
    }
}
