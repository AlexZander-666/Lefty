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
                    ((StackPanel)b.Content).Children.OfType<TextBlock>().First().Text ==
                        System.Windows.Automation.AutomationProperties.GetName(b) &&
                    ((StackPanel)b.Content).Children.OfType<TextBlock>().Last().Text ==
                        System.Windows.Automation.AutomationProperties.GetAcceleratorKey(b) &&
                    ((string)b.ToolTip).EndsWith(System.Windows.Automation.AutomationProperties.GetAcceleratorKey(b))),
                    "capture tools show the active selection keys beside the labels");
                Expect(new[] { Feature.Scroll, Feature.Record, Feature.PinCapture, Feature.CopyCapture, Feature.CopyFull }
                    .All(f => tools.Contains(f)) && tools.Count(f => f == Feature.Scan) == 2,
                    "all enabled capture modes and outputs are available before drawing");
                var area = new D.Rectangle(bounds.Left + 30, bounds.Top + 30, 80, 80);
                if (english)
                {
                    glass.SelectArea(area);
                    glass.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(glass)!, 0, Key.X)
                        { RoutedEvent = Keyboard.PreviewKeyDownEvent });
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
        // Follow the actual selector → controller → workbench route with two
        // generated views. Neither the desktop nor the clipboard is a source.
        var original = panel.Shortcuts;
        var region = new D.Rectangle(40, 40, 64, 96);
        int reads = 0;
        BitmapSource Read(D.Rectangle area)
        {
            if (area != region) throw new InvalidOperationException();
            int top = reads++ * 60;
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
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
            await WaitFor(() => !panel.IsModal && panel.IsVisible, "scrolling without outputs returns to the workspace");
            Expect(reads == 0 && Controller() == null && panel.Status.IsVisible &&
                panel.Status.Text.Contains("常用功能"), "explain how to restore an output before capturing");
            panel.Shortcuts = KeyMap.Default.WithPins([Feature.Scroll, Feature.CopyCapture]).WithRemoval(true);
            panel.UpdateShortcutHints();
            panel.BeginScan(CaptureMode.Scroll, read: Read);
            await WaitFor(() => Selector() != null, "scroll selector opens from the workspace");
            Selector()!.SelectArea(region);
            await WaitFor(() => Controller() != null, "scroll controller replaces the selector");
            var bar = Controller()!;
            var content = (StackPanel)((Border)bar.Content).Child;
            var buttons = ((Panel)content.Children[^1]).Children.Cast<Button>().ToArray();
            // WM_MOUSEACTIVATE with HTCLIENT and WM_LBUTTONDOWN. Query the
            // controller's own HWND only. No keyboard or mouse input is sent.
            Expect(!bar.ShowActivated && !bar.IsActive && buttons.All(b => !b.Focusable) &&
                SendControllerMessage(bar.Handle(), 0x0021, bar.Handle(), (0x0201 << 16) | 1) == 3,
                "mouse activation keeps the document active without discarding the controller click");
            for (int i = 1; i <= 2; i++)
            {
                Click(buttons[0]);
                await WaitFor(() => buttons[0].IsEnabled && reads == i && buttons[1].IsEnabled,
                    "scrolling capture uses the supplied view reader");
            }
            Click(buttons[1]);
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
        }
        finally { source.Close(); }
    }

    private static async Task ScrollingPixelsFixture(Desk desk)
    {
        const int width = 160, height = 120, step = 68;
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
        bool scrolled = false;
        source.MouseWheel += (_, e) =>
        {
            if (e.Delta >= 0 || Native.GetForegroundWindow() != source.Handle) return;
            scrolled = true;
            Draw(step);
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
        int reads = 0, mismatches = 0;
        BitmapSource Read(D.Rectangle area)
        {
            if (area != region || area.Width != width || area.Height != height) throw new InvalidOperationException();
            for (int y = area.Top; y < area.Bottom; y += 4)
                for (int x = area.Left; x < area.Right; x += 4)
                    if (WindowFromPoint(new D.Point(x, y)) != source.Handle)
                        throw new InvalidOperationException("Synthetic scroll fixture obscured.");
            var frame = Snip.Read(area);
            var sample = new byte[width * height * 3];
            frame.CopyPixels(sample, width * 3, 0);
            mismatches = Enumerable.Range(0, width * height).Count(i =>
                sample[3*i] != i / width + reads * step || sample[3*i+1] != 90 || sample[3*i+2] != 40);
            reads++;
            return frame;
        }
        var prior = Application.Current.Windows.Cast<Window>().ToArray();
        var result = ScrollCapture.RunAsync(region, Appearance.Default, (Style)desk.Resources[typeof(Button)], Read);
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var bar = Application.Current.Windows.Cast<Window>().Except(prior).Single();
            var content = (StackPanel)((Border)bar.Content).Child;
            var buttons = ((Panel)content.Children[^1]).Children.Cast<Button>().ToArray();
            Expect(Native.GetForegroundWindow() == source.Handle && !bar.IsActive,
                $"opening the scroll controller leaves the synthetic document active (bar active: {bar.IsActive})");
            for (int i = 0; i < 2; i++)
            {
                if (i > 0)
                {
                    // Deliver one wheel message only to this synthetic control.
                    // Do not move the pointer or send system-wide input.
                    int point = ((region.Top + 10) << 16) | ((region.Left + 10) & 0xffff);
                    SendControllerMessage(source.Handle, 0x020a, -120 << 16, point);
                    Expect(scrolled, "the active document handles a wheel step after Start");
                    Native.SetWindowPos(bar.Handle(), -1, region.Left, region.Top, 0, 0, 0x11);
                    await Task.Delay(90);
                    Expect(Native.GetForegroundWindow() == source.Handle && !buttons[0].Focusable,
                        "Add view cannot take keyboard focus from the active scroll document");
                }
                buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int n = 0; !buttons[0].IsEnabled && n < 150; n++) await Task.Delay(20);
                Expect(reads == i + 1 && mismatches == 0 && buttons[1].IsEnabled && bar.IsVisible && bar.Opacity == 1,
                    $"capture synthetic rows and restore the scroll controller (view {i + 1}, reads {reads}, mismatched pixels {mismatches})");
            }
            Expect(Native.GetForegroundWindow() == source.Handle, "adding the view leaves the document active");
            bar.Activate();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(buttons[0].Focusable && buttons[0].Focus(), "reactivating the controller restores keyboard navigation");
            buttons[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var image = await result.WaitAsync(TimeSpan.FromSeconds(4));
            Expect(image != null && image.PixelWidth == width && image.PixelHeight == height + step,
                $"two physical frames form one image with the exact overlap removed ({image?.PixelWidth} × {image?.PixelHeight})");
            var bytes = new byte[width * 3 * (height + step)];
            image!.CopyPixels(bytes, width * 3, 0);
            Expect(Enumerable.Range(0, width * (height + step)).All(i =>
                bytes[3*i] == i / width && bytes[3*i + 1] == 90 && bytes[3*i + 2] == 40),
                "every captured scroll pixel matches, including beneath the control bar");
        }
        finally { ScrollCapture.StopAll(); }
    }
}
