using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;
using Forms = System.Windows.Forms;

namespace Luobi;

internal static partial class Checks
{
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendControllerMessage(nint hwnd, uint message, nint wParam, nint lParam);

    private static async Task CaptureToolbarChecks(D.Rectangle bounds)
    {
        // Standalone selectors return an action only. No pixels or clipboard access.
        foreach (bool english in new[] { false, true })
        {
            var glass = new Snip(bounds, english) { Opacity = 0, ShowActivated = false };
            try
            {
                glass.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var overlay = ((Grid)glass.Content).Children.OfType<Canvas>().Single();
                var bar = overlay.Children.OfType<Border>().Single();
                var buttons = ((WrapPanel)bar.Child).Children;
                var end = glass.PointFromScreen(new Point(bounds.Right, bounds.Bottom));
                var edge = bar.TranslatePoint(new Point(bar.ActualWidth, bar.ActualHeight), glass);
                Expect(bar.IsVisible && end.X - edge.X is >= 6 and <= 16 && end.Y - edge.Y is >= 6 and <= 16,
                    "capture tools start at the bottom right of the active monitor");
                var tools = buttons.OfType<Button>().Select(b => b.Tag).OfType<Feature>().ToArray();
                Expect(buttons.OfType<Button>().Where(b => b.Tag is Feature).All(b =>
                    b.Content is System.Windows.Shapes.Path && b.ToolTip is string hint &&
                    hint.Contains(System.Windows.Automation.AutomationProperties.GetName(b)) &&
                    hint.Contains(System.Windows.Automation.AutomationProperties.GetAcceleratorKey(b)) &&
                    System.Windows.Automation.AutomationProperties.GetHelpText(b).Length > 0),
                    "capture uses compact icons with localized names and keyboard hints");
                Expect(new[] { Feature.Scroll, Feature.Record, Feature.PinCapture, Feature.CopyCapture, Feature.CopyFull }
                    .All(f => tools.Contains(f)) && tools.Count(f => f == Feature.Scan) == 2,
                    "all enabled capture modes and outputs are available before drawing");
                var area = new D.Rectangle(bounds.Left + 30, bounds.Top + 30, 80, 80);
                if (english)
                {
                    glass.SelectArea(area);
                    Expect(new[] { MarkKind.Rectangle, MarkKind.Pen, MarkKind.Arrow, MarkKind.Mosaic, MarkKind.Text }
                        .All(kind => buttons.OfType<Button>().Any(b => Equals(b.Tag, kind))) &&
                        buttons.OfType<Button>().Any(b => b.Tag is Feature.SaveImage),
                        "selection offers direct markup, mosaic, text and local PNG export");
                    // Exercise the same key dispatcher without depending on a transient popup input
                    // source or modifiers physically held on the machine running the test.
                    Expect(glass.IsVisible && glass.Selection == area && glass.Choice == null && bar.IsVisible &&
                        buttons.OfType<Button>().Any(b => b.Tag is Feature.CopyFull && b.IsEnabled),
                        $"selected region retains its output toolbar (visible={glass.IsVisible}, mode={glass.SelectedMode}, " +
                        $"pending={glass.PendingAction}, chosen={glass.Choice?.Action})");
                    Expect(!glass.HandleKey(Key.X, ModifierKeys.Alt) && glass.Choice == null &&
                        glass.HandleKey(Key.X), "only unmodified X commits the selected region");
                }
                else
                {
                    buttons.OfType<Button>().Single(b => b.Tag is Feature.CopyFull)
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Expect(glass.PendingAction == Feature.CopyFull && glass.Choice == null,
                        "copy recognized text waits for a selection");
                    glass.SelectArea(area);
                }
                Expect(glass.Choice == new CaptureArea(area, CaptureMode.Region, Feature.CopyFull),
                    "copy recognized text works before and after drawing");
            }
            finally { if (glass.IsVisible) glass.Close(); }
        }
    }

    private static async Task ScrollReturnChecks(Desk panel)
    {
        await CheckScrollOutputRecovery();
        // Follow the actual selector → controller → workbench route with two
        // generated views. Neither the desktop nor the clipboard is a source.
        var original = panel.Shortcuts;
        var region = new D.Rectangle(40, 40, 64, 96);
        int reads = 0;
        BitmapSource Read(D.Rectangle area)
        {
            if (area != region) throw new InvalidOperationException();
            int top = Math.Min(1, reads++) * 60;
            var pixels = new byte[area.Width * area.Height * 3];
            for (int y = 0; y < area.Height; y++)
                for (int x = 0; x < area.Width; x++)
                    pixels[(y * area.Width + x) * 3] = (byte)(top + y);
            var image = BitmapSource.Create(area.Width, area.Height, 96, 96,
                System.Windows.Media.PixelFormats.Bgr24, null, pixels, area.Width * 3);
            image.Freeze();
            return image;
        }
        static async Task WaitFor(Func<bool> ready, string message)
        {
            for (int i = 0; i < 150 && !ready(); i++) await Task.Delay(20);
            Expect(ready(), message);
        }
        var prior = Application.Current.Windows.Cast<Window>().ToArray();
        Window? Controller() => Application.Current.Windows.Cast<Window>().Except(prior)
            .SingleOrDefault(w => w is not Snip && w.IsLoaded);
        Snip? Selector() => Application.Current.Windows.OfType<Snip>().SingleOrDefault(w => w.IsLoaded);
        try
        {
            panel.Shortcuts = KeyMap.Default.WithPins([Feature.Scroll]).WithRemoval(true);
            panel.UpdateShortcutHints();
            panel.BeginScan(CaptureMode.Scroll, read: Read);
            await WaitFor(() => Selector() != null, "scroll-only shortcut opens the selector");
            Selector()!.SelectArea(region);
            await WaitFor(() => Controller() is ScrollCapture.Session { Views: 2 }, "scroll-only preset still permits PNG export");
            ((ScrollCapture.Session)Controller()!).Finish();
            await WaitFor(() => !panel.IsModal && panel.IsVisible && panel.SavePicture.IsVisible, "scroll-only result has local save");
            Expect(panel.AnnotatePicture.IsVisible && !panel.CopyPicture.IsVisible && !panel.PinCapture.IsVisible,
                "markup and save keep removed outputs hidden");
            panel.HandleKey(Key.Escape, ModifierKeys.None);
            reads = 0;
            panel.Shortcuts = KeyMap.Default.WithPins([Feature.Scroll, Feature.CopyCapture]).WithRemoval(true);
            panel.UpdateShortcutHints();
            panel.BeginScan(CaptureMode.Scroll, read: Read);
            await WaitFor(() => Selector() != null, "scroll selector opens from the workspace");
            Selector()!.SelectArea(region);
            await WaitFor(() => Controller() != null, "scroll controller replaces the selector");
            var bar = (ScrollCapture.Session)Controller()!;
            Expect(!bar.ShowActivated && !bar.IsActive &&
                SendControllerMessage(bar.Handle(), 0x0021, bar.Handle(), (0x0201 << 16) | 1) == 3,
                "preview interaction keeps the document active");
            await WaitFor(() => bar.Views == 2, "automatic capture uses the supplied view reader");
            bar.Finish();
            await WaitFor(() => !panel.IsModal && panel.IsVisible && panel.CopyPicture.IsVisible,
                "finished scroll returns to image actions even without OCR");
            BitmapSource? copied = null;
            panel.CopyCapture(image => copied = image);
            Expect(copied is { PixelWidth: 64, PixelHeight: 156 } && copied == panel.PicturePreview.Source &&
                !panel.PinCapture.IsVisible && !panel.CopyFull.IsVisible && panel.DrawerTitle.Text.Contains("64 × 156"),
                "manual copy returns the complete scroll and respects disabled outputs");
            panel.HandleKey(Key.Escape, ModifierKeys.None);
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
            await panel.ReadCapture(copied!, (_, _, _) => throw new InvalidOperationException(), scrolling: true);
            BitmapSource? retained = null;
            panel.CopyCapture(image => retained = image);
            Expect(retained == copied && panel.CopyPicture.IsVisible && panel.DrawerTitle.Text.Contains("64 × 156"),
                "OCR failure preserves the stitched image for manual copy");
        }
        finally
        {
            Selector()?.Close();
            ScrollCapture.StopAll();
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
            if (panel.Drawer.IsVisible) panel.HandleKey(Key.Escape, ModifierKeys.None);
            panel.Reveal();
        }
    }

    private static async Task CaptureReturnChecks(Desk panel)
    {
        panel.Reveal();
        await CaptureToolbarChecks(Forms.Screen.FromHandle(panel.Handle()).Bounds);
        await ScrollReturnChecks(panel);
        panel.Editor.Text = "Lefty sample";
        panel.Editor.Select(2, 3);
        var previous = CapturePin.Decode(Sample());
        panel.ShowWords("sample", previous);
        panel.Query.Text = "sam";
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var size = panel.RenderSize;
        bool sawOriginal = false, firstMatch = false, hidden = false, shown = false, live = false, restored = false;
        bool exactDrag = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        timer.Tick += (_, _) =>
        {
            if (Application.Current.Windows.OfType<Snip>().SingleOrDefault() is not { IsLoaded: true } glass) return;
            timer.Stop();
            try
            {
                sawOriginal = panel.IsVisible && panel.Opacity > 0 && panel.CaptureActions.IsVisible;
                Native.GetWindowRect(panel.Handle(), out var r);
                var center = new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
                var bounds = D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                firstMatch = glass.ResolveSelection(center, center) == bounds;
                var corner = new Point(center.X + 56, center.Y + 36);
                exactDrag = glass.ResolveSelection(center, corner) == Snip.Normalize(center, corner, bounds)
                    && glass.ResolveSelection(center, new Point(center.X + 80, center.Y + 2)) == null;
                void KeyPress(Key key) => glass.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(glass)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                KeyPress(Key.B);
                hidden = !panel.IsVisible;
                KeyPress(Key.B);
                shown = panel.IsVisible && glass.ResolveSelection(center, center) == bounds;
                KeyPress(Key.S);
                live = !panel.IsVisible && glass.ResolveSelection(center, center) == null;
                KeyPress(Key.R);
                live &= !panel.IsVisible && glass.SelectedMode == CaptureMode.Record;
                KeyPress(Key.A);
                restored = panel.IsVisible && glass.ResolveSelection(center, center) == bounds;
                KeyPress(Key.S);
            }
            finally { glass.Close(); }
        };
        timer.Start();
        try
        {
            panel.DispatchShortcut('O');
            for (int i = 0; i < 100 && panel.IsModal; i++) await Task.Delay(25);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(sawOriginal, "capture keeps the original Lefty window and its previous image selectable");
            Expect(firstMatch && exactDrag, $"adaptive click selects the original window ({firstMatch}), drag takes priority ({exactDrag})");
            Expect(hidden && shown && live && restored,
                $"B and live modes preserve original window geometry and Z order ({hidden}/{shown}/{live}/{restored})");
            Expect(!panel.IsModal && panel.IsVisible && panel.Query.Text == "sam" &&
                panel.PicturePreview.Source == previous && panel.RenderSize == size && panel.Editor.SelectedText == "fty",
                "cancel capture preserves drawer, geometry, draft and selection");
            var pinTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            pinTimer.Tick += (_, _) =>
            {
                if (Application.Current.Windows.OfType<Snip>().SingleOrDefault() is not { IsLoaded: true } glass) return;
                pinTimer.Stop();
                glass.SelectArea(new D.Rectangle(30, 30, 72, 60));
                glass.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(glass)!, 0, Key.P)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                if (glass.IsVisible) glass.Close();
            };
            pinTimer.Start();
            try
            {
                panel.BeginScan(read: _ => PictureTools.Blank(72, 60));
                for (int i = 0; i < 100 && panel.IsModal; i++) await Task.Delay(25);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var pin = Application.Current.Windows.OfType<CapturePin>().Single();
                Expect(pin.IsActive && panel.IsVisible && panel.Query.Text == "sam",
                    "a new pin stays in front of the restored original workspace");
                pin.HandleKey(Key.Escape, ModifierKeys.None);
                Expect(!pin.IsVisible && panel.CaptureActions.IsVisible, "Escape closes the pin only");
            }
            finally { pinTimer.Stop(); }

            // Inspect the real recorder controls, then cancel before choosing a
            // file or starting an encoder, microphone or screen recording.
            var work = Forms.Screen.FromHandle(panel.Handle()).WorkingArea;
            var area = new D.Rectangle(work.Left + work.Width / 2 - 100, work.Top + work.Height / 2 - 50, 200, 100);
            bool placed = false;
            var bar = D.Rectangle.Empty;
            var closeRecorder = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            closeRecorder.Tick += (_, _) =>
            {
                if (Application.Current.Windows.OfType<RegionRecorder>().SingleOrDefault() is not { IsLoaded: true } recorder) return;
                closeRecorder.Stop();
                try
                {
                    Native.GetWindowRect(recorder.Handle(), out var r);
                    bar = D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    bool space = bar.Width <= (work.Width - area.Width) / 2 ||
                        bar.Height <= (work.Height - area.Height) / 2;
                    placed = work.Contains(bar) && (!space || !bar.IntersectsWith(area));
                }
                finally { recorder.Close(); }
            };
            closeRecorder.Start();
            try { RegionRecorder.Start(panel, area, Appearance.Default); }
            finally { closeRecorder.Stop(); }
            Expect(placed, $"recorder controls avoid the target when space permits, bar {bar}, area {area}, work {work}");
        }
        finally
        {
            timer.Stop();
            panel.HandleKey(Key.Escape, ModifierKeys.None);
            panel.Reveal();
            panel.Editor.Clear();
        }
    }

    private static async Task LayeredCaptureFixture()
    {
        // Match the workbench's transparent WPF window without ever reading
        // beyond this opaque, synthetic color field.
        var source = new Window
        {
            AllowsTransparency = true, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            Background = System.Windows.Media.Brushes.LimeGreen, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Width = 240, Height = 180, Topmost = true, ShowInTaskbar = false
        };
        try
        {
            source.Show();
            await Task.Delay(160);
            Expect(Native.GetWindowRect(source.Handle(), out var r), "layered fixture is available");
            var bounds = D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            var p = new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
            var glass = new Snip(bounds);
            glass.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            try { Expect(glass.ResolveSelection(p, p) == bounds, "adaptive click recognizes a layered window"); }
            finally { glass.Close(); }
            var region = new D.Rectangle((int)p.X - 12, (int)p.Y - 12, 24, 24);
            for (int y = region.Top; y < region.Bottom; y++)
                for (int x = region.Left; x < region.Right; x++)
                    if (WindowFromPoint(new D.Point(x, y)) != source.Handle())
                        throw new InvalidOperationException("Synthetic layered capture is obscured.");
            var image = Snip.Read(region);
            var pixels = new byte[24 * 24 * 3];
            image.CopyPixels(pixels, 24 * 3, 0);
            Expect(Enumerable.Range(0, 24 * 24).All(i => pixels[i * 3] == 50 &&
                pixels[i * 3 + 1] == 205 && pixels[i * 3 + 2] == 50), "actual layered window pixels without the overlay");
            // Exercise the production worker and opaque preview on fixture pixels only.
            var pending = Task.Run(() => FrozenDesktop.Capture(region, DesktopPixels.Read));
            var selector = new Snip(region, frozenPreview: true) { ShowActivated = false };
            try
            {
                await selector.PreparePreview(CaptureMode.Region, pending);
                Expect(((Grid)selector.Content).Background is System.Windows.Media.ImageBrush { IsFrozen: true } &&
                    !selector.IsVisible, "frozen preview and toolbar are ready before showing the selector");
                var odd = (await pending).Crop(new D.Rectangle(region.X, region.Y, 23, 21));
                var copy = new byte[23 * 21 * 3];
                odd.CopyPixels(copy, 23 * 3, 0);
                Expect(copy.AsSpan().SequenceEqual(pixels.AsSpan(0, copy.Length)), "native worker capture preserves color and odd-width rows");
            }
            finally { selector.Close(); }
        }
        finally { source.Close(); }
    }

    private static async Task ScrollingPixelsFixture(Desk desk)
    {
        const int width = 160, height = 120, step = 34;
        using var rows = new D.Bitmap(width, height);
        using var source = new Forms.Form
        {
            StartPosition = Forms.FormStartPosition.CenterScreen, FormBorderStyle = Forms.FormBorderStyle.None,
            ShowInTaskbar = false, TopMost = true, ClientSize = rows.Size, BackgroundImage = rows,
            BackgroundImageLayout = Forms.ImageLayout.None
        };
        void Draw(int top)
        {
            using var draw = D.Graphics.FromImage(rows);
            for (int y = 0; y < height; y++)
            {
                using var pen = new D.Pen(D.Color.FromArgb(40, 90, y + top));
                draw.DrawLine(pen, 0, y, width - 1, y);
            }
            source.Refresh();
        }
        int top = 0;
        source.MouseWheel += (_, e) =>
        {
            if (e.Delta >= 0 || Native.GetForegroundWindow() != source.Handle) return;
            top += step;
            Draw(top);
        };
        source.Show();
        Draw(0);
        await Task.Delay(160);
        // Establish focus before measuring the controller. The driver may
        // still be finishing the preceding modal selector's activation.
        if (Native.GetForegroundWindow() != source.Handle)
        {
            nint fixture = source.Handle;
            await Task.Run(() =>
            {
                var element = System.Windows.Automation.AutomationElement.FromHandle(fixture);
                if (element.Current.ProcessId != Environment.ProcessId || element.Current.NativeWindowHandle != fixture)
                    throw new InvalidOperationException("Unexpected scroll fixture.");
                element.SetFocus();
            });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        Expect(Native.GetForegroundWindow() == source.Handle, "synthetic scroll document starts in the foreground");
        // Windows can widen the active form to its minimum tracking width.
        // The unscaled test bitmap still occupies exactly the top-left 160 × 120.
        var pixels = new D.Rectangle(D.Point.Empty, rows.Size);
        var region = source.RectangleToScreen(pixels);
        Expect(source.ClientRectangle.Contains(pixels) && region.Width == width && region.Height == height,
            $"scroll fixture physical bounds {region.Width} × {region.Height}");
        int reads = 0, mismatches = 0, probes = 0;
        nint document = source.Handle, controller = 0;
        void CheckArea(D.Rectangle area)
        {
            if (area != region || area.Width != width || area.Height != height) throw new InvalidOperationException();
            for (int y = area.Top; y < area.Bottom; y += 4)
                for (int x = area.Left; x < area.Right; x += 4)
                {
                    var hit = WindowFromPoint(new D.Point(x, y));
                    if (hit != document && (hit == 0 || hit != controller))
                        throw new InvalidOperationException("Synthetic scroll fixture obscured.");
                }
        }
        byte[] Probe(D.Rectangle area, D.Rectangle bar)
        {
            CheckArea(area);
            var sample = ScrollCapture.ProbeScreen(area, bar);
            System.Threading.Interlocked.Increment(ref probes);
            return sample;
        }
        BitmapSource Read(D.Rectangle area)
        {
            CheckArea(area);
            var frame = Snip.Read(area);
            var sample = new byte[width * height * 3];
            frame.CopyPixels(sample, width * 3, 0);
            mismatches += Enumerable.Range(0, width * height).Count(i =>
                sample[3*i] != i / width + top || sample[3*i+1] != 90 || sample[3*i+2] != 40);
            reads++;
            return frame;
        }
        var prior = Application.Current.Windows.Cast<Window>().ToArray();
        var result = ScrollCapture.RunAsync(region, Appearance.Default, Read, Probe);
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var bar = (ScrollCapture.Session)Application.Current.Windows.Cast<Window>().Except(prior).Single();
            controller = bar.Handle();
            Expect(ScrollCapture.DocumentAt(region) == document,
                "physical pointer hit tests pass through the selected region to the scrolling document");
            for (int n = 0; n < 150 && System.Threading.Volatile.Read(ref probes) < 2; n++) await Task.Delay(20);
            Expect(probes >= 2 && reads > 0 && bar.Views == 1,
                "first view and idle probes start without a controller click");
            Expect(Native.GetForegroundWindow() == source.Handle && !bar.IsActive,
                $"opening the scroll controller leaves the synthetic document active (bar active: {bar.IsActive})");
            for (int i = 1; i <= 2; i++)
            {
                if (i == 2)
                {
                    Native.SetWindowPos(controller, -1, region.Left + width / 2, region.Top, 0, 0, 0x11);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
                // Send wheel input only to this synthetic control. No pointer
                // movement, controller clicks or system-wide input.
                int point = ((region.Top + 10) << 16) | ((region.Left + 10) & 0xffff);
                SendControllerMessage(document, 0x020a, -120 << 16, point);
                Expect(top == i * step, "the active document handles a wheel step");
                for (int n = 0; n < 150 && bar.Views < i + 1; n++) await Task.Delay(20);
                Expect(bar.Views == i + 1 && mismatches == 0 &&
                    bar.IsVisible && bar.Opacity == 1 && Native.GetForegroundWindow() == document,
                    $"automatically append synthetic wheel rows and preserve focus (view {i + 1}, reads {reads}, mismatched pixels {mismatches})");
            }
            Expect(Native.GetForegroundWindow() == source.Handle, "adding the view leaves the document active");
            bar.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(bar)!, 0, Key.Enter)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            var image = await result.WaitAsync(TimeSpan.FromSeconds(4));
            Expect(image != null && image.PixelWidth == width && image.PixelHeight == height + 2 * step,
                $"three physical frames form one image with the exact overlap removed ({image?.PixelWidth} × {image?.PixelHeight})");
            var bytes = new byte[width * 3 * (height + 2 * step)];
            image!.CopyPixels(bytes, width * 3, 0);
            Expect(Enumerable.Range(0, width * (height + 2 * step)).All(i =>
                bytes[3*i] == i / width && bytes[3*i + 1] == 90 && bytes[3*i + 2] == 40),
                "every captured scroll pixel matches, including beneath the control bar");
        }
        finally { ScrollCapture.StopAll(); }
    }
}
