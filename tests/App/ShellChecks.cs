using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    internal static async Task Startup(DesktopSession session)
    {
        session.Start();
        session.ShowEntry();
        await Task.Delay(1500);
        using var current = Process.GetCurrentProcess();
        Expect(!session.WorkbenchLoaded && session.HasTray && Application.Current.MainWindow is Quick { IsVisible: true },
            "only quick note and tray are needed at startup");
        Console.WriteLine($"Keys: {session.Map.Entry}, {session.Map.Recent}, {session.Map.Desk}, {session.Map.Scan}");
        Console.WriteLine($"Quick working set {current.WorkingSet64} bytes, private {current.PrivateMemorySize64} bytes");
        var quick = (Quick)Application.Current.MainWindow;
        quick.Entry.Text = "Quick launch";
        quick.HandleKey(System.Windows.Input.Key.S, System.Windows.Input.ModifierKeys.Control);
        Expect(!quick.IsVisible && quick.Count == 1, "save hides startup panel");
        session.ShowRecent();
        await Task.Delay(150);
        Expect(!session.WorkbenchLoaded && quick.Recent.IsVisible, "history does not load workbench");
        quick.Hide();
        await Task.Delay(1500);
        current.Refresh();
        Console.WriteLine($"Hidden working set {current.WorkingSet64} bytes, private {current.PrivateMemorySize64} bytes");
        session.ShowDesk();
        await Task.Delay(250);
        Expect(session.WorkbenchLoaded && !quick.IsVisible, "open workbench on demand");
        session.ShowEntry();
        await Task.Delay(200);
        Expect(quick.IsVisible && quick.Count == 1 && quick.Entry.IsKeyboardFocused,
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
        session.Dispose();
    }

    private static async Task MoreChecks(Desk panel)
    {
        var bounds = new System.Drawing.Rectangle(35,45,450,180);
        var glass = new Snip(bounds) { Opacity = 0, ShowActivated = false };
        glass.Show();
        await Task.Delay(60);
        var ok = Native.GetWindowRect(glass.Handle(), out var actual);
        glass.Close();
        Expect(ok && actual.Left == bounds.Left && actual.Top == bounds.Top &&
            actual.Right == bounds.Right && actual.Bottom == bounds.Bottom, "selection overlay covers requested pixel bounds");

        using (var receiver = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--test-wpf")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8
        })!)
        {
            try
            {
                var line = await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8));
                Expect(long.TryParse(line, out var handle) && handle != 0, "independent WPF fixture");
                Native.GetWindowThreadProcessId((nint)handle, out uint pid);
                Expect(pid == receiver.Id, "verified WPF test process");
                AllowSetForegroundWindow(receiver.Id);
                receiver.StandardInput.WriteLine("focus");
                Expect(await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4)) == "focused" &&
                    Native.GetForegroundWindow() == (nint)handle, "WPF fixture confirms editor focus");
                Expect(panel.Bind(true, (nint)handle), "bind WPF: " + panel.Status.Text);
                panel.Reveal();
                await Task.Delay(80);
                Expect(panel.Deliver(), "foreground WPF write: " + panel.Status.Text);
                receiver.StandardInput.WriteLine("read");
                Expect(await receiver.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4)) == panel.Editor.Text,
                    "verified WPF text");
            }
            finally
            {
                if (!receiver.HasExited)
                {
                    receiver.StandardInput.Close();
                    if (!receiver.WaitForExit(2000)) receiver.Kill();
                }
            }
        }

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
        var defaults = KeyMap.Default;
        bool reserved = defaults.Pick.Register(testWindow, 77);
        using var session = new DesktopSession(AppearanceProfile.Default, panel);
        session.Start();
        defaults = session.Map;
        Expect(defaults == KeyMap.Default, "occupied keys keep the same default layout");
        Console.WriteLine($"Active map: {defaults.Entry}, {defaults.Recent}, {defaults.Desk}, {defaults.Scan}");
        Expect(session.HasTray, "tray created with app icon");
        Expect(!session.HasKey('V') && panel.Status.Text.Contains("冲突"), "hotkey conflict visible");
        Console.WriteLine($"Hotkey availability: entry/history={session.QuickKeysRegistered}, workspace={session.HasKey('L')}, capture={session.HasKey('O')}, pick={reserved}");
        Expect(session.TryKeys(defaults) != null, "conflicting map not saved");
        if (reserved) Native.UnregisterHotKey(testWindow, 77);
        // Exercise a complete registration even where another program owns Ctrl+1 to Ctrl+3.
        var probe = defaults;
        string? error = session.TryKeys(probe);
        if (error != null)
        {
            Console.WriteLine("Default registration conflict verified: " + error);
            const ModifierKeys testMods = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
            var free = Enumerable.Range((int)Key.A, 26).Select(k => new Chord((Key)k, testMods))
                .Where(chord => chord.Register(testWindow, 79) && Native.UnregisterHotKey(testWindow, 79))
                .Take(6).ToArray();
            if (free.Length == 6)
            {
                probe = new(free[0], free[1], free[2], free[3], free[4], free[5], defaults.Save);
                error = session.TryKeys(probe);
            }
        }
        if (error != null) Console.WriteLine("SKIP hotkeys already in use: " + error);
        else Expect(session.QuickKeysRegistered && session.HasKey('V'), "complete map restored");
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
        var window = new Window { Title = "纸波纹 · WPF 跨进程验证", Width = 270, Height = 85, ShowInTaskbar=false, Content = field };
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
            Console.WriteLine(window.IsActive && field.IsKeyboardFocused ? "focused" : "inactive");
            if (await Task.Run(reader.ReadLine) == "read") Console.WriteLine(field.Text);
            window.Close();
        };
        app.Run(window);
    }
}
