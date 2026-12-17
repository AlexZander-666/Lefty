using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Luobi.Delivery;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;
using Peers = System.Windows.Automation.Peers;

internal static class Program
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    private static int checks;

    private static void Check(bool pass, string description)
    {
        if (!pass) throw new InvalidOperationException(description);
        Console.WriteLine($"PASS {++checks}: {description}");
    }

    [STAThread]
    private static void Main(string[] args)
    {
        // UI Automation reports physical screen pixels. Keep both synthetic processes
        // in the same coordinate space before either creates its first window.
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        if (args.Length != 0)
        {
            if (args[0] == "wpf") RunWpf();
            else RunForms();
            return;
        }

        using var draft = new Forms.Form { Text = "Delivery test draft", Width = 240, Height = 100 };
        draft.Show();
        Forms.Application.DoEvents();
        void ActivateDraft()
        {
            draft.Activate();
            Forms.Application.DoEvents();
            var until = Environment.TickCount64 + 750;
            while (GetForegroundWindow() != draft.Handle && Environment.TickCount64 < until)
            {
                System.Threading.Thread.Sleep(15);
                Forms.Application.DoEvents();
            }
            if (GetForegroundWindow() != draft.Handle)
                throw new InvalidOperationException("Synthetic draft did not regain foreground. No write attempted.");
        }
        using (var test = new Target("forms"))
        {
            foreach (string control in new[] { "plain", "rich" })
            {
                using WriteTarget target = test.Bind(control);
                test.CheckPoint(target, draft.Handle);
                Check(!target.RequiresForeground, "native background supported");
                ActivateDraft();
                Check(GetForegroundWindow() == draft.Handle, "draft in foreground");
                uint clipboard = GetClipboardSequenceNumber();
                Check(target.TryWrite("🍵\n落笔", out string reason), control + " replace: " + reason);
                Check(GetForegroundWindow() == draft.Handle, "foreground unchanged after " + control);
                Check(clipboard == GetClipboardSequenceNumber(), "clipboard sequence unchanged after " + control);
                Check(test.Command("read") == "左\n🍵\n落笔右", "selection and newlines preserved");
                Check(test.Command("undo") == "左\n原文右", "single target undo");
            }

            using WriteTarget caret = test.Bind("caret");
            Check(caret.TryWrite("中", out string msg), "insert at caret: " + msg);
            Check(test.Command("read") == "左中右", "surrounding text intact");
            Check(!caret.TryWrite("中", out _), "stale binding rejected");

            foreach (string control in new[] { "password", "readonly", "button" })
                test.Reject(control);
            foreach (string change in new[] { "changed", "moved", "other", "locked", "masked", "disabled", "title" })
            {
                using WriteTarget current = test.Bind("caret");
                string before = test.Command(change);
                Check(!current.TryWrite("拒绝", out msg) && msg.Length > 0, change + " rejected");
                Check(test.Command("read") == before, "both fields unchanged");
            }
            foreach (string input in new[] { "", "换\n行", "a\0b", "\uD800", "长度超限" })
            {
                using WriteTarget limited = test.Bind("limit");
                Check(!limited.TryWrite(input, out msg) && test.Command("read") == "左右",
                    "invalid or oversized input rejected");
            }
            using WriteTarget switched = test.Bind("caret");
            test.Command("other");
            ActivateDraft();
            Check(GetForegroundWindow() == draft.Handle && !switched.TryWrite("拒绝", out _)
                && test.Command("read") == "左右", "background after target focus switch rejected");
            using WriteTarget destroyed = test.Bind("caret");
            test.Command("destroy");
            Check(!destroyed.TryWrite("拒绝", out _), "destroyed field rejected");
        }
        using (var test = new Target("wpf"))
        {
            test.Reject("password");
            test.Reject("readonly");
            test.Reject("filled");
            test.Reject("custom-readonly", "该输入框为只读。");
            test.Reject("custom-filled", "此类输入框仅支持空白时写入，已有内容将保留。");
            test.Reject("custom-missing", "此应用未提供可核验的文本写入接口。");
            using (var verified = test.Bind("custom"))
            {
                Check(verified.RequiresForeground, "custom edit provider requires foreground");
                test.CheckPoint(verified, draft.Handle);
                Check(!verified.TryWrite("a\nb", out _) && test.Command("read") == "", "custom edit rejects multiline");
                uint clipboard = GetClipboardSequenceNumber();
                Check(verified.TryWrite("编辑🍵", out string why) && test.Command("read") == "编辑🍵",
                    "custom edit supports a verified one-line value: " + why);
                Check(clipboard == GetClipboardSequenceNumber(), "custom edit clipboard untouched");
                Check(!verified.TryWrite("再次写入", out _), "custom edit is single-use");
            }
            foreach (var change in new[] { "custom-readonly", "custom-filled", "custom-missing", "empty", "password" })
            {
                using var verified = test.Bind("custom");
                test.Command(change);
                Check(!verified.TryWrite("拒绝", out _) && test.Command("read-custom") == (change == "custom-filled" ? "原文" : "")
                    && test.Command("read-field") == "", "custom provider changed: " + change);
            }
            using WriteTarget empty = test.Bind("empty");
            test.CheckPoint(empty, draft.Handle);
            Check(empty.RequiresForeground, "WPF requires foreground");
            ActivateDraft();
            Check(GetForegroundWindow() == draft.Handle, "draft in foreground for WPF");
            Check(!empty.TryWrite("拒绝", out _) && test.Command("read") == "", "WPF background refused");
            Check(GetForegroundWindow() == draft.Handle, "WPF foreground preserved");
            test.Activate("empty");
            Check(!empty.TryWrite("a\nb", out _) && test.Command("read") == "", "UIA multiline refused");
            Check(empty.TryWrite("落笔", out string reason), "WPF empty field: " + reason);
            Check(test.Command("read") == "落笔", "WPF foreground value");
            using WriteTarget stale = test.Bind("empty");
            test.Command("filled");
            Check(!stale.TryWrite("拒绝", out _) && test.Command("read") == "原文", "WPF changed value refused");
            using WriteTarget switched = test.Bind("empty");
            test.Command("password");
            Check(!switched.TryWrite("拒绝", out _) && test.Command("read") == "", "WPF changed focus refused");
        }
        Console.WriteLine($"Delivery passed {checks} checks.");
    }

    // The only bound destination is a child process created by this test.
    private sealed class Target : IDisposable
    {
        private readonly Process process;
        private readonly nint window;
        internal Target(string kind)
        {
            process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{kind} {Environment.ProcessId}")
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            })!;
            window = (nint)long.Parse(ReadLine());
        }

        private string ReadLine() => process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10))
            .GetAwaiter().GetResult() ?? throw new EndOfStreamException();
        internal string Command(string action)
        {
            process.StandardInput.WriteLine(action);
            return Encoding.UTF8.GetString(Convert.FromBase64String(ReadLine()));
        }
        internal void Activate(string control)
        {
            if (!AllowSetForegroundWindow(process.Id) && window != 0 && GetForegroundWindow() != window)
            {
                // A background test runner may have no foreground grant. Ask
                // only its verified synthetic child window to take focus.
                var fixture = System.Windows.Automation.AutomationElement.FromHandle(window);
                if (fixture.Current.ProcessId != process.Id || process.HasExited)
                    throw new InvalidOperationException("Unexpected fixture owner.");
                fixture.SetFocus();
            }
            Command(control);
            // Foreground changes across input queues can arrive after the IPC
            // acknowledgement. Wait for the fixture, never inspect another app.
            var until = Environment.TickCount64 + 750;
            while (window != 0 && GetForegroundWindow() != window && Environment.TickCount64 < until)
            {
                Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(15);
            }
            if (window == 0 || GetForegroundWindow() != window)
                throw new InvalidOperationException("Test window did not acquire foreground, no capture attempted.");
        }
        private WriteTarget? Capture(string control, out string reason)
        {
            Activate(control);
            WriteTarget? target = WriteTarget.Capture(out reason, window);
            if (target != null && (target.WindowHandle != window || string.IsNullOrWhiteSpace(target.Label)))
                throw new InvalidOperationException("Unexpected destination, no write attempted.");
            return target;
        }
        internal void CheckPoint(WriteTarget target, nint wrongWindow)
        {
            Check(WriteTarget.Capture(out string reason, wrongWindow) == null && reason.Length > 0,
                "mismatched foreground refused");
            string[] points = Command("point").Split(',');
            int x = int.Parse(points[0]), y = int.Parse(points[1]);
            Check(target.Contains(x, y), "screen point inside field accepted");
            Check(!target.Contains(x + 180, y), "screen point outside field refused");
        }
        internal WriteTarget Bind(string control) => Capture(control, out string reason)
            ?? throw new InvalidOperationException(control + " capture failed: " + reason);
        internal void Reject(string control, string? expected = null) => Check(Capture(control, out string reason) == null &&
            reason.Length != 0 && (expected == null || expected == reason), control + " capture refused: " + reason);
        public void Dispose()
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(3000)) process.Kill();
            process.Dispose();
        }
    }

    private static void Serve(nint handle, Func<string, string> request, Action close)
    {
        Console.WriteLine(handle.ToInt64());
        int caller = int.Parse(Environment.GetCommandLineArgs()[2]);
        while (Console.ReadLine() is { } command)
        {
            string result = request(command);
            AllowSetForegroundWindow(caller);
            Console.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(result.ReplaceLineEndings("\n"))));
        }
        close();
    }

    private static void RunForms()
    {
        // A running portable copy may have an always-on-top workspace at
        // screen center. Keep only our synthetic target above it so the real
        // hit test still has to match the exact foreground control.
        using var form = new Forms.Form { Text = "Delivery test target", Height = 270, TopMost = true,
            StartPosition = Forms.FormStartPosition.CenterScreen };
        var plain = new Forms.TextBox { Multiline = true, Height = 50 };
        var rich = new Forms.RichTextBox { Top = 55, Height = 50 };
        var single = new Forms.TextBox { Top = 110 };
        var other = new Forms.TextBox { Top = 145 };
        var button = new Forms.Button { Top = 180, Text = "Test" };
        form.Controls.AddRange(new Forms.Control[] { plain, rich, single, other, button });
        Forms.TextBoxBase current = single;
        string Handle(string command)
        {
            switch (command)
            {
                case "point":
                    var point = current.PointToScreen(new System.Drawing.Point(current.ClientSize.Width / 2, current.ClientSize.Height / 2));
                    return $"{point.X},{point.Y}";
                case "read": break;
                case "undo": current.Undo(); break;
                case "changed": single.Text = "改动"; break;
                case "moved": single.Select(2, 0); break;
                case "other": other.Focus(); break;
                case "title": form.Text = "Another document"; break;
                case "locked": single.ReadOnly = true; break;
                case "masked": single.PasswordChar = '*'; break;
                case "disabled": single.Enabled = false; break;
                case "destroy": single.Dispose(); break;
                default:
                    form.Activate();
                    if (command == "button") { button.Focus(); break; }
                    if (command == "plain" || command == "rich")
                    {
                        current = command == "plain" ? plain : rich;
                        current.Text = "左\r\n原文右";
                        current.Focus();
                        current.Select(current.Text.IndexOf('原'), 2);
                        break;
                    }
                    current = single;
                    single.Enabled = true;
                    single.PasswordChar = command == "password" ? '*' : '\0';
                    single.ReadOnly = command == "readonly";
                    single.MaxLength = command == "limit" ? 3 : 100;
                    single.Text = "左右";
                    single.Focus();
                    single.Select(1, 0);
                    break;
            }
            return (current.IsDisposed ? "" : current.Text) + other.Text;
        }
        form.Shown += (_, _) =>
        {
            nint hwnd = form.Handle;
            Task.Run(() => Serve(hwnd, c => (string)form.Invoke(() => Handle(c)), () => form.Invoke(form.Close)));
        };
        Forms.Application.Run(form);
    }

    // Distinct provider class, same documented Edit + ValuePattern contract.
    private sealed class CustomEdit : Wpf.Controls.TextBox
    {
        internal bool NoValue;
        protected override Peers.AutomationPeer OnCreateAutomationPeer() => new CustomPeer(this);
    }

    private sealed class CustomPeer(CustomEdit owner) : Peers.TextBoxAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => "FixturePlainEdit";
        public override object GetPattern(Peers.PatternInterface pattern) =>
            pattern == Peers.PatternInterface.Value && ((CustomEdit)Owner).NoValue ? null! : base.GetPattern(pattern)!;
    }

    private static void RunWpf()
    {
        var field = new Wpf.Controls.TextBox { Width = 90, HorizontalAlignment = Wpf.HorizontalAlignment.Left };
        var custom = new CustomEdit { Width = 90, HorizontalAlignment = Wpf.HorizontalAlignment.Left };
        Wpf.Controls.TextBox current = field;
        var password = new Wpf.Controls.PasswordBox();
        var window = new Wpf.Window { Title = "Delivery WPF target", Width = 240, Height = 155, Topmost = true,
            WindowStartupLocation = Wpf.WindowStartupLocation.CenterScreen,
            Content = new Wpf.Controls.StackPanel { Children = { field, custom, password } } };
        string Handle(string command)
        {
            if (command == "read") return current.Text;
            if (command == "read-custom") return custom.Text;
            if (command == "read-field") return field.Text;
            if (command == "point")
            {
                var point = current.PointToScreen(new Wpf.Point(current.ActualWidth / 2, current.ActualHeight / 2));
                return $"{(int)point.X},{(int)point.Y}";
            }
            window.Activate();
            field.IsReadOnly = command == "readonly";
            field.Text = command == "filled" ? "原文" : "";
            current = command.StartsWith("custom", StringComparison.Ordinal) ? custom : field;
            if (current == custom)
            {
                custom.IsReadOnly = command == "custom-readonly";
                custom.NoValue = command == "custom-missing";
                custom.Text = command == "custom-filled" ? "原文" : "";
            }
            if (command == "password") password.Focus();
            else current.Focus();
            return current.Text;
        }
        window.ContentRendered += (_, _) =>
        {
            nint hwnd = new Wpf.Interop.WindowInteropHelper(window).Handle;
            Task.Run(() => Serve(hwnd, c => window.Dispatcher.Invoke(() => Handle(c)),
                () => window.Dispatcher.Invoke(window.Close)));
        };
        new Wpf.Application().Run(window);
    }
}
