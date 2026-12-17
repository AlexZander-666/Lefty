using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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

    private static void SaveRecordingControl(FrameworkElement view, string name)
    {
        if (snapshots == null) return;
        view.UpdateLayout();
        var visual = new System.Windows.Media.DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            if (Window.GetWindow(view) is RegionRecorder recorder)
                draw.DrawRectangle(recorder.Background, null, new Rect(view.RenderSize));
            draw.DrawRectangle(new System.Windows.Media.VisualBrush(view), null, new Rect(view.RenderSize));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth), (int)Math.Ceiling(view.ActualHeight),
            96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(System.IO.Path.Combine(snapshots, name + ".png"));
        encoder.Save(stream);
    }

    private static void CheckRecordingOptions(RegionRecorder recorder, bool english)
    {
        var body = (StackPanel)recorder.Content;
        var header = (DockPanel)body.Children.OfType<Border>().Single().Child;
        Expect(recorder.WindowStyle == WindowStyle.None &&
            HasHeadingIcon(header.Children.OfType<TextBlock>().First(), Feature.Record, recorder.Title) &&
            header.Children.OfType<TextBlock>().Last().Text.Contains("px") &&
            HasActionIcon(header.Children.OfType<Button>().Single(), "×"),
            "recorder header shows the named camera icon, dimensions and a close action");
        var options = body.Children.OfType<StackPanel>().First();
        var formats = options.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single()
            .Children.OfType<RadioButton>().ToArray();
        var channels = options.Children.OfType<CheckBox>().ToArray();
        var buttons = body.Children.OfType<DockPanel>().Single().Children.OfType<Button>().ToArray();
        Expect(options.IsVisible && formats.Length == 4 && formats.Single(f => f.IsChecked == true).Content is "MP4" &&
            channels.Length == 2 && channels.All(c => c.IsVisible && c.IsChecked == false) &&
            buttons.All(b => b.ContentTemplate != null && b.ToolTip is string hint &&
                hint.Contains(AutomationProperties.GetName(b))) &&
            AutomationProperties.GetName(buttons.Single(b => b.IsDefault)) == (english ? "Start recording" : "开始录制"),
            "recorder settings use named icon controls and default to silent MP4");
        var status = body.Children.OfType<TextBlock>().Single();
        Expect(status.Visibility == Visibility.Collapsed && status.Text.Length == 0 && status.DesiredSize.Height == 0,
            "recording settings reserve no space for the old explanatory paragraph");
        SaveRecordingControl(body, english ? "record-options-en" : "record-options-zh");
        formats[1].IsChecked = true;
        Expect(channels.All(c => c.Visibility == Visibility.Collapsed) &&
            status.Visibility == Visibility.Collapsed && status.Text.Length == 0,
            "animated formats hide sound choices and keep the settings description out of the layout");
        formats[0].IsChecked = true;
        recorder.UpdateLayout();
    }

    private static async Task CaptureToolbarChecks(D.Rectangle bounds)
    {
        await CheckIndependentCapture();
        var sample = BitmapSource.Create(1,1,96,96,System.Windows.Media.PixelFormats.Bgra32,null,
            new byte[] { 21,42,84,128 },4);
        sample.Freeze();
        var payload = await CaptureFiles.PrepareImageAsync(sample);
        var pixel = new byte[4];
        if (payload.GetData("PNG") is System.IO.MemoryStream png)
            new FormatConvertedBitmap(CapturePin.Decode(png.ToArray()),System.Windows.Media.PixelFormats.Bgra32,null,0)
                .CopyPixels(pixel,4,0);
        Expect(payload.ContainsImage() && pixel[3] == 128,
            "clipboard payload carries a bitmap and alpha-preserving PNG without changing the clipboard");
        uint sequence = 1;
        bool written = false;
        var copy = CaptureFiles.CopyImageAsync(PictureTools.Blank(1280,720), () => sequence++, _ => written = true);
        Expect(!await copy && !written, "a newer clipboard item wins while PNG compression runs off the dispatcher");
        Expect(await CaptureFiles.CopyImageAsync(sample, () => sequence, data => written = data.ContainsImage()) && written,
            "unchanged clipboard accepts both image formats after asynchronous compression");
        var map = KeyMap.Default.WithKeys(Feature.PinCapture, [new Chord(Key.J, ModifierKeys.Alt)]);
        var secondary = new Snip(bounds, map: map, independent: true) { Opacity = 0, ShowActivated = false };
        try
        {
            secondary.Show();
            var area = new D.Rectangle(bounds.Left + 40, bounds.Top + 40, 160, 90);
            secondary.SelectArea(area);
            secondary.HandleKey(Key.S);
            secondary.HandleKey(Key.R);
            Expect(secondary.IsVisible && secondary.Choice == null && secondary.SelectedMode == CaptureMode.Region,
                "a secondary snip cannot start a second recording or scroll session");
            Expect(secondary.HandleKey(Key.J,ModifierKeys.Alt) &&
                secondary.Choice == new CaptureArea(area,CaptureMode.Region,Feature.PinCapture),
                "capture honors a customized output key without changing the original session");
        }
        finally { if (secondary.IsVisible) secondary.Close(); }
        // Standalone selectors return an action only. No pixels or clipboard access.
        foreach (bool english in new[] { false, true })
        {
            var switchMode = new Snip(bounds, english) { Opacity = 0, ShowActivated = false };
            try
            {
                switchMode.Show();
                var adjusted = new D.Rectangle(bounds.Left + 55, bounds.Top + 72, 216, 129);
                switchMode.SelectArea(adjusted);
                Expect(switchMode.HandleKey(Key.R) && switchMode.IsVisible && switchMode.Selection == adjusted &&
                    switchMode.SelectedMode == CaptureMode.Record && switchMode.Choice == null,
                    "switching a selected snip to recording never starts or opens settings");
                Expect(switchMode.HandleKey(Key.Enter, repeat: true) && switchMode.Choice == null &&
                    !switchMode.HandleKey(Key.Enter, ModifierKeys.Shift) && switchMode.Choice == null,
                    "held or modified Enter cannot commit recording");
                switchMode.SelectArea(new D.Rectangle(bounds.Right - 2, adjusted.Top, 100, adjusted.Height));
                Expect(switchMode.HandleKey(Key.Enter) && switchMode.IsVisible && switchMode.Choice == null,
                    "recording rechecks physical bounds before accepting Enter");
                switchMode.SelectArea(adjusted);
                Expect(switchMode.HandleKey(Key.Enter) &&
                    switchMode.Choice == new CaptureArea(adjusted, CaptureMode.Record, Feature.Record, StartRecording: true),
                    "one unmodified Enter starts the corrected selection without frozen pixels or settings");
            }
            finally { if (switchMode.IsVisible) switchMode.Close(); }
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
            foreach (var mode in new[] { CaptureMode.Record, CaptureMode.Scroll })
            {
                var live = new Snip(bounds, english, mode) { Opacity = 0, ShowActivated = false };
                try
                {
                    live.Show();
                    var area = new D.Rectangle(bounds.Left + 30, bounds.Top + 30, 125, 12);
                    live.SelectArea(area);
                    live.UpdateLayout();
                    var canvas = ((Grid)live.Content).Children.OfType<Canvas>().Single();
                    var controls = (WrapPanel)canvas.Children.OfType<Border>().Single().Child;
                    var confirm = controls.Children.OfType<Button>().Single(b => Equals(b.Tag, Features.Capture(mode)));
                    string title = AutomationProperties.GetName(confirm);
                    Expect(live.Choice == null && confirm.IsVisible && confirm.Content is System.Windows.Shapes.Path &&
                        confirm.ToolTip is string hint && hint.Contains(title) &&
                        title.Contains(english ? (mode == CaptureMode.Record ? "Recording" : "Start") :
                            (mode == CaptureMode.Record ? "录屏" : "长截图")), "localized live capture confirmation");
                    if (mode == CaptureMode.Record)
                    {
                        SaveRecordingControl((Border)controls.Parent, english ? "record-selection-en" : "record-selection-zh");
                        var instant = controls.Children.OfType<Button>().Single(b => b.Tag is Key.Enter);
                        Expect(AutomationProperties.GetAcceleratorKey(confirm) == "" &&
                            ((System.Windows.Shapes.Path)confirm.Content).Data.ToString() == FeatureIcons.For(Feature.More).ToString() &&
                            AutomationProperties.GetAcceleratorKey(instant) == "Enter" &&
                            AutomationProperties.GetName(instant).Contains(english ? "silent MP4" : "无声 MP4"),
                            "only the start icon advertises Enter and the ellipsis opens recording options");
                    }
                    if (mode == CaptureMode.Scroll)
                    {
                        confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(live.IsVisible && live.Choice == null, "too-short scroll selection remains adjustable");
                    }
                    area.Height = 75;
                    live.SelectArea(area);
                    confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Expect(live.Choice == new CaptureArea(area,mode,Features.Capture(mode)),
                        "live confirmation uses the corrected region");
                }
                finally { if (live.IsVisible) live.Close(); }
            }
        }
    }

    private static async Task CheckIndependentCapture()
    {
        var profile = AppearanceProfile.Default with { AutoTranslate = false };
        var host = new Desk(profile);
        using var session = new DesktopSession(profile, host);
        try
        {
            host.Reveal();
            var picture = PictureTools.Blank(180, 100);
            host.ShowWords("", picture);
            var pin = host.PinCurrent()!;
            session.PrepareTrayMenu();
            pin.SetClickThrough(true);
            var restore = session.PrepareTrayMenu()!.Items["RestorePins"];
            Expect(restore != null && pin.ClickThrough, "passive pins expose a tray recovery command");
            restore!.PerformClick();
            Expect(!pin.ClickThrough && session.PrepareTrayMenu()!.Items["RestorePins"] == null,
                "the tray restores pin interaction and removes the recovery command");
            pin.Close();
            var area = new D.Rectangle(80,80,320,180);
            await CheckNestedSnips(host, session, area);
            await CheckIndependentRecognition(host, picture);
            await CheckIndependentWords(host);
            Expect(host.PicturePreview.Source == picture, "nested captures leave the existing drawer intact");
            bool independent = false;
            Task completion = Task.CompletedTask;
            var inspect = host.Dispatcher.InvokeAsync(() =>
            {
                var recorder = Application.Current.Windows.OfType<RegionRecorder>().Single();
                try
                {
                    CheckRecordingOptions(recorder, false);
                    completion = host.BeginIndependentScan();
                    var selection = Application.Current.Windows.OfType<Snip>().SingleOrDefault(w => w.IsVisible);
                    independent = selection != null && recorder.IsEnabled && host.IndependentScanActive;
                    selection?.Close();
                }
                finally { recorder.Close(); }
            },DispatcherPriority.ApplicationIdle);
            RegionRecorder.Start(host, area, profile.Current);
            await inspect;
            await completion.WaitAsync(TimeSpan.FromSeconds(5));
            Expect(independent && !host.IndependentScanActive && host.PicturePreview.Source == picture,
                $"cancelling a secondary selector leaves the recorder enabled and preserves the image drawer (independent={independent}, active={host.IndependentScanActive}, same={host.PicturePreview.Source == picture})");
        }
        finally { host.CleanUp(); host.Close(); }
    }

    private static async Task CheckIndependentRecognition(Desk host, BitmapSource picture)
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        string? copied = null;
        var first = host.RecognizeIndependent(picture, false, value => copied = value, (_,_,_) => pending.Task);
        var next = host.BeginIndependentScan();
        try
        {
            Expect(host.IndependentScanActive && Application.Current.Windows.OfType<Snip>().Any(s => s.IsVisible),
                "a pending independent OCR result does not lock the screenshot shortcut");
        }
        finally
        {
            foreach (var s in Application.Current.Windows.OfType<Snip>().ToArray()) s.Close();
            await next.WaitAsync(TimeSpan.FromSeconds(5));
        }
        await host.RecognizeIndependent(picture, false, value => copied = value, (_,_,_) => Task.FromResult("new"));
        pending.SetResult("stale");
        await first;
        Expect(copied == "new" && !host.IndependentScanActive, "obsolete OCR cannot replace a more recent copy");
    }

    private static async Task CheckNestedSnips(Desk host, DesktopSession session, D.Rectangle area)
    {
        Snip[] Open() => Application.Current.Windows.OfType<Snip>().Where(w => w.IsVisible).ToArray();
        static async Task Settle()
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        var desktop = FrozenDesktop.Capture(area, r =>
        {
            var pixels = BitmapSource.Create(r.Width,r.Height,96,96,System.Windows.Media.PixelFormats.Bgr24,
                null,new byte[r.Width*r.Height*3],r.Width*3);
            pixels.Freeze();
            return pixels;
        });
        try
        {
            session.DispatchShortcut('O');
            await Settle();
            var parent = Open().Single();
            session.DispatchShortcut('O');
            Expect(Open().Length == 1, "a selector awaiting a region ignores repeated shortcuts");
            await parent.PreparePreview(CaptureMode.Region,Task.FromResult(desktop));
            parent.SelectArea(area);
            parent.HandleKey(Key.T);
            var mark = parent.ActiveMarkup!;
            mark.Begin(new Point(24,20));
            mark.Label.Text = "Lefty 文字";
            mark.Label.Select(1,3);
            session.DispatchShortcut('O');
            await Settle();
            Expect(Open().Length == 2 && host.IndependentScanActive && !parent.IsEnabled,
                "the global shortcut suspends an edited snip and starts a new region");
            var child = Open().Single(w => w != parent);
            session.DispatchShortcut('O');
            Expect(Open().Length == 2, "repeating before drawing does not stack selectors");
            await child.PreparePreview(CaptureMode.Region,Task.FromResult(desktop));
            child.SelectArea(area);
            session.DispatchShortcut('O');
            await Settle();
            Expect(Open().Length == 3 && !child.IsEnabled, "an independent crop also accepts another capture");
            Open().Single(w => w != child && w != parent).HandleKey(Key.Escape);
            await Settle();
            Expect(child.IsEnabled && !parent.IsEnabled && child.Selection == area, "Esc returns one level");
            child.SaveSelection(image => image.PixelWidth == area.Width);
            await Settle();
            Expect(!host.IndependentScanActive && parent.IsEnabled && parent.Selection == area &&
                mark.Label.IsVisible && mark.Label.Text == "Lefty 文字" && mark.Label.SelectionStart == 1 &&
                mark.Label.SelectionLength == 3, "finishing another image preserves pending text and its selection");
            mark.Render();
            mark.Undo();
            Expect(!mark.HasEdits && mark.CanRedo, "the original undo history remains editable");
        }
        finally
        {
            foreach (var w in Open()) w.Close();
            await Settle();
        }
    }

    private static async Task ScrollReturnChecks(Desk panel)
    {
        await CheckScrollOutputRecovery();
        // Follow the actual selector → controller → on-image editor route with two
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
        CaptureEditor? Canvas() => Application.Current.Windows.OfType<CaptureEditor>().SingleOrDefault(w => w.IsVisible);
        var draft = panel.Editor.Text;
        var existing = panel.PicturePreview.Source;
        try
        {
            panel.Shortcuts = KeyMap.Default.WithPins([Feature.Scroll]).WithRemoval(true);
            panel.UpdateShortcutHints();
            panel.BeginScan(CaptureMode.Scroll, read: Read);
            await WaitFor(() => Selector() != null, "scroll-only shortcut opens the selector");
            Selector()!.SelectArea(region);
            await WaitFor(() => Controller() is ScrollCapture.Session { Views: 2 }, "scroll-only preset still permits PNG export");
            ((ScrollCapture.Session)Controller()!).Finish();
            await WaitFor(() => Canvas() != null, "finishing opens the image itself before any OCR or workspace");
            Expect(!panel.IsVisible && panel.PicturePreview.Source == existing && Canvas()!.BaseImage.PixelHeight == 156,
                "complete scroll is editable without opening the workspace");
            Expect(Canvas() is { SaveButton.IsVisible: true, CopyButton: null, PinButton: null, RecognizeButton: null },
                "save remains available without exposing disabled commands");
            Canvas()!.Close();
            await WaitFor(() => !panel.IsModal && panel.IsVisible, "closing the canvas restores the previous window");
            Expect(panel.Editor.Text == draft && panel.PicturePreview.Source == existing, "discard leaves the original draft and image untouched");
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
            await WaitFor(() => Canvas() != null && !panel.IsVisible, "copy-only preset opens directly on the stitched image");
            var editor = Canvas()!;
            editor.Commit(new CaptureMark(MarkKind.Mask,System.Windows.Media.Colors.Red,4,
                new[] { new Point(4,129), new Point(40,148) },""));
            await panel.BeginIndependentScan();
            Expect(Selector() == null && editor.IsEnabled, "disabled Scan is respected in the scroll editor");
            var limited = panel.Shortcuts;
            panel.Shortcuts = KeyMap.Default;
            var secondary = panel.BeginIndependentScan();
            try
            {
                Expect(Selector() != null && !editor.IsEnabled, "a completed long image can be suspended while editing");
            }
            finally
            {
                Selector()?.Close();
                await secondary.WaitAsync(TimeSpan.FromSeconds(5));
                panel.Shortcuts = limited;
            }
            Expect(editor.IsEnabled && editor.IsVisible, "a cancelled capture resumes the scroll editor");
            BitmapSource? copied = null;
            editor.Copy(image => copied = image);
            Expect(copied is { PixelWidth: 64, PixelHeight: 156 } && panel.PicturePreview.Source == existing &&
                editor is { CopyButton.IsVisible: true, PinButton: null, RecognizeButton: null } &&
                PictureTools.ColorAt(copied,20,135) == System.Windows.Media.Colors.Black &&
                PictureTools.ColorAt(copied,20,152).B == 152,
                "manual copy includes bottom marks and every row of the scroll without changing the drawer");
            editor.Close();
            await WaitFor(() => !panel.IsModal && panel.IsVisible, "close the scroll editor without starting OCR");
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
            await CheckLongCanvas(panel);
            await panel.ReadCapture(copied!, (_, _, _) => throw new InvalidOperationException(), scrolling: true);
            BitmapSource? retained = null;
            panel.CopyCapture(image => retained = image);
            Expect(retained == copied && panel.CopyPicture.IsVisible && panel.DrawerTitle.Text.Contains("64 × 156"),
                "OCR failure preserves the stitched image for manual copy");
        }
        finally
        {
            Canvas()?.Close();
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
                    CheckRecordingOptions(recorder, true);
                    Native.GetWindowRect(recorder.Handle(), out var r);
                    bar = D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    bool space = bar.Width <= (work.Width - area.Width) / 2 ||
                        bar.Height <= (work.Height - area.Height) / 2;
                    placed = work.Contains(bar) && (!space || !bar.IntersectsWith(area));
                }
                finally { recorder.Close(); }
            };
            closeRecorder.Start();
            try { RegionRecorder.Start(panel, area, Appearance.Default with { English = true, Dark = true }); }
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
            var active = Native.GetForegroundWindow();
            string Owner(nint window) => window == document ? "document" : window == controller ? "preview" :
                window == 0 ? "none" : Native.IsOurWindow(window) ? "other fixture" : "external";
            Expect(active == document && !bar.IsActive,
                $"opening the scroll controller leaves the synthetic document active (foreground: {Owner(active)}, bar active: {bar.IsActive})");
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
                if (Native.GetForegroundWindow() != document) throw new InvalidOperationException("Scroll fixture lost focus.");
                SendControllerMessage(document, 0x020a, -120 << 16, point);
                Expect(top == i * step, "the active document handles a wheel step");
                for (int n = 0; n < 150 && bar.Views < i + 1; n++) await Task.Delay(20);
                active = Native.GetForegroundWindow();
                Expect(bar.Views == i + 1 && mismatches == 0 &&
                    bar.IsVisible && bar.Opacity == 1 && active == document,
                    $"automatically append synthetic wheel rows and preserve focus (views {bar.Views}/{i + 1}, reads {reads}, mismatched pixels {mismatches}, foreground {Owner(active)}, visible {bar.IsVisible}, opacity {bar.Opacity})");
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
        source.Hide();
        await ScrollDocumentFixture();
    }
}
