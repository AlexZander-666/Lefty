using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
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
        Expect(panel.ActualHeight > 220 && panel.ActualHeight < 790, "layout " + name + " height=" + panel.ActualHeight);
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
        if (args.Contains("--snapshots"))
        {
            snapshots = Directory.CreateTempSubdirectory("Luobi-layout-").FullName;
            Console.WriteLine("Layout path: " + snapshots);
        }
        Basics();
        await ReleaseChecks();
        await UpdateWindowChecks();
        await LaunchInterruptionChecks();
        await VoiceStoreChecks();
        await TourChecks();
        SketchChecks();
        SilhouetteChecks();
        await StudioChecks();
        await QuickChecks();
        CheckVoiceSettings();
        DictationChecks();
        ShortcutEditorChecks();
        ConfirmationChecks();
        MenuChecks();
        PreferenceChecks();
        if (args.Contains("--capture-fixture")) await CaptureFixture();
        Expect(Snip.Normalize(new System.Windows.Point(25,60), new System.Windows.Point(-240,5),
            new Rectangle(-120, 0, 520, 400)) == new Rectangle(-120, 5, 145, 55), "reverse snip and negative monitor coordinates");
        Expect(Snip.Normalize(default, new System.Windows.Point(3,4), new Rectangle(0,0,500,500)) == null, "cancel tiny region");
        try
        {
            panel.Show();
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Save(panel, "start");
            DeskDictationChecks(panel);
            CapturePinChecks(panel);
            await CaptureEditorChecks(panel);
            ScrollCaptureChecks.Run();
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
            panel.ShowTools();
            panel.New.Text = "四点";
            Save(panel, "edit");
            Expect(panel.Results.Children.Count == 1 && panel.Editor.Text.Contains("三点"), "preview only");
            ((Button)panel.Results.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Editor.Text == "明天下午四点见" && panel.Editor.CaretIndex == 7, "apply and preserve end");
            panel.Editor.Undo();
            Expect(panel.Editor.Text == "明天下午三点见", "one-step undo");
            panel.Editor.SelectAll();
            panel.Insert("三点到四点或三点");
            panel.ShowTools();
            panel.New.Text = "五点";
            Expect(panel.Results.Children.Count == 3, "ambiguous corrections not applied");
            var stale = (Button)panel.Results.Children[0];
            panel.New.Text = "六点";
            stale.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Editor.Text == "三点到四点或三点", "drop outdated suggestion");
            stale = (Button)panel.Results.Children[0];
            panel.Editor.Text = "新稿";
            stale.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Editor.Text == "新稿", "ignore stale preview");
            panel.Editor.Text = "我推荐这个。";
            panel.Editor.Select(3,2);
            var textReady = new TaskCompletionSource<string>();
            System.Threading.CancellationToken canceled = default;
            var pending = panel.ReadCapture(CapturePin.Decode(Sample()), (_, _, token) =>
            {
                canceled = token;
                return textReady.Task;
            });
            Expect(panel.CaptureActions.IsVisible && !panel.CopyFull.IsEnabled,
                "image actions are ready before OCR");
            System.Windows.Media.Imaging.BitmapSource? captured = null;
            panel.CopyCapture(image => captured = image);
            Expect(captured?.PixelWidth == 720, "copy pixels without waiting for recognition");
            panel.Fold();
            Expect(canceled.IsCancellationRequested, "hiding the drawer cancels pending OCR tiles");
            textReady.SetResult("Old selection");
            await pending;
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
            panel.ShowHelp();
            Save(panel,"guide");
            panel.Fold();
            panel.Reveal();
            Expect((string)panel.DragPayload().GetData(DataFormats.UnicodeText) == panel.Editor.Text, "drag text matches draft");
            panel.Editor.Text = string.Concat(Enumerable.Repeat("明天下午三点在门口集合。\r\n", 40));
            panel.ShowTools();
            panel.New.Text = "五点";
            panel.UpdateLayout();
            panel.MaxHeight = 560;
            panel.ConstrainLayout(560);
            Save(panel, "compact");
            Expect(panel.ActualHeight <= 560, "compact working area");
            panel.MaxHeight = double.PositiveInfinity;
            panel.Editor.Text = "我推荐这个。";
            panel.StartPick();
            Expect(!panel.Deliver() && panel.Editor.Text == "我推荐这个。", "no target cannot write");
            panel.DispatchShortcut('L');
            Expect(panel.Status.Text.Contains("取消选择"), "cancel pending target with shortcut");
            await VerifyDelivery(panel);
            await TypingChecks(panel);
            await MoreChecks(panel);
        }
        finally { panel.CleanUp(); panel.Close(); }
        Console.WriteLine($"ZBW self-test passed {count} checks.");
    }

    // Explicit QA only. Read the client area of the synthetic reference window,
    // never the desktop as a whole. Do not write the image or recognized text.
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(System.Drawing.Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static async Task CaptureFixture()
    {
        using var data = new MemoryStream(Sample());
        using var bitmap = new Bitmap(data);
        using var source = new Forms.Form
        {
            Text = "纸波纹取词验证", StartPosition = Forms.FormStartPosition.CenterScreen,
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
            Environment = { ["ZBW_TEST_CALLER"] = Environment.ProcessId.ToString() }
        })!;

    // A synthetic receiver has no user click to transfer foreground rights
    // back to the test driver. Only the paired test executable may receive them.
    private static bool ReturnToDriver()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("ZBW_TEST_CALLER"),out int pid) || pid <= 0)
            return false;
        using var driver = Process.GetProcessById(pid);
        return string.Equals(driver.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)
            && AllowSetForegroundWindow(pid);
    }

    private static async Task VerifyDelivery(Desk panel)
    {
        using var child = StartFixture("--test-receiver");
        async Task<string?> Receive() => await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            string? ready = await Receive();
            Expect(long.TryParse(ready, out long handle) && handle != 0, "independent receiver");
            // Never inspect a personal window if a user switches focus.
            Native.GetWindowThreadProcessId((nint)handle, out uint pid);
            Expect(pid == child.Id, "verified delivery test process");
            AllowSetForegroundWindow(child.Id);
            child.StandardInput.WriteLine("edit");
            Expect(await Receive() == "edit", "receiver activated its own field");
            if (Native.GetForegroundWindow() != (nint)handle)
                throw new InvalidOperationException("Test receiver did not gain focus.");
            panel.FollowClick(null, null);
            child.StandardInput.WriteLine("button");
            Expect(await Receive() == "button", "reference window ready");
            Expect(await panel.ResumeAfterClick((nint)handle), "keyboard returns to draft after reading");
            AllowSetForegroundWindow(child.Id);
            child.StandardInput.WriteLine("edit");
            Expect(await Receive() == "edit", "independent text focus");
            Expect(!await panel.ResumeAfterClick((nint)handle) && Native.GetForegroundWindow() == (nint)handle, "never refocus from edit");
            Expect(panel.Bind(true, (nint)handle), "capture fixture: " + panel.Status.Text);
            panel.Reveal();
            Save(panel,"bound");
            Expect(panel.HandleKey(System.Windows.Input.Key.D, System.Windows.Input.ModifierKeys.Control, repeat: true)
                && panel.Write.IsVisible && panel.Write.IsEnabled, "holding Ctrl+D never consumes a binding");
            Expect(panel.HandleKey(System.Windows.Input.Key.D, System.Windows.Input.ModifierKeys.Control),
                "Ctrl+D confirms writing to the selected test receiver");
            child.StandardInput.WriteLine("read");
            var actual = await Receive();
            Expect(actual == "甲我推荐这个。乙", $"actual cross-process text (length {actual?.Length}, draft {panel.Editor.Text.Length})");
            Expect(!panel.Deliver() && panel.Editor.Text == "我推荐这个。", "one binding per write");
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

    internal static void ReceiveFixture()
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        using var window = new Forms.Form { Text = "纸波纹 · 自测接收窗口", Width=310, Height=100, ShowInTaskbar=false };
        using var box = new Forms.TextBox { Text = "甲乙", Dock=Forms.DockStyle.Fill, Multiline=true };
        window.Controls.Add(box);
        using var button = new Forms.Button { Text = "测试参考资料", Dock = Forms.DockStyle.Bottom };
        window.Controls.Add(button);
        window.Shown += async (_,_) =>
        {
            window.Activate();
            box.Focus();
            box.Select(1,0);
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
                bool ready = Native.GetForegroundWindow() == window.Handle &&
                    (action == "button" ? button.Focused : box.Focused) && ReturnToDriver();
                Console.WriteLine(ready ? action : "inactive");
            }
            window.Close();
        };
        Forms.Application.Run(window);
    }
}
