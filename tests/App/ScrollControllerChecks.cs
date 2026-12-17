using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
        static IEnumerable<Button> Buttons(Panel panel)
        {
            foreach (UIElement item in panel.Children)
                if (item is Button button) yield return button;
                else if (item is Panel child)
                    foreach (var nested in Buttons(child)) yield return nested;
        }
        static Button ActionButton(ScrollCapture.Session session, string label) =>
            Buttons((Panel)((Border)session.Content).Child)
                .Single(b => Equals(b.Content,label) || Equals(b.ToolTip,label));
        static void ClickConflictHint(ScrollCapture.Session session, string label)
        {
            session.SetHints(false, false);
            session.UpdateLayout();
            var panel = (Panel)((Border)session.Content).Child;
            var hint = panel.Children.OfType<WrapPanel>().Single().Children.OfType<TextBlock>()
                .Single(t => t.Text == label && t.IsVisible);
            hint.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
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
            await Wait(() => bar.NeedsRetry && bar.Notice.Length == 0,
                "a blank intermediate frame is retried silently");
            blank = false;
            await Wait(() => bar.Views == 1 && !bar.NeedsRetry && bar.Notice.Length == 0, "the reference survives a blank frame");
            bar.Finish();
            Require(await empty.WaitAsync(TimeSpan.FromSeconds(5)) is { PixelHeight: 96 }, "recovered frame can finish");

            // Hold the dispatcher during three wheel steps. The screen reader
            // must keep sampling while UI/layout or a slow join is in flight.
            var dispatcher = Application.Current.Dispatcher;
            using var uiBusy = new ManualResetEventSlim();
            using var captured = new ManualResetEventSlim();
            int samples = 0;
            bool keptUp = false;
            BitmapSource WhileBusy(Rectangle region)
            {
                int n = Interlocked.Increment(ref samples);
                if (n == 2)
                {
                    dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
                    {
                        uiBusy.Set();
                        keptUp = captured.Wait(TimeSpan.FromMilliseconds(500));
                    }));
                    if (!uiBusy.Wait(TimeSpan.FromSeconds(2))) throw new TimeoutException();
                }
                top = Math.Min(156,(n-1)*52);
                var sample = Read(region);
                if (n == 4) captured.Set();
                return sample;
            }
            var busyResult = ScrollCapture.RunAsync(area,Appearance.Default,WhileBusy,backgroundReader:true);
            bar = Current();
            await Wait(() => bar.Views == 4, "three worker frames reach the preview in order");
            Require(keptUp, "capture continues during a stalled dispatcher");
            bar.Finish();
            var busyImage = await busyResult.WaitAsync(TimeSpan.FromSeconds(5));
            var busyPixels = new byte[160*252*3];
            busyImage!.CopyPixels(busyPixels,160*3,0);
            Require(busyImage.PixelHeight == 252 && Enumerable.Range(0,252).All(y =>
                Enumerable.Range(0,160).All(x => busyPixels[(160*y+x)*3] == y)),
                "buffered scroll preserves every row once across a dispatcher stall");

            // Inspect the notice *during* a transition. Looking only at the
            // completed bitmap misses a warning that vanishes on the next read.
            foreach (bool finishDuringMotion in new[] { false, true })
            {
                int step = 0;
                bool flashed = false, moving = false;
                top = 0;
                BitmapSource Transition(Rectangle region)
                {
                    if (moving)
                    {
                        flashed |= bar.Notice.Contains("重叠");
                        top = ++step <= 3 ? 149 + step : 52;
                    }
                    return Read(region);
                }
                var transient = ScrollCapture.RunAsync(area, Appearance.Default, Transition);
                bar = Current();
                await Wait(() => bar.Views == 1, "transition fixture has a reference");
                moving = true;
                if (!finishDuringMotion)
                    await Wait(() => bar.Views == 2, "three transient mismatches recover without a manual restart");
                bar.Finish();
                await Wait(() => transient.IsCompleted, "transition ends on a verified frame");
                Require(!flashed && transient.IsCompleted && step >= 4,
                    "no overlap warning flashes during a recoverable scroll or finish");
                var joined = await transient;
                var raw = new byte[area.Width * 148 * 3];
                joined!.CopyPixels(raw,area.Width*3,0);
                Require(joined.PixelHeight == 148 && Enumerable.Range(0,148).All(y =>
                    Enumerable.Range(0,area.Width).All(x => raw[(y*area.Width+x)*3] == y)),
                    "recovered transition keeps every original row exactly once");
            }
            top = 0;

            var restart = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "reference ready before a jump");
            top = 150;
            await Wait(() => bar.WaitingForMatch && bar.Notice.Length == 0, "a disconnected first scroll remains silent");
            var retake = ActionButton(bar, "重取首屏");
            Require(retake.IsEnabled && retake.Visibility == Visibility.Visible && bar.Views == 1,
                "replacing the first reference requires an explicit choice");
            retake.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Wait(() => !retake.IsEnabled && bar.Views == 1 && !bar.NeedsRetry && bar.Notice.Length == 0,
                "restart acquires a new live reference");
            top = 198;
            await Wait(() => bar.Views == 2, "a scroll after a restart advances the new reference");
            top = 150;
            await Wait(() => bar.WaitingForMatch && bar.Notice.Length == 0, "reverse after a stitch never inserts unrelated rows");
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
            await Wait(() => settlingResult.IsCompleted, "settling final read completes");
            Require(settlingResult.IsCompleted && (await settlingResult)?.PixelHeight == 148,
                "finish retries an unmatched transition and keeps the verified final frame");

            top = 0;
            var automatic = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "first view without clicking");
            var body = (StackPanel)((Border)bar.Content).Child;
            var toggle = ActionButton(bar,"自动下滚");
            bar.UpdateLayout();
            var labels = body.Children.OfType<WrapPanel>().Single().Children.OfType<TextBlock>().ToArray();
            Require(!toggle.IsEnabled && !toggle.Focusable &&
                !Buttons(body).Any(b => b.Content is "完成" or "取消" or "Finish" or "Cancel") &&
                labels.Select(t => t.Text).SequenceEqual(new[] { "ESC 取消","ENTER 确认" }) &&
                labels.All(t => t.IsVisible && t.Foreground is SolidColorBrush { Color: var c } &&
                    c.R is >= 180 and < 235 && c.R == c.G && c.G == c.B),
                "preview uses only light grey shortcut labels for cancel and confirm");
            Require(((Border)bar.Content).Background is SolidColorBrush { Color: var paper } &&
                paper.R == paper.G && paper.G == paper.B && Buttons(body).All(b =>
                    b.Content is System.Windows.Shapes.Path && b.ToolTip is string title &&
                    AutomationProperties.GetName(b) == title && b.Background is SolidColorBrush { Color: var tone } &&
                    tone.R == tone.G && tone.G == tone.B),
                "scroll tools and reselect controls use named symbols on neutral backgrounds");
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
            await Wait(() => bar.WaitingForMatch && bar.Notice.Length == 0 && bar.Views == 2,
                "reverse scrolling keeps the last committed preview without a warning");
            top = 52;
            await Wait(() => !bar.NeedsRetry && bar.Notice.Length == 0 && bar.Views == 2,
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
            ClickConflictHint(bar, "Double-click to confirm");
            Require(await failed.WaitAsync(TimeSpan.FromSeconds(5)) is { PixelHeight: 96 } && bar.Notice.Length == 0,
                "a failed final read retains the preview with one confirmation and no warning");

            top = 0;
            var gap = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "single confirmation fixture ready");
            top = 52;
            await Wait(() => bar.Views == 2, "second verified view before a gap");
            top = 165;
            bar.Finish();
            var safe = await gap.WaitAsync(TimeSpan.FromSeconds(5));
            Require(safe?.PixelHeight == 148 && PictureTools.ColorAt(safe,0,147).B == 147 && bar.Notice.Length == 0,
                "one confirmation keeps exactly the verified prefix across a real gap");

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

            var conflict = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "mouse fallback ready");
            ClickConflictHint(bar, "右击取消");
            Require(await conflict.WaitAsync(TimeSpan.FromSeconds(2)) == null,
                "a conflicting hotkey leaves a working mouse cancellation");

            var changed = ScrollCapture.RunAsync(area, Appearance.Default, Read);
            bar = Current();
            await Wait(() => bar.Views == 1, "display change fixture ready");
            // Only our synthetic controller receives this message.
            SendControllerMessage(bar.Handle(), 0x007E, 32, (1080 << 16) | 1920);
            Require(await changed.WaitAsync(TimeSpan.FromSeconds(2)) == null,
                "changed display geometry cancels capture without committing unrelated pixels");

            // Reselect never starts a second selector inside the controller.
            // The caller may do so only after this task completes with no image.
            int requests = 0;
            bool released = false;
            top = 0;
            var choose = ScrollCapture.RunAsync(area, Appearance.Default, Read, reselect: () =>
            {
                requests++;
                released = !Application.Current.Windows.OfType<ScrollCapture.Session>().Any();
            });
            bar = Current();
            await Wait(() => bar.Views == 1, "first view before reselection");
            top = 52;
            await Wait(() => bar.Views == 2, "stitched preview before reselection");
            void Click(string label) => ActionButton(bar, label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click("重选区域");
            await Wait(() => ActionButton(bar, "返回").IsVisible, "reselect asks before discarding the preview");
            int held = reads;
            bar.Finish();
            await Task.Delay(160);
            Require(reads == held && requests == 0 && !choose.IsCompleted && bar.Views == 2,
                "confirmation suspends sampling and cannot finish by mistake");
            Click("返回");
            top = 104;
            await Wait(() => bar.Views == 3 && bar.Preview.Height == 200,
                "going back resumes the exact preview without losing rows");
            Click("重选区域");
            await Wait(() => ActionButton(bar, "确认重选").IsVisible, "repeat reselect is available");
            var accept = ActionButton(bar, "确认重选");
            accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(await choose.WaitAsync(TimeSpan.FromSeconds(2)) == null && requests == 1 && released &&
                bar.Preview.Drawing is DrawingGroup group && group.Children.Count == 0,
                "confirm reselect releases the old session once with no image");

            using var unblock = new ManualResetEventSlim();
            int pending = 0;
            BitmapSource SlowRead(Rectangle region)
            {
                Interlocked.Increment(ref pending);
                try
                {
                    if (!unblock.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
                    return Read(region);
                }
                finally { Interlocked.Decrement(ref pending); }
            }
            var delayed = ScrollCapture.RunAsync(area, Appearance.Default with { English = true }, SlowRead,
                backgroundReader: true, reselect: () => requests++);
            bar = Current();
            try
            {
                await Wait(() => Volatile.Read(ref pending) != 0, "synthetic background frame is pending");
                Click("Reselect area");
                Require(!delayed.IsCompleted && !ActionButton(bar, "Reselect").IsVisible,
                    "another selector cannot overlap an in-flight capture");
            }
            finally { unblock.Set(); }
            await Wait(() => ActionButton(bar, "Reselect").IsVisible, "reselect drains the outstanding frame");
            ScrollCapture.StopAll();
            Require(await delayed.WaitAsync(TimeSpan.FromSeconds(2)) == null && requests == 1 && pending == 0,
                "closing a pending reselect never restarts capture");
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
