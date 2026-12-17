using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class Checks
{
    private static void TrayRecoveryChecks()
    {
        bool ready = false, exists = false;
        int adds = 0, deletes = 0, calls = 0;
        var registration = new TrayRegistration(op =>
        {
            calls++;
            if (op == TrayOperation.Delete) { deletes++; return true; }
            if (op == TrayOperation.Modify) return ready && exists;
            adds++;
            return exists = ready;
        }, () => exists);
        registration.Refresh();
        Expect(!registration.Registered && registration.Delay == 250, "shell refuses icon during logon");
        registration.Refresh();
        Expect(!registration.Registered && registration.Delay == 500, "second failure backs off");
        for (int i = 0; i < 9; i++) registration.Refresh();
        Expect(registration.Delay == 8000, "bounded tray retry interval");
        ready = true;
        registration.Refresh();
        int installed = adds;
        registration.Refresh();
        Expect(registration.Registered && registration.Delay == 0 && installed == adds,
            "duplicate TaskbarCreated modifies the existing icon");
        int healthy = calls;
        registration.Check();
        Expect(healthy == calls, "the health check leaves an existing or folded icon alone");
        exists = false;
        registration.Check();
        Expect(registration.Registered && exists && adds == installed + 1, "lost icon is registered again without a broadcast");
        ready = false;
        registration.Refresh();
        registration.Dispose();
        int stopped = calls;
        registration.Check();
        registration.Refresh();
        registration.Dispose();
        Expect(!registration.Registered && registration.Delay == 0 && deletes == 1 && calls == stopped,
            "late retry cannot resurrect the tray after exit");
    }

    internal static async Task Startup(DesktopSession session)
    {
        var root = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(root, "coreclr.dll")))
        {
            bool Local(string file) => string.Equals(file,Path.Combine(root,Path.GetFileName(file)),StringComparison.OrdinalIgnoreCase);
            using var process = Process.GetCurrentProcess();
            Expect(Local(typeof(object).Assembly.Location) && Local(typeof(Window).Assembly.Location) &&
                process.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Equals("coreclr.dll", StringComparison.OrdinalIgnoreCase) && Local(m.FileName)),
                "the extracted app loads CoreCLR, CoreLib and WPF from its own directory");
        }
        // Launch animation is checked independently of shortcuts held by other apps.
        session.Start(showConflictDialog: false);
        Expect(Application.Current.MainWindow is Desk { IsVisible: true } && session.Tutorial == null,
            "cold launch opens the workbench without an automatic tutorial");
        var desk = (Desk)Application.Current.MainWindow;
        var splash = session.Launch;
        Expect((splash != null) == (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast),
            "startup respects system motion and contrast preferences");
        if (splash != null)
        {
            var elapsed = Stopwatch.StartNew();
            var screen = splash.Display;
            await Task.Delay(530);
            Expect(splash.IsVisible && !splash.IsActive && desk.Editor.IsKeyboardFocused &&
                splash.AllowsTransparency && !splash.ShowInTaskbar && splash.Topmost &&
                Native.GetWindowRect(splash.Handle(), out var region) &&
                region.Right - region.Left >= 160 &&
                Math.Abs(region.Right + region.Left - screen.Right - screen.Left) <= 3 &&
                Math.Abs(region.Top + region.Bottom - screen.Top - screen.Bottom) <= 3,
                "large transparent brand window centered on the active monitor without taking focus");
            Expect(splash.Light.Seconds is > 0 and < 1.1 && splash.EntryOpacity == 0,
                "brand gets its own visible interval before the workbench");
            var frame = new RenderTargetBitmap((int)LaunchLight.Size, (int)LaunchLight.Size, 96, 96, PixelFormats.Pbgra32);
            frame.Render(splash.Light);
            var bytes = new byte[frame.PixelWidth * frame.PixelHeight * 4];
            frame.CopyPixels(bytes, frame.PixelWidth * 4, 0);
            int opaque = 0;
            for (int i = 3; i < bytes.Length; i += 4) if (bytes[i] >= 200) opaque++;
            Expect(opaque > 4000 && bytes[3] == 0 && bytes[^1] == 0,
                "live launch frame has a substantial visible mark and transparent corners");
            while (splash.Light.Seconds < 1.25 && session.Launch != null && elapsed.ElapsedMilliseconds < 3500)
                await Task.Delay(25);
            Expect(splash.Light.Seconds is > 1.1 and < 1.6 && splash.EntryOpacity is > 0 and < 1,
                "workbench fades in while the logo fades out");
            while (session.Launch != null && elapsed.ElapsedMilliseconds < 4000) await Task.Delay(30);
            Expect(!splash.IsVisible && elapsed.ElapsedMilliseconds is >= 1550 and < 4000,
                "one shot completes in full and removes the splash");
            Console.WriteLine($"Startup transition finished in {elapsed.ElapsedMilliseconds} ms");
        }
        using var current = Process.GetCurrentProcess();
        Expect(session.HasTray && desk.IsVisible && !Application.Current.Windows.OfType<Quick>().Any() && session.Tutorial == null,
            "workbench and tray at startup without constructing a hidden quick editor");
        Console.WriteLine($"Keys: {session.Map.Entry}, {session.Map.Recent}, {session.Map.Desk}, {session.Map.Scan}");
        Console.WriteLine($"Workbench working set {current.WorkingSet64} bytes, private {current.PrivateMemorySize64} bytes");
        Expect(session.Launch == null && desk.Opacity == 1 && desk.Editor.IsKeyboardFocused,
            "workbench opens with typing focus");
        desk.Editor.Text = "Workspace draft";
        void QuickShortcut() => session.DispatchShortcut(session.Map.Global().Single(item => item.Hotkey == session.Map.Entry).Id);
        var firstQuick = Stopwatch.StartNew();
        QuickShortcut();
        var quick = Application.Current.Windows.OfType<Quick>().Single();
        Console.WriteLine($"First quick shortcut returned in {firstQuick.Elapsed.TotalMilliseconds:F1} ms");
        await Task.Delay(150);
        Expect(desk.IsVisible && desk.IsEnabled && quick.Entry.IsKeyboardFocused && !quick.Recent.IsVisible && session.Launch == null,
            "quick shortcut opens its input without folding the workspace");
        quick.Entry.Text = "Quick launch";
        quick.HandleKey(Key.S, ModifierKeys.Control);
        Expect(!quick.IsVisible && desk.IsVisible && quick.Count == 1, "saving a quick note leaves the workspace available");
        desk.Fold();
        session.ShowRecent();
        await Task.Delay(150);
        Expect(!desk.IsVisible && quick.Recent.IsVisible &&
            System.Windows.Automation.AutomationProperties.GetAcceleratorKey(quick.Recent) == "Ctrl+D" &&
            quick.ClearRecent.Content is string clearHint && clearHint.Contains("Ctrl+Shift+2"),
            "history stays separate from the workbench and exposes both history shortcuts");
        quick.Hide();
        await Task.Delay(150);
        current.Refresh();
        Console.WriteLine($"Hidden working set {current.WorkingSet64} bytes, private {current.PrivateMemorySize64} bytes");
        session.TrayClick(System.Windows.Forms.MouseButtons.Right);
        Expect(!desk.IsVisible && !quick.IsVisible, "right click does not restore a window");
        session.TrayClick(System.Windows.Forms.MouseButtons.Left);
        session.TrayClick(System.Windows.Forms.MouseButtons.Left);
        await Task.Delay(160);
        Expect(desk.IsVisible && desk.Editor.IsKeyboardFocused && !quick.IsVisible && desk.Editor.Text == "Workspace draft" &&
            session.Launch == null, "tray left click reveals the same workbench without toggling it off");
        session.OpenTutorial();
        await Task.Delay(160);
        session.Tutorial!.HandleKey(Key.Escape);
        Expect(desk.IsVisible && !quick.IsVisible, "manual tutorial returns to the workbench");
        QuickShortcut();
        await Task.Delay(150);
        Expect(desk.IsVisible && quick.Count == 1 && quick.Entry.IsKeyboardFocused,
            "return to quick note with history intact and ready to type");
        quick.Entry.Text = "Keep this draft";
        session.OpenTutorial();
        await Task.Delay(160);
        Expect(session.Tutorial is { IsVisible: true, Next.IsKeyboardFocused: true } && !quick.IsVisible,
            "tutorial takes focus on Next");
        session.Tutorial!.HandleKey(System.Windows.Input.Key.Escape);
        await Task.Delay(200);
        Expect(quick.Entry.IsKeyboardFocused && quick.Count == 1 && quick.Entry.Text == "Keep this draft",
            "dismissing the tour returns focus without altering drafts or history");
        using var other = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--test-relaunch")
            { UseShellExecute = false })!;
        await other.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        for (int i = 0; (!desk.IsVisible || quick.IsVisible) && i < 50; ++i) await Task.Delay(20);
        Expect(other.ExitCode == 0 && desk.IsVisible && !quick.IsVisible && desk.Editor.Text == "Workspace draft" &&
            quick.Entry.Text == "Keep this draft" && session.Launch == null,
            "relaunch returns to workbench and leaves the quick draft intact");
        // Additional HWNDs, tools and layout data must not warm up the startup measurements.
        RestoredWindowChecks();
    }

    private static void RestoredWindowChecks()
    {
        // Apply the saved shape on a fresh HWND. Showing a rectangular desk
        // first would already have set a finite viewport height.
        foreach (var style in new[]
        {
            Appearance.Default with { Outline = Ticket, Aspect = 2.40625 },
            Appearance.Default with { Outline = Ticket, Aspect = 1.95, English = true, Dark = true },
            Appearance.Default with { Outline = ClayLayout.DefaultOutline(), Aspect = 1.75, Clay = true, Ivory = true }
        })
        {
            var shortcuts = style.Clay ? KeyMap.Default.WithPins([Feature.Edit, Feature.Scan]).WithRemoval(true) : null;
            var desk = new Desk(new AppearanceProfile(style, shortcuts)) { ShowActivated = false, Topmost = false, Opacity = 0 };
            desk.UpdateShortcutHints();
            desk.Show();
            try
            {
                desk.UpdateLayout();
                Expect(desk.Shell.Clip == null && desk.Edges.IsVisible && desk.Viewport.MaxHeight > 100 &&
                    double.IsFinite(desk.DraftBox.Height) && desk.Editor.ActualHeight >= 32 &&
                    desk.Editor.ActualHeight < desk.Viewport.MaxHeight &&
                    (!style.Clay || (!desk.Mic.IsVisible && desk.DefaultBar.IsVisible && desk.ClaySurface.Children.Count == 0)),
                    "legacy outlines open in a usable rectangular editor, clay=" + style.Clay + ", English=" + style.English);
                desk.Editor.Text = "draft";
                desk.ShowWords("sample");
                desk.HandleKey(Key.Escape, ModifierKeys.None);
                Expect(desk.Editor.Text == "draft" && !desk.Drawer.IsVisible &&
                    double.IsFinite(desk.Editor.MinHeight) && desk.Editor.MinHeight >= 32,
                    "restored layout survives opening and closing tools");
            }
            finally { desk.CleanUp(); desk.Close(); }
        }
        var flat = Appearance.Default with { Outline = [new(0, 0), new(.5, .5), new(1, 1)] };
        var fallback = new Desk(new AppearanceProfile(flat)) { ShowActivated = false, Topmost = false, Opacity = 0 };
        fallback.Show();
        try
        {
            fallback.UpdateLayout();
            Expect(fallback.Shell.Clip == null && fallback.Editor.IsVisible && fallback.Editor.ActualHeight > 0 &&
                double.IsFinite(fallback.Viewport.MaxHeight),
                "unusable saved outline starts in a rectangular editor");
        }
        finally { fallback.CleanUp(); fallback.Close(); }
    }

    private static async Task LaunchInterruptionChecks()
    {
        var target = new Desk();
        var splash = new LaunchSplash(target);
        try
        {
            splash.Present();
            await Task.Delay(160);
            var field = target.Editor;
            Expect(target.Opacity == 0 && field.IsKeyboardFocused, "workbench editor is ready during the intro");
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, field, "Z"));
            Expect(!splash.IsVisible && target.IsVisible && target.Opacity == 1 && field.Text == "Z" &&
                field.IsKeyboardFocused, "typing through the intro keeps the first character and editing focus");
        }
        finally { target.CleanUp(); target.Close(); }
    }

    private static async Task MoreChecks(Desk panel)
    {
        var dpi = VisualTreeHelper.GetDpi(panel);
        var bounds = new Rectangle(35,45,(int)Math.Ceiling(360 * dpi.DpiScaleX), (int)Math.Ceiling(240 * dpi.DpiScaleY));
        var glass = new Snip(bounds) { Opacity = 0, ShowActivated = false };
        glass.Show();
        await Task.Delay(60);
        void SnapshotOverlay(string name)
        {
            if (snapshots == null) return;
            glass.UpdateLayout();
            var view = (FrameworkElement)glass.Content;
            var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create(Path.Combine(snapshots, name + ".png"));
            png.Save(output);
        }
        SnapshotOverlay("snip-modes");
        var ok = Native.GetWindowRect(glass.Handle(), out var actual);
        Expect(ok && actual.Left == bounds.Left && actual.Top == bounds.Top &&
            actual.Right == bounds.Right && actual.Bottom == bounds.Bottom, "selection overlay covers requested pixel bounds");
        void SelectMode(Key key)
        {
            glass.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(glass)!,0,key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        foreach (var (key,mode) in new[] { (Key.S,CaptureMode.Scroll), (Key.R,CaptureMode.Record), (Key.A,CaptureMode.Region) })
        {
            SelectMode(key);
            Expect(glass.SelectedMode == mode,"selection shortcut " + key + " chooses " + mode);
        }
        foreach (var key in new[] { Key.W, Key.F, Key.D, Key.E, Key.T, Key.Q }) SelectMode(key);
        Expect(glass.SelectedMode == CaptureMode.Region && glass.PendingAction == null,
            "retired capture tools cannot be armed");
        SelectMode(Key.O);
        Expect(glass.PendingAction == Feature.Scan && glass.IsVisible, "OCR can be armed before drawing");
        SelectMode(Key.O);
        Expect(glass.PendingAction == null, "second press clears the armed action");
        var region = new System.Drawing.Rectangle(48, 80, 195, 75);
        glass.SelectArea(region);
        glass.UpdateLayout();
        var controls = ((Grid)glass.Content).Children.OfType<Canvas>().Single().Children.OfType<Border>().Single();
        Expect(Canvas.GetLeft(controls) + controls.ActualWidth <= glass.ActualWidth + 1 &&
            Canvas.GetTop(controls) + controls.ActualHeight <= glass.ActualHeight + 1,
            "the adjusted selection toolbar fits after changing its actions");
        int top = bounds.Top + (int)Math.Ceiling((controls.ActualHeight + 6) * VisualTreeHelper.GetDpi(glass).DpiScaleY);
        glass.SelectArea(Rectangle.FromLTRB(bounds.Left, top, bounds.Right, bounds.Bottom));
        glass.UpdateLayout();
        Expect(Canvas.GetTop(controls) + controls.ActualHeight <= glass.PointFromScreen(new Point(bounds.Left, top)).Y + 1,
            "a narrow gap above the selection is used before obscuring its edges");
        glass.SelectArea(region);
        SnapshotOverlay("snip-actions");
        Expect(glass.HasSelection && glass.IsVisible && glass.Choice == null, "selection waits without acquiring pixels");
        void Drag(int x, int y, int dx, int dy, bool cancel = false)
        {
            var origin = glass.PointFromScreen(new Point(x, y));
            var end = glass.PointFromScreen(new Point(x + dx, y + dy));
            glass.BeginSelection(origin);
            glass.PreviewSelection(end);
            glass.EndSelection(cancel ? null : end);
        }
        Drag(100, 100, 36, 19);
        Expect(glass.Selection == new Rectangle(84,99,195,75), "moving preserves physical size");
        Drag(100, 115, -500, bounds.Height);
        var limited = new Rectangle(bounds.Left, bounds.Bottom - region.Height, 195, 75);
        Expect(glass.Selection == limited, "moving stops at the screen edges");
        Drag(limited.Right, limited.Top, 700, -800, cancel: true);
        Expect(glass.Selection == limited, "losing capture restores the selection");
        foreach (int horizontal in new[] { -1, 0, 1 })
        foreach (int vertical in new[] { -1, 0, 1 })
        {
            if (horizontal == 0 && vertical == 0) continue;
            glass.SelectArea(region);
            Drag(horizontal < 0 ? region.Left : horizontal > 0 ? region.Right : 120,
                 vertical < 0 ? region.Top : vertical > 0 ? region.Bottom : 100, 11, 14);
            Expect(glass.Selection == Rectangle.FromLTRB(horizontal < 0 ? 59 : 48, vertical < 0 ? 94 : 80,
                horizontal > 0 ? 254 : 243, vertical > 0 ? 169 : 155),
                $"drag selection edge or corner {horizontal}, {vertical}");
        }
        Drag(254,169,-400,-400);
        Expect(glass.Selection == new Rectangle(48,80,6,6), "resizing cannot flip or collapse a selection");
        Drag(51,83,10,10);
        Expect(glass.Selection == new Rectangle(58,90,6,6), "even the smallest selection can move");
        SelectMode(Key.Back);
        Expect(!glass.HasSelection && glass.IsVisible, "restart selection without leaving capture");
        glass.SelectArea(region);
        SelectMode(Key.Escape);
        Expect(!glass.IsVisible && glass.Choice == null,"escape dismisses the selector before acquiring pixels");
        glass = new Snip(bounds, true, CaptureMode.Record) { Opacity = 0, ShowActivated = false };
        glass.Show();
        glass.SelectArea(region);
        Expect(glass.IsVisible && glass.Choice == null && glass.Selection == region,
            "the recording shortcut leaves the physical rectangle adjustable");
        Drag(100,100,5,-4);
        Drag(248,151,17,10);
        SelectMode(Key.C);
        SelectMode(Key.T);
        Expect(glass.IsVisible && glass.ActiveMarkup == null, "record selection cannot copy or annotate");
        SelectMode(Key.Back);
        Expect(!glass.HasSelection && glass.SelectedMode == CaptureMode.Record, "record selection can be redrawn");
        glass.SelectArea(region);
        Drag(100,100,5,-4);
        Drag(248,151,17,10);
        SelectMode(Key.Enter);
        Expect(glass.Choice == new CaptureArea(new Rectangle(53,76,212,85),CaptureMode.Record,Feature.Record,StartRecording:true),
            "Enter records the adjusted rectangle directly without any frozen pixels");
        glass = new Snip(bounds) { Opacity = 0, ShowActivated = false };
        glass.Show();
        glass.SelectArea(new Rectangle(48,80,195,12));
        SelectMode(Key.S);
        Expect(glass.IsVisible && glass.HasSelection && glass.Choice == null &&
            glass.SelectedMode == CaptureMode.Region, "short scroll area stays editable without switching modes");
        Drag(120,92,0,30);
        SelectMode(Key.S);
        Expect(glass.Choice == new CaptureArea(new Rectangle(48,80,195,42),CaptureMode.Scroll,Feature.Scroll),
            "scroll starts after correcting the height");
        foreach (var (key, action) in new[] { (Key.C, Feature.CopyCapture), (Key.Enter, Feature.CopyCapture),
            (Key.P, Feature.PinCapture), (Key.O, Feature.Scan), (Key.X, Feature.CopyFull),
            (Key.S, Feature.Scroll), (Key.R, Feature.Record) })
        {
            glass = new Snip(bounds, true) { Opacity = 0, ShowActivated = false };
            glass.Show();
            glass.SelectArea(region);
            Drag(100,100,5,-4);
            Drag(248,151,17,10);
            SelectMode(key);
            var mode = key switch { Key.S => CaptureMode.Scroll, Key.R => CaptureMode.Record, _ => CaptureMode.Region };
            if (mode == CaptureMode.Record)
            {
                Expect(glass.IsVisible && glass.SelectedMode == CaptureMode.Record && glass.Choice == null &&
                    glass.Selection == new Rectangle(53,76,212,85), "R only switches modes and keeps the adjusted selection");
                SelectMode(Key.Enter);
            }
            Expect(glass.Choice == new CaptureArea(new Rectangle(53,76,212,85), mode, action,
                StartRecording: mode == CaptureMode.Record) && !glass.IsVisible,
                "selection command uses the adjusted rectangle without reading personal pixels " + key);
        }
        glass = new Snip(bounds, map: KeyMap.Default.WithPins([Feature.Scan]).WithRemoval(true))
            { Opacity = 0, ShowActivated = false };
        glass.Show();
        SelectMode(Key.W);
        glass.SelectArea(region);
        SelectMode(Key.S);
        SelectMode(Key.C);
        Expect(glass.SelectedMode == CaptureMode.Region && glass.IsVisible && glass.Choice == null,
            "removed capture modes and outputs cannot be invoked");
        SelectMode(Key.O);
        Expect(glass.Choice?.Action == Feature.Scan, "retain enabled OCR when other tools are removed");
        var scroll = ScrollCapture.RunAsync(bounds,Appearance.Default);
        ScrollCapture.StopAll();
        Expect(await scroll == null,"cancel scroll session before acquiring pixels");
        await RelaunchChecks(panel);
    }

    private static async Task WpfReceiverChecks(Desk panel)
    {
        panel.ApplyAppearance(Appearance.Default with { Clay = true, Outline = ClayLayout.DefaultOutline(), Aspect = 1.75 });
        using (var receiver = StartFixture("--test-wpf"))
        {
            try
            {
                var line = await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
                Expect(long.TryParse(line, out var handle) && handle != 0, "independent WPF fixture");
                Native.GetWindowThreadProcessId((nint)handle, out uint pid);
                Expect(pid == receiver.Id, "verified WPF test process");
                await PrepareFixture(receiver, (nint)handle);
                receiver.StandardInput.WriteLine("focus");
                Expect(await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4)) == "focused" &&
                    Native.GetForegroundWindow() == (nint)handle, "WPF fixture confirms editor focus");
                panel.Reveal();
                // Keep the verified receiver alive until activation crosses
                // the input queues. Closing it early can activate a third HWND.
                for (int i = 0; i < 40 && (!panel.IsActive || !panel.Editor.IsKeyboardFocused ||
                    Native.GetForegroundWindow() != panel.Handle()); ++i) await Task.Delay(20);
                Expect(panel.IsActive && panel.Editor.IsKeyboardFocused && Native.GetForegroundWindow() == panel.Handle(),
                    "workspace owns keyboard focus before closing the WPF receiver");
                panel.RunFeature(Feature.Pick);
                panel.RunFeature(Feature.Deliver);
                Expect(!panel.Write.IsVisible && !panel.Pick.IsVisible && !panel.BindingRow.IsVisible &&
                    !panel.Mold.IsVisible, "legacy layouts do not expose old picker controls");
                receiver.StandardInput.WriteLine("read");
                Expect(await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4)) == "",
                    "retired commands do not write to a WPF field");
            }
            finally
            {
                if (!receiver.HasExited)
                {
                    receiver.StandardInput.Close();
                    try { await receiver.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
                    catch (TimeoutException) when (!receiver.HasExited) { receiver.Kill(); }
                }
            }
        }

    }

    private static async Task RelaunchChecks(Desk panel)
    {
        panel.ApplyAppearance(Appearance.Default);
        panel.Reveal();
        panel.Fold();
        using (var other = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--test-relaunch")
        {
            UseShellExecute = false
        })!)
        {
            await other.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            for (int i=0; !panel.IsVisible && i < 50; ++i) await Task.Delay(20);
            Expect(other.ExitCode == 0 && panel.IsVisible && panel.Editor.Text == "我推荐这个。", "second launch resumes same draft");
        }

        var testWindow = panel.Handle();
        panel.Fold();
        var defaults = KeyMap.Default;
        bool reserved = defaults.Scan.Register(testWindow, 77);
        string? copied = null;
        using var session = new DesktopSession(AppearanceProfile.Default, panel, text => copied = text);
        bool conflictShown = false;
        _ = panel.Dispatcher.InvokeAsync(() =>
        {
            var dialog = Application.Current.Windows.OfType<Confirmation.Dialog>().FirstOrDefault(d => d.IsVisible);
            if (dialog == null) return;
            conflictShown = dialog.Owner == panel && dialog.Message.Text.Contains(defaults.Scan.ToString()) &&
                dialog.Message.Text.Contains("冲突") && dialog.CancelAction.IsDefault &&
                System.Windows.Automation.AutomationProperties.GetName(dialog.AcceptAction).Contains("快捷键");
            dialog.CancelAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        session.Start();
        Expect(conflictShown && session.Launch == null && panel.IsVisible,
            "startup warns once about occupied keys and offers shortcut settings without changing the map");
        defaults = session.Map;
        Expect(defaults == KeyMap.Default, "occupied keys keep the same default layout");
        Console.WriteLine($"Active map: {defaults.Entry}, {defaults.Recent}, {defaults.Desk}, {defaults.Scan}");
        Expect(session.HasTray, "tray created with app icon");
        panel.WindowState = WindowState.Minimized;
        session.Reopen();
        Expect(panel.WindowState == WindowState.Normal && session.HasTray && panel.Editor.Text == "我推荐这个。",
            "reopening repairs the tray and restores the minimized workbench with its draft");
        Expect(!Application.Current.Windows.OfType<Quick>().Any(), "shortcut conflicts leave quick editor deferred");
        Expect(!session.TrayMenuLoaded, "tray commands deferred until first context request");
        session.PrepareTrayMenu();
        Expect(session.TrayMenuLoaded, "tray context request materializes commands");
        Expect(!session.HasKey('V') && !session.HasKey('O') && panel.Status.Text.Contains("冲突"), "hotkey conflict visible");
        var fallback = panel.HomeMenu().Items.OfType<MenuItem>().ToArray();
        Expect(fallback[^3].Header as string == "打开托盘菜单" &&
            fallback[^2].Header as string == "恢复托盘图标" && fallback[^1].Header as string == "退出并清除记录",
            "workbench provides tray recovery and quit without the notification area");
        var edition = session.PrepareTrayMenu()!.Items["InstalledEdition"]!.Text!;
        Expect(edition.Contains(ReleaseClient.CurrentVersion) && edition.Contains(Features.TranslationAvailable ? "完整版" : "精简版"),
            "tray identifies the version and edition of this installation");
        fallback[^2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Expect(panel.Status.Text.Contains("注册") && session.HasTray, "manual tray repair reports registration, not visibility");
        Expect(panel.HandleKey(Key.S, ModifierKeys.Control) && copied == panel.Editor.Text && panel.IsVisible &&
            Application.Current.Windows.OfType<Quick>().Single() is { Count: 1, IsVisible: false } saved &&
            saved.Handle() == 0, "workspace save before first quick launch keeps the note without creating another HWND");
        panel.Fold();
        var downloadId = defaults.Registrations().Single(item => item.Action == Feature.LinkDownload).Id;
        session.DispatchShortcut(downloadId);
        var download = Application.Current.Windows.OfType<LinkDownloadWindow>().Single();
        try
        {
            session.DispatchShortcut(downloadId);
            Expect(download.IsVisible && !download.ShowInTaskbar && !panel.IsVisible &&
                Application.Current.Windows.OfType<LinkDownloadWindow>().Single() == download &&
                panel.Editor.Text == "我推荐这个。" && !Application.Current.Windows.OfType<Quick>().Any(q => q.IsVisible),
                "global download hotkey reuses a standalone prompt without showing the workspace or quick note");
            panel.RunFeature(Feature.LinkDownload);
            Expect(download.ShowInTaskbar && download.Heading.Visibility == Visibility.Visible,
                "the workspace command restores the full download window");
        }
        finally { download.Close(); }
        panel.Reveal();
        session.DispatchShortcut(defaults.Global().Single(item => item.Hotkey == defaults.Entry).Id);
        await Task.Delay(100);
        Expect(session.Launch == null && panel.IsVisible && panel.IsEnabled &&
            Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible).Entry.IsVisible,
            "quick shortcut after the startup warning leaves Home enabled");
        session.TrayClick(System.Windows.Forms.MouseButtons.Left);
        Expect(panel.IsVisible && !Application.Current.Windows.OfType<Quick>().Any(q => q.IsVisible),
            "tray click replaces the input box with the workbench");
        panel.Editor.Focus();
        var currentDraft = panel.Editor.Text;
        var quickWindow = Application.Current.Windows.OfType<Quick>().Single();
        quickWindow.WindowState = WindowState.Minimized;
        session.ShowEntry();
        Expect(quickWindow.WindowState == WindowState.Normal, "quick shortcut restores a minimized editor");
        session.ShowDesk();
        quickWindow.Entry.Text = "separate draft";
        int beforeSave = quickWindow.Count;
        copied = null;
        Expect(beforeSave == 1 && panel.HandleKey(Key.S, ModifierKeys.Control) && copied == currentDraft && quickWindow.Count == beforeSave + 1 &&
            panel.Editor.Text == currentDraft && quickWindow.Entry.Text == "separate draft" &&
            !panel.HandleKey(Key.V, ModifierKeys.Control), "workspace save prepares paste without changing either draft or intercepting Ctrl+V");
        Expect(panel.HandleKey(Key.S, ModifierKeys.Control, repeat: true) && quickWindow.Count == beforeSave + 1,
            "holding Save never creates duplicate entries");
        Console.WriteLine($"Hotkey availability: entry/history={session.QuickKeysRegistered}, workspace={session.HasKey('L')}, capture={session.HasKey('O')}");
        Expect(session.TryKeys(defaults) != null, "conflicting map not saved");
        if (reserved) Native.UnregisterHotKey(testWindow, 77);
        // Probe alternatives for all global commands and the separate typing confirmation.
        var probe = defaults;
        string? error = session.TryKeys(probe);
        if (error != null)
        {
            Console.WriteLine("Default registration conflict verified: " + error);
            const ModifierKeys testMods = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
            var free = Enumerable.Range((int)Key.A, 26).Select(k => new Chord((Key)k, testMods))
                .Where(chord => chord.Register(testWindow, 79) && Native.UnregisterHotKey(testWindow, 79))
                .Take(9).ToArray();
            if (free.Length == 9)
            {
                probe = (defaults with { Entry = free[0], Recent = free[1], Desk = free[2], Scan = free[3], Simulate = free[4] })
                    .WithKeys(Feature.Scroll, [free[5]]).WithKeys(Feature.Record, [free[6]]).WithKeys(Feature.Trick, [free[7]])
                    .WithKeys(Feature.LinkDownload, [free[8]]);
                error = session.TryKeys(probe);
            }
        }
        if (error != null) Console.WriteLine("SKIP hotkeys already in use: " + error);
        else Expect(session.QuickKeysRegistered && session.HasKey('O') && !session.HasKey('V') &&
            probe.Global().Count() == 8 && probe.Global().All(item => session.HasKey(item.Id)),
            "complete map including scrolling, recording and link download restored");
        if (error == null)
        {
            var shuffle = probe.Registrations().Single(item => item.Action == Feature.Trick);
            int message = (KeyInterop.VirtualKeyFromKey(shuffle.Hotkey.Key) << 16) | (int)shuffle.Hotkey.Modifiers;
            Expect(session.MatchesShortcut(shuffle.Id, message) && !session.MatchesShortcut(shuffle.Id, message ^ 4) &&
                !session.MatchesShortcut(shuffle.Id, message ^ (1 << 16)) && !session.MatchesShortcut(-1, message),
                "registered shortcuts reject stale keys, wrong modifiers and unknown ids without dispatch");
        }
        session.Dispose();
        Expect(!session.HasTray, "tray removed");
        if (error == null)
        {
            foreach (var (id, key) in probe.Global())
            {
                Expect(key.Register(testWindow, 78), "released hotkey " + key);
                Native.UnregisterHotKey(testWindow, 78);
            }
        }
    }

    internal static void WpfFixture()
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        var app = new Application();
        var field = new TextBox();
        var window = new Window { Title = "左助 · WPF 跨进程验证", Width = 270, Height = 85, ShowInTaskbar=false, Content = field };
        window.ContentRendered += async (_, _) =>
        {
            window.Activate();
            field.Focus();
            Console.WriteLine((long)window.Handle());
            using var reader = new StreamReader(Console.OpenStandardInput());
            if (await Task.Run(reader.ReadLine) != "focus") { window.Close(); return; }
            window.Activate();
            field.Focus();
            await window.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Console.WriteLine(window.IsActive && field.IsKeyboardFocused && ReturnToDriver() ? "focused" : "inactive");
            if (await Task.Run(reader.ReadLine) == "read") Console.WriteLine(field.Text);
            window.Close();
        };
        app.Run(window);
    }
}
