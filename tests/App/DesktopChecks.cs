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

    private static void CheckDragText(Desk panel)
    {
        var before = panel.Editor.Text;
        const string body = "  开头缩进\r\n第二行\r\n";
        panel.Editor.Text = "\r\n \t\r\n" + body;
        Expect((string)panel.DragPayload().GetData(DataFormats.UnicodeText) == body &&
            panel.Editor.Text == "\r\n \t\r\n" + body, "drag omits leading blank lines only and leaves the draft intact");
        panel.Editor.Text = before;
    }

    internal static async Task Run(Desk panel, string[] args)
    {
        if (args.Contains("--snapshots"))
        {
            snapshots = Directory.CreateTempSubdirectory("Luobi-layout-").FullName;
            Console.WriteLine("Layout path: " + snapshots);
        }
        if (args.Contains("--scroll-only"))
        {
            await ScrollCaptureChecks.Run();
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
        await CheckUninstallService();
        CheckUninstallFolders();
        CheckUninstallRegistry();
        await UninstallWindowChecks();
        if (args.Contains("--uninstall-only"))
        {
            Console.WriteLine($"Uninstall self-test passed {count} checks.");
            return;
        }
        Basics();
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
        // Check both editors while the foreground fixtures are still isolated from modal windows.
        await TranslationSessionChecks();
        await CheckFileSearch(panel);
        RestoredWindowChecks();
        await ReleaseChecks();
        await UpdateWindowChecks();
        await LaunchInterruptionChecks();
        await VoiceStoreChecks();
        await TourChecks();
        SketchChecks();
        SilhouetteChecks();
        await StudioChecks();
        await QuickChecks();
        await TranslationPreviewChecks();
        CheckVoiceSettings();
        DictationChecks();
        ShortcutEditorChecks();
        ConfirmationChecks();
        MenuChecks();
        PreferenceChecks();
        FeatureChecks();
        await MinerUChecks();
        await FeaturePackageChecks();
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
            CheckDragText(panel);
            await CaptureReturnChecks(panel);
            await TypingEntryChecks(panel);
            await SizingChecks(panel);
            await CheckFavorites(panel);
            MinerUWindowChecks(panel);
            await ClayChecks(panel);
            DeskDictationChecks(panel);
            await CapturePinChecks(panel);
            await CaptureEditorChecks(panel);
            await ScrollCaptureChecks.Run();
            RecorderChecks.Run();
            await AppearanceChecks(panel);
            panel.DispatchShortcut('L');
            Expect(!panel.IsVisible, "shortcut hides active panel");
            panel.DispatchShortcut('L');
            Expect(panel.IsVisible, "shortcut resumes hidden panel");
            panel.Insert("明天下午三点见");
            string? sent = null;
            panel.CopyDraft(v => sent = v);
            Expect(sent == "明天下午三点见", "copy command forwards whole draft to isolated sink");
            panel.CopyDraft(_ => throw new InvalidOperationException());
            Expect(panel.Status.Text.Contains("剪贴板") && panel.Editor.Text == sent, "busy clipboard preserves draft");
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
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Save(panel,"compact-menu");
            panel.Fold();
            panel.Reveal();
            Expect((string)panel.DragPayload().GetData(DataFormats.UnicodeText) == panel.Editor.Text, "drag text matches draft");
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
            await FocusReceiver(child, (nint)handle, "edit", "receiver activated its own field");
            panel.FollowClick(null, null);
            await FocusReceiver(child, (nint)handle, "button", "reference window ready");
            Expect(await panel.ResumeAfterClick((nint)handle), "keyboard returns to draft after reading");
            await FocusReceiver(child, (nint)handle, "edit", "independent text focus");
            Expect(!await panel.ResumeAfterClick((nint)handle) && Native.GetForegroundWindow() == (nint)handle, "never refocus from edit");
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
        using var box = new Forms.TextBox { Text = "甲乙", Dock=Forms.DockStyle.Fill, Multiline=true };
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
                window.Activate();
                if (action == "button") button.Focus();
                else
                {
                    if (action == "password") { box.Multiline = false; box.PasswordChar = '*'; }
                    box.ReadOnly = action == "readonly";
                    box.Focus();
                    box.Select(1,0);
                }
                // Activation and the cross-queue focus notification need not
                // complete before Activate returns. Only wait on our fixture.
                Forms.Control requested = action == "button" ? button : box;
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
