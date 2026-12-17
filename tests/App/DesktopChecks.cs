using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luobi;

internal static partial class Checks
{
    private static string? snapshots;
    private static void Save(Desk panel, string name)
    {
        panel.UpdateLayout();
        Expect(panel.ActualHeight > 180 && panel.ActualHeight < 790 && panel.Editor.ActualHeight >= 32,
            "layout " + name + " height=" + panel.ActualHeight);
        if (snapshots == null) return;
        var bitmap = new RenderTargetBitmap((int)panel.ActualWidth, (int)panel.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(snapshots, name + ".png"));
        encoder.Save(stream);
    }

    private static byte[] Sample()
    {
        using var bitmap = new Bitmap(720, 105);
        using var gfx = Graphics.FromImage(bitmap);
        using var font = new Font("Segoe UI", 32, System.Drawing.FontStyle.Regular);
        gfx.Clear(Color.White);
        gfx.DrawString("DaVinci Resolve Studio", font, Brushes.Black, 18, 16);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    internal static async Task Run(Desk panel, string[] args)
    {
        if (args.Contains("--interaction-bench"))
        {
            InteractionBench(panel);
            return;
        }
        if (args.Contains("--snapshots"))
        {
            snapshots = Directory.CreateTempSubdirectory("Luobi-layout-").FullName;
            Console.WriteLine("Layout path: " + snapshots);
        }
        if (args.Contains("--tray-only"))
        {
            InstanceChecks();
            TrayRecoveryChecks();
            ShellIconChecks();
            ConcurrentSettingsChecks();
            CheckDailyKeyStats();
            await CheckHandover(panel);
            Console.WriteLine($"Tray self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--shortcuts-only"))
        {
            ShortcutEditorChecks();
            CheckShortcutMulti();
            Console.WriteLine($"Shortcut self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--tiles-only"))
        {
            await CheckOcrTiles(panel);
            await CheckOcrSizing(panel);
            Console.WriteLine($"OCR tile self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--avatar-only"))
        {
            CheckDailyKeyStats();
            CheckAvatarPortrait();
            await CheckAvatarWindow();
            await CheckLeftyMotion();
            await CheckLeftyPack();
            Console.WriteLine($"Avatar self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--home-only"))
        {
            panel.Show();
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            await CheckFavorites(panel);
            MoreOrderChecks();
            await CheckMenuDrag(panel);
            await SizingChecks(panel);
            Console.WriteLine($"Home self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--record-only"))
        {
            RecorderChecks.Run();
            await CheckFfmpegPackage();
            await CheckNativeMp4();
            Console.WriteLine($"Recording self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--components-only"))
        {
            TrayRecoveryChecks();
            await FeaturePackageChecks();
            await CheckFfmpegPackage();
            CheckComponentPrompts();
            await VoiceStoreChecks();
            CheckVoiceSettings();
            await ReleaseChecks();
            await UpdateWindowChecks();
            Console.WriteLine($"Component self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--quick-only"))
        {
            await QuickChecks();
            Console.WriteLine($"Quick self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--typing-only"))
        {
            await ConcurrentToolChecks();
            await TypingChecks(panel);
            Console.WriteLine($"Typing self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--capture-ui-only"))
        {
            SnipMarkupChecks();
            await CheckMarkupOutput();
            await CheckThanksAnimation(panel);
            await CaptureToolbarChecks(Forms.Screen.PrimaryScreen!.Bounds);
            panel.Show();
            await CapturePinChecks(panel);
            Console.WriteLine($"Capture UI self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--scroll-only"))
        {
            CheckCaptureFrame();
            CheckFrozenDesktop();
            await ScrollCaptureChecks.Run();
            await ScrollControllerChecks.Run();
            panel.Show();
            await ScrollReturnChecks(panel);
            if (args.Contains("--capture-fixture")) await ScrollingPixelsFixture(panel);
            panel.Hide();
            Console.WriteLine($"Scroll self-test passed {count} integration checks and the stitching suite.");
            return;
        }
        if (args.Contains("--tour-only"))
        {
            await TourChecks();
            Console.WriteLine($"Tour self-test passed {count} checks.");
            return;
        }
        if (args.Contains("--files-only"))
        {
            await CheckFileSearch(panel);
            Console.WriteLine($"File search self-test passed {count} checks.");
            return;
        }
        await ConcurrentToolChecks();
        CheckDailyKeyStats();
        CheckAvatarPortrait();
        await CheckAvatarWindow();
        await CheckLeftyMotion();
        await CheckLeftyPack();
        await CheckOcrTiles(panel);
        await CheckOcrSizing(panel);
        Basics();
#if LEFTY_LITE
        LiteTranslationChecks();
#else
        Expect(Features.TranslationAvailable && Features.Available(Feature.Translate),
            "the full build enables local translation");
        // Keep the two real model loads independent of foreground handoff to
        // the external delivery fixtures. Each suite owns its editor lifetime.
        var translation = new Desk();
        try { await TranslationSessionChecks(translation); }
        finally { translation.CleanUp(); translation.Close(); }
#endif
        // Exercise cross-process focus before bringing up any modal editors.
        var driver = new Desk();
        try
        {
            driver.Show();
            driver.Editor.Text = "我推荐这个。";
            await driver.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            await VerifyDelivery(driver);
            await TypingChecks(driver);
            await WpfReceiverChecks(driver);
        }
        finally { driver.CleanUp(); driver.Close(); }
        await CheckFileSearch(panel);
        RestoredWindowChecks();
        InstanceChecks();
        ShellIconChecks();
        ConcurrentSettingsChecks();
        TrayRecoveryChecks();
        await ReleaseChecks();
        await UpdateWindowChecks();
        await LaunchInterruptionChecks();
        VoiceInputChecks();
        await VoiceStoreChecks();
        await TourChecks();
        SketchChecks();
        SilhouetteChecks();
        await StudioChecks();
        await QuickChecks();
#if !LEFTY_LITE
        await TranslationPreviewChecks();
#endif
        CheckVoiceSettings();
        DictationChecks();
        ShortcutEditorChecks();
        CheckShortcutMulti();
        ConfirmationChecks();
        MenuChecks();
        PreferenceChecks();
        FeatureChecks();
        await MinerUChecks();
        await FeaturePackageChecks();
        CheckComponentPrompts();
        await CheckFfmpegPackage();
        if (args.Contains("--capture-fixture"))
        {
            await CaptureFixture();
            await LayeredCaptureFixture();
            await ScrollingPixelsFixture(panel);
        }
        Expect(Snip.Normalize(new System.Windows.Point(25,60), new System.Windows.Point(-240,5),
            new Rectangle(-120, 0, 520, 400)) == new Rectangle(-120, 5, 145, 55), "reverse snip and negative monitor coordinates");
        Expect(Snip.Normalize(default, new System.Windows.Point(3,4), new Rectangle(0,0,500,500)) == null, "cancel tiny region");
        try
        {
            panel.Show();
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Save(panel, "start");
            await CaptureReturnChecks(panel);
            await TypingEntryChecks(panel);
            await SizingChecks(panel);
            await CheckFavorites(panel);
            MoreOrderChecks();
            await CheckMenuDrag(panel);
            MinerUWindowChecks(panel);
            await ClayChecks(panel);
            DeskDictationChecks(panel);
            await CapturePinChecks(panel);
            SnipMarkupChecks();
            await CheckMarkupOutput();
            await CaptureEditorChecks(panel);
            CheckCaptureFrame();
            CheckFrozenDesktop();
            await ScrollCaptureChecks.Run();
            await ScrollControllerChecks.Run();
            RecorderChecks.Run();
            await CheckNativeMp4();
            await AppearanceChecks(panel);
            panel.DispatchShortcut('L');
            Expect(!panel.IsVisible, "shortcut hides active panel");
            panel.DispatchShortcut('L');
            Expect(panel.IsVisible, "shortcut resumes hidden panel");
            panel.Insert("明天下午三点见");
            string? sent = null;
            panel.Editor.Select(4,2);
            panel.SearchDraft(url => sent = url);
            Expect(sent == Draft.SearchUrl("三点"), "selected text only in search request");
            panel.SearchDraft(_ => throw new InvalidOperationException());
            Expect(panel.Status.Text.Contains("无法打开") && panel.Editor.Text == "明天下午三点见", "failed browser preserves draft");
            panel.Editor.CaretIndex = 3;
            panel.Fold();
            panel.Reveal();
            Expect(panel.Editor.CaretIndex == 3 && panel.Editor.Text == "明天下午三点见", "resume exact draft position");
            panel.Editor.CaretIndex = panel.Editor.Text.Length;
            Expect(!panel.HandleKey(System.Windows.Input.Key.E, System.Windows.Input.ModifierKeys.Control) &&
                !panel.Drawer.IsVisible && !panel.Revise.IsVisible, "revision command and shortcut are retired");
            panel.Editor.Text = "我推荐这个。";
            panel.Editor.Select(3,2);
            string? copiedText = null;
            await panel.ReadCapture(CapturePin.Decode(Sample()), (_, _, _) => Task.FromResult("OCR fixture"),
                value => copiedText = value);
            Expect(copiedText == "OCR fixture", "explicit capture text output copies the recognized result");
            copiedText = null;
            var textReady = new TaskCompletionSource<string>();
            System.Threading.CancellationToken canceled = default;
            var pending = panel.ReadCapture(CapturePin.Decode(Sample()), (_, _, token) =>
            {
                canceled = token;
                return textReady.Task;
            }, value => copiedText = value);
            Expect(panel.CaptureActions.IsVisible && !panel.CopyFull.IsEnabled,
                "image actions are ready before OCR");
            System.Windows.Media.Imaging.BitmapSource? captured = null;
            panel.CopyCapture(image => captured = image);
            Expect(captured?.PixelWidth == 720, "copy pixels without waiting for recognition");
            panel.Fold();
            Expect(canceled.IsCancellationRequested, "hiding the drawer cancels pending OCR tiles");
            textReady.SetResult("Old selection");
            await pending;
            Expect(copiedText == null, "cancelled capture never copies late OCR results");
            Expect(!panel.IsVisible && !panel.Query.IsVisible && !panel.CaptureActions.IsVisible, "cancel OCR on hide");
            panel.Reveal();
            pending = panel.ReadPng(Sample());
            panel.Editor.CaretIndex = 0;
            await pending;
            Expect(!panel.Query.IsVisible, "cancel OCR on caret motion");
            panel.Editor.Select(3,2);
            await panel.ReadPng(Sample());
            panel.Query.Text = "dav";
            Save(panel, "words");
            var button = panel.Results.Children.OfType<Button>().First(b =>
                ((TextBlock)b.Content).Text.Contains("Resolve",StringComparison.OrdinalIgnoreCase));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Editor.Text.StartsWith("我推荐") && panel.Editor.Text.Contains("Resolve") && panel.Editor.Text.EndsWith("。"), "real OCR + insert at selected range");
            panel.Editor.Undo();
            Expect(panel.Editor.Text == "我推荐这个。", "undo screen insertion");
            panel.ShowWords("重庆国际博览中心\n重庆市");
            panel.Query.Text = "cq";
            Expect(panel.Results.Children.OfType<Button>().Count() == 2, "pinyin initials");
            panel.ShowWords(string.Concat(Enumerable.Repeat("Lefty sample\n重庆市\n", 256)));
            panel.Query.Text = "cq";
            var stale = panel.FilterCompleted;
            panel.Query.Text = "Lefty";
            await Task.WhenAll(stale,panel.FilterCompleted).WaitAsync(TimeSpan.FromSeconds(5));
            Expect(panel.Results.Children.OfType<Button>().Any() && panel.Results.Children.OfType<Button>()
                .All(b => ((TextBlock)b.Content).Text.Contains("Lefty")), "only the latest long OCR filter renders");
            panel.Query.Text = "cq";
            panel.ShowWords("new result");
            await panel.FilterCompleted.WaitAsync(TimeSpan.FromSeconds(5));
            Expect(panel.Results.Children.Count == 1 && panel.Results.Children[0] is OcrTiles,
                "late search results cannot overwrite a new capture");
            panel.ShowWords("重庆国际博览中心\n重庆市");
            panel.Query.Text = "cq";
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Save(panel,"compact-menu");
            panel.Fold();
            panel.Reveal();
            panel.Editor.Text = string.Concat(Enumerable.Repeat("明天下午三点在门口集合。\r\n", 40));
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            panel.UpdateLayout();
            panel.MaxHeight = 560;
            panel.ConstrainLayout(560);
            Save(panel, "compact");
            panel.More.ContextMenu!.IsOpen = false;
            Expect(panel.ActualHeight <= 560, "compact working area");
            panel.MaxHeight = double.PositiveInfinity;
            panel.Editor.Text = "我推荐这个。";
            Expect(!panel.Pick.IsVisible && !panel.Write.IsVisible && !panel.BindingRow.IsVisible &&
                !panel.HandleKey(System.Windows.Input.Key.D, System.Windows.Input.ModifierKeys.Control),
                "the old pick and insert flow is absent");
            await MoreChecks(panel);
        }
        finally { panel.CleanUp(); panel.Close(); }
#if LEFTY_LITE
        CheckLiteDependencies();
#endif
        Console.WriteLine($"Lefty self-test passed {count} checks.");
    }

    // Explicit QA only. Read the client area of the synthetic reference window,
    // never the desktop as a whole. Do not write the image or recognized text.
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(System.Drawing.Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static void VerifyFixture(Process child, nint window)
    {
        Native.GetWindowThreadProcessId(window, out uint pid);
        if (window == 0 || pid != child.Id || child.HasExited)
            throw new InvalidOperationException("Unexpected fixture process.");
    }

    private static async Task PrepareFixture(Process child, nint window)
    {
        VerifyFixture(child, window);
        if (Native.GetForegroundWindow() == window || AllowSetForegroundWindow(child.Id)) return;
        // Match the Delivery fixture: on the driver's STA, finish the focus
        // operation before sending the next request. A timed-out worker could
        // otherwise steal focus after the receiver has acknowledged a field.
        Application.Current.Dispatcher.VerifyAccess();
        var fixture = System.Windows.Automation.AutomationElement.FromHandle(window);
        if (fixture.Current.ProcessId != child.Id || fixture.Current.NativeWindowHandle != window)
            throw new InvalidOperationException("Unexpected fixture window.");
        VerifyFixture(child, window);
        fixture.SetFocus();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        VerifyFixture(child, window);
    }

    private static async Task FocusReceiver(Process child, nint window, string field, string description)
    {
        await PrepareFixture(child, window);
        child.StandardInput.WriteLine(field);
        var reply = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
        VerifyFixture(child, window);
        if (reply != field)
            throw new InvalidOperationException(description + " (" + (reply switch
            {
                "inactive" => "receiver not foreground",
                "unfocused" => "wrong receiver control",
                "ungranted" => "driver foreground grant denied",
                _ => "unexpected receiver reply"
            }) + ")");
        // WinForms can report Focused before UI Automation publishes the new
        // control. Wait only inside the verified test receiver's own tree.
        var expected = field == "button" ? ControlType.Button : ControlType.Edit;
        var focused = new AndCondition(
            field == "rich" ? new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit)) :
                new PropertyCondition(AutomationElement.ControlTypeProperty, expected),
            new PropertyCondition(AutomationElement.HasKeyboardFocusProperty, true));
        var receiver = AutomationElement.FromHandle(window);
        for (int i = 0; i < 40 && Native.GetForegroundWindow() == window; i++)
        {
            if (receiver.FindFirst(TreeScope.Descendants, focused) != null)
            {
                Expect(Native.GetForegroundWindow() == window, description);
                return;
            }
            await Task.Delay(25);
        }
        throw new InvalidOperationException(description + " (fixture focus not confirmed by UI Automation)");
    }

    private static async Task CaptureFixture()
    {
        using var data = new MemoryStream(Sample());
        using var bitmap = new Bitmap(data);
        using var source = new Forms.Form
        {
            Text = "左助取词验证", StartPosition = Forms.FormStartPosition.CenterScreen,
            ClientSize = bitmap.Size, FormBorderStyle = Forms.FormBorderStyle.None,
            ShowInTaskbar = false, TopMost = true, BackgroundImageLayout = Forms.ImageLayout.None,
            BackgroundImage = bitmap, BackColor = Color.White
        };
        source.Show();
        source.Refresh();
        await Task.Delay(230);
        Rectangle region = source.RectangleToScreen(source.ClientRectangle);
        for (int y = region.Top; y < region.Bottom; y += 8)
            for (int x = region.Left; x < region.Right; x += 8)
                if (WindowFromPoint(new System.Drawing.Point(x,y)) != source.Handle)
                    throw new InvalidOperationException("Synthetic capture blocked by another window.");
        var image = Snip.Read(region);
        source.Hide();
        string words = await Snip.RecognizeAsync(image, false);
        Expect(words.Contains("Resolve", StringComparison.OrdinalIgnoreCase), "physical fixture pixels to OCR");
    }

    internal static Process StartFixture(string mode) =>
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, mode)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            Environment = { ["LEFTY_TEST_CALLER"] = Environment.ProcessId.ToString() }
        })!;

    // A synthetic receiver has no user click to transfer foreground rights
    // back to the test driver. Only the paired test executable may receive them.
    private static bool ReturnToDriver()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("LEFTY_TEST_CALLER"),out int pid) || pid <= 0)
            return false;
        using var driver = Process.GetProcessById(pid);
        return string.Equals(driver.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)
            && AllowSetForegroundWindow(pid);
    }

    private static async Task VerifyDelivery(Desk panel)
    {
        using var child = StartFixture("--test-receiver");
        async Task<string?> Receive(int seconds = 10) => await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(seconds));
        try
        {
            string? ready = await Receive(30);
            Expect(long.TryParse(ready, out long handle) && handle != 0, "independent receiver");
            // Never inspect a personal window if a user switches focus.
            Native.GetWindowThreadProcessId((nint)handle, out uint pid);
            Expect(pid == child.Id, "verified delivery test process");
            await FocusReceiver(child, (nint)handle, "edit", "independent text focus");
            panel.Reveal();
            panel.DispatchShortcut('V');
            Expect(!panel.HandleKey(System.Windows.Input.Key.D, System.Windows.Input.ModifierKeys.Control) &&
                !panel.Write.IsVisible && !panel.BindingRow.IsVisible, "legacy delivery shortcuts are inert");
            child.StandardInput.WriteLine("read");
            Expect(await Receive() == "甲乙" && panel.Editor.Text == "我推荐这个。", "retired delivery never changes either text");
        }
        finally
        {
            if (!child.HasExited)
            {
                child.StandardInput.Close();
                if (!child.WaitForExit(2000)) child.Kill();
            }
        }
    }

    private sealed class ReceiverForm : Forms.Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    internal static void ReceiveFixture()
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        using var window = new ReceiverForm { Text = "左助 · 自测接收窗口", Width=310, Height=100, ShowInTaskbar=false };
        // Keep composition out of the synthetic Unicode receiver only.
        window.ImeMode = Forms.ImeMode.Disable;
        using var box = new Forms.TextBox { Text = "甲乙", Dock=Forms.DockStyle.Fill, Multiline=true };
        using var rich = new Forms.RichTextBox { Text = "甲替换乙", Dock=Forms.DockStyle.Fill, Visible=false };
        window.Controls.Add(rich);
        int returns = 0;
        box.KeyDown += (_, e) => { if (e.KeyCode == Forms.Keys.Enter) returns++; };
        rich.KeyDown += (_, e) => { if (e.KeyCode == Forms.Keys.Enter) returns++; };
        window.Controls.Add(box);
        using var button = new Forms.Button { Text = "测试参考资料", Dock = Forms.DockStyle.Bottom };
        window.Controls.Add(button);
        window.ActiveControl = button;
        window.Shown += async (_,_) =>
        {
            // Publish the handle before requesting foreground access. The driver
            // verifies this process and grants activation before sending a command.
            Console.WriteLine((long)window.Handle);
            using var input = new StreamReader(Console.OpenStandardInput());
            while (await Task.Run(input.ReadLine) is string action)
            {
                if (action == "read") { Console.WriteLine(box.Text); break; }
                if (action == "check-lines")
                {
                    var text = rich.Visible ? rich.Text.ReplaceLineEndings("\r\n") : box.Text;
                    Console.WriteLine($"{returns}:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
                    continue;
                }
                window.Activate();
                rich.Visible = action == "rich";
                box.Visible = !rich.Visible;
                if (action == "button") button.Focus();
                else if (action == "rich") { rich.Focus(); rich.Select(1,2); }
                else
                {
                    box.MaxLength = action == "limited" ? 5 : 32767;
                    if (action == "limited") box.Multiline = true;
                    if (action == "single") box.Multiline = false;
                    if (action is "lines" or "reset")
                    {
                        box.Multiline = true;
                        box.Text = action == "lines" ? "甲替换乙" : "甲乙";
                    }
                    if (action == "password") { box.Multiline = false; box.PasswordChar = '*'; }
                    box.ReadOnly = action == "readonly";
                    box.Focus();
                    box.Select(1,action == "lines" ? 2 : 0);
                }
                // Activation and the cross-queue focus notification need not
                // complete before Activate returns. Only wait on our fixture.
                Forms.Control requested = action == "button" ? button : action == "rich" ? rich : box;
                var until = Environment.TickCount64 + 1000;
                while (Environment.TickCount64 < until &&
                    (Native.GetForegroundWindow() != window.Handle || !requested.Focused))
                {
                    await Task.Delay(16);
                    if (Native.GetForegroundWindow() == window.Handle && !requested.Focused) requested.Focus();
                }
                Console.WriteLine(Native.GetForegroundWindow() != window.Handle ? "inactive" :
                    !requested.Focused ? "unfocused" : !ReturnToDriver() ? "ungranted" : action);
            }
            window.Close();
        };
        Forms.Application.Run(window);
    }
}
