using System;
using System.IO;
using System.Linq;
using System.Threading;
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
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendControllerMessage(nint hwnd, uint message, nint wParam, nint lParam);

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
        static Button ActionButton(ScrollCapture.Session session, string label)
        {
            var body = (StackPanel)((Border)session.Content).Child;
            return body.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>())
                .Single(b => Equals(b.Content, label));
        }
        var area = new Rectangle(40, 40, 160, 96);
        CheckWheel(area);
        var monitor = new Rectangle(-1280,0,1280,800);
        var fullHeight = new Rectangle(-1024,0,1014,800);
        double width = ScrollCapture.PreviewWidth(fullHeight,monitor,1.5);
        var slim = ScrollCapture.PlaceControls(fullHeight,monitor,new Rectangle(0,0,(int)Math.Ceiling(width*1.5),480),false);
        Require(width >= 150 && monitor.Contains(slim) && !fullHeight.IntersectsWith(slim),
            "the preview narrows to fit the left margin at fractional DPI");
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
            bool blank = true;
            BitmapSource FirstFrame(Rectangle selected)
            {
                if (!blank) return Read(selected);
                var pixels = new byte[selected.Width * selected.Height * 3];
                pixels[0] = 3;
                var frame = BitmapSource.Create(selected.Width, selected.Height, 96, 96,
                    PixelFormats.Bgr24, null, pixels, selected.Width * 3);
                frame.Freeze();
                return frame;
            }
            var empty = ScrollCapture.RunAsync(area, Appearance.Default, FirstFrame);
            var bar = Current();
            await Wait(() => bar.Views == 0 && bar.Notice.Contains("空白"), "blank first view never becomes the reference");
            bar.Finish();
            await Task.Delay(160);
            Require(!empty.IsCompleted && bar.Views == 0, "Enter cannot export an empty first view");
            blank = false;
            await Wait(() => bar.Views == 1 && bar.Notice.Length == 0, "retry after blank first view");
            blank = true;
            await Wait(() => bar.Notice.Contains("空白") && !bar.Notice.Contains("重叠"),
                "a blank intermediate frame is not a lost overlap");
            blank = false;
            await Wait(() => bar.Views == 1 && bar.Notice.Length == 0, "the reference survives a blank frame");
            bar.Finish();
            Require(await empty.WaitAsync(TimeSpan.FromSeconds(5)) is { PixelHeight: 96 }, "recovered frame can finish");

            var restart = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "reference ready before a jump");
            top = 150;
            await Wait(() => bar.Notice.Contains("重叠"), "a disconnected first scroll still warns");
            var retake = ActionButton(bar, "重取首屏");
            Require(retake.IsEnabled && retake.IsVisible && bar.Views == 1,
                "replacing the first reference requires an explicit choice");
            retake.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Wait(() => !retake.IsVisible && bar.Views == 1 && bar.Notice.Length == 0,
                "restart acquires a new live reference");
            top = 198;
            await Wait(() => bar.Views == 2, "a scroll after a restart advances the new reference");
            top = 150;
            await Wait(() => bar.Notice.Contains("重叠"), "reverse after a stitch still warns");
            Require(!retake.IsVisible && !retake.IsEnabled, "retake cannot erase an already stitched image");
            top = 198;
            bar.Finish();
            var restarted = await restart.WaitAsync(TimeSpan.FromSeconds(5));
            Require(restarted is { PixelHeight: 144 } && PictureTools.ColorAt(restarted,0,0).B == 150,
                "restarted output begins at the explicitly chosen first row");

            top = 0;
            bool settling = false;
            BitmapSource Settling(Rectangle region)
            {
                if (!settling) return Read(region);
                settling = false;
                top = 150;
                var intermediate = Read(region);
                top = 52;
                return intermediate;
            }
            var settlingResult = ScrollCapture.RunAsync(area, Appearance.Default, Settling);
            bar = Current();
            await Wait(() => bar.Views == 1, "ready to finish during a transition");
            settling = true;
            bar.Finish();
            await Wait(() => settlingResult.IsCompleted || bar.AwaitingAcceptance, "settling final read completes");
            Require(settlingResult.IsCompleted && (await settlingResult)?.PixelHeight == 148,
                "finish retries an unmatched transition and keeps the verified final frame");

            top = 0;
            var automatic = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "first view without clicking");
            var body = (StackPanel)((Border)bar.Content).Child;
            var toggle = body.Children.OfType<Button>().Single();
            bar.UpdateLayout();
            Require(!toggle.IsEnabled && !toggle.Focusable && Equals(toggle.Content, "自动下滚") &&
                ActionButton(bar, "取消") is { IsVisible: true, Focusable: false } &&
                ActionButton(bar, "完成") is { IsEnabled: true, Focusable: false, ActualWidth: > 40 },
                "finish and cancel remain available without a verified auto-scroll target");
            Require(Native.GetWindowRect(bar.Handle(),out var placed) && placed.Left >= area.Right,
                "preview sits to the right when space permits");
            top = 52;
            await Wait(() => bar.Views == 2, "wheel movement advances preview");
            Require(bar.Preview is { Width: 160, Height: 148 } && bar.LatestHeight > 0,
                "only committed pixels and the current viewport are shown");
            ActionButton(bar, "完成").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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

            // Use the production worker path, but only read synthetic pixels.
            // Finish while a read is in flight; neither drop it nor race a
            // second read against it, even when the last view needs a retry.
            int uiThread = Environment.CurrentManagedThreadId;
            int workerReads = 0, inFlight = 0, invalidRead = 0;
            using var release = new ManualResetEventSlim();
            BitmapSource WorkerRead(Rectangle selected)
            {
                if (Interlocked.Increment(ref inFlight) != 1 || Environment.CurrentManagedThreadId == uiThread || selected != area)
                    Interlocked.Exchange(ref invalidRead,1);
                try
                {
                    int n = Interlocked.Increment(ref workerReads);
                    if (n == 3 && !release.Wait(TimeSpan.FromSeconds(3))) throw new TimeoutException();
                    if (n == 4) throw new IOException();
                    top = Math.Min(104,(n-1)*52);
                    return Read(selected);
                }
                finally { Interlocked.Decrement(ref inFlight); }
            }
            var worker = ScrollCapture.RunAsync(area,Appearance.Default,WorkerRead,backgroundReader: true);
            bar = Current();
            try
            {
                await Wait(() => Volatile.Read(ref workerReads) >= 3, "worker reaches the third synthetic frame");
                bar.Finish();
            }
            finally { release.Set(); }
            var buffered = await worker.WaitAsync(TimeSpan.FromSeconds(5));
            Require(buffered is { PixelHeight: 200 } && invalidRead == 0 && workerReads >= 5 && inFlight == 0,
                "finish drains worker frames in order and retries the last failed read");
            output = new byte[160*200*3];
            buffered!.CopyPixels(output,160*3,0);
            Require(Enumerable.Range(0,200).All(y => output[y*160*3] == y),
                "worker frames have no skipped or duplicated rows");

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
            Require(ActionButton(bar, "Finish").IsEnabled && ActionButton(bar, "Cancel").IsEnabled,
                "English buttons allow accepting or cancelling the partial image");
            ActionButton(bar, "Finish").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(await failed.WaitAsync(TimeSpan.FromSeconds(5)) is { PixelHeight: 96 } && reads == paused,
                "accepting existing image does not capture again");

            top = 0;
            var cancel = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "cancel fixture ready");
            int before = reads;
            bar.Finish();
            ActionButton(bar, "取消").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(370);
            Require(await cancel.WaitAsync(TimeSpan.FromSeconds(2)) == null && reads == before,
                "cancel during finish stops pending read and sampler");

            var changed = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "display change fixture ready");
            // Only our synthetic controller receives this message.
            SendControllerMessage(bar.Handle(), 0x007E, 32, (1080 << 16) | 1920);
            Require(await changed.WaitAsync(TimeSpan.FromSeconds(2)) == null,
                "changed display geometry cancels capture without committing unrelated pixels");
        }
        finally { ScrollCapture.StopAll(); }
    }

    private static void CheckWheel(Rectangle area)
    {
        // No UI automation, physical input or windows in this driver test.
        var target = new ScrollCapture.WheelTarget(11, 12, 13, 14, area);
        var wheel = new ScrollCapture.WheelDriver(area.Height);
        int messages = 0;
        bool Send(ScrollCapture.WheelTarget receiver)
        {
            if (receiver != target) throw new InvalidOperationException("Wheel receiver changed.");
            ++messages;
            return true;
        }
        wheel.Tick(target, 1000, true, Send);
        if (messages != 0 || wheel.Active) throw new InvalidOperationException("Auto-scroll must default to off.");
        foreach (var different in new ScrollCapture.WheelTarget?[] { null,
            target with { Root = 31 }, target with { Child = 32 }, target with { Pid = 33 },
            target with { Tid = 34 }, target with { Bounds = Rectangle.Empty } })
        {
            wheel.Start(target, different, 1000);
            if (wheel.Active) throw new InvalidOperationException("A different target started auto-scroll.");
            wheel.Start(target, target, 1000);
            wheel.Tick(different, 1400, true, Send);
            wheel.Tick(target, 1500, true, Send);
            if (messages != 0 || wheel.Active) throw new InvalidOperationException("A changed target resumed auto-scroll.");
        }
        wheel.Start(target, target, 1000);
        wheel.Tick(target, 1100, true, Send);
        wheel.Tick(target, 1400, false, Send);
        if (messages != 0) throw new InvalidOperationException("Scrolled during a busy capture.");
        wheel.Tick(target, 1450, true, Send);
        wheel.Tick(target, 2100, true, Send);
        if (messages != 1) throw new InvalidOperationException("Repeated wheel before a committed view.");
        wheel.Progress(2120);
        wheel.Tick(target, 2400, true, Send);
        wheel.Tick(target, 4600, true, Send);
        if (messages != 2 || wheel.Active) throw new InvalidOperationException("No-progress timeout failed.");
        wheel.Start(target, target, 5000);
        wheel.Tick(target, 5300, true, _ => false);
        if (wheel.Active) throw new InvalidOperationException("A failed wheel request must stop.");
    }
}
