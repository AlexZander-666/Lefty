using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Luobi;

internal static partial class Checks
{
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
                Native.SetForegroundWindow((nint)handle);
                await Task.Delay(100);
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

        panel.MakeTray();
        Expect(panel.HasTray, "tray created with app icon");
        var testWindow = panel.Handle();
        bool reserved = Native.RegisterHotKey(testWindow, 77, 0x4003, 'V');
        panel.RegisterKeys();
        bool gotL = panel.HasKey('L'), gotO = panel.HasKey('O');
        Expect(!panel.HasKey('V') && panel.Status.Text.Contains("冲突"), "hotkey conflict visible");
        Console.WriteLine($"Ctrl+Alt key availability: L={gotL}, O={gotO}, V={reserved}");
        if (reserved) Native.UnregisterHotKey(testWindow, 77);
        panel.CleanUp();
        Expect(!panel.HasTray, "tray removed");
        foreach (char key in "LOV")
        {
            if (!(key == 'L' ? gotL : key == 'O' ? gotO : reserved)) continue;
            Expect(Native.RegisterHotKey(testWindow, 78, 0x4003, key), "released hotkey " + key);
            Native.UnregisterHotKey(testWindow, 78);
        }
    }

    internal static void WpfFixture()
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        var app = new Application();
        var field = new TextBox();
        var window = new Window { Title = "落笔 · WPF 跨进程验证", Width = 270, Height = 85, ShowInTaskbar=false, Content = field };
        window.ContentRendered += async (_, _) =>
        {
            window.Activate();
            field.Focus();
            Console.WriteLine((long)window.Handle());
            using var reader = new StreamReader(Console.OpenStandardInput());
            if (await Task.Run(reader.ReadLine) == "read") Console.WriteLine(field.Text);
            window.Close();
        };
        app.Run(window);
    }
}
