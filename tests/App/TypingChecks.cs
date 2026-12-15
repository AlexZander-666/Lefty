using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task TypingChecks(Desk panel)
    {
        const string sample = "草稿🌙abc";
        Expect(SimulatedTyping.Rejection(sample, false)?.Contains("Pro") == true, "free tier refuses simulated keys");
        Expect(SimulatedTyping.Rejection(sample, true) == null &&
            SimulatedTyping.Rejection("a\tb", true) != null && SimulatedTyping.Rejection("a\nb", true) != null &&
            SimulatedTyping.Rejection(new string('a', 4097), true) != null &&
            SimulatedTyping.Rejection("\ud800", true) != null, "simulation rejects shortcut and control input");
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--test-receiver")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8
        })!;
        async Task<string?> Read() => await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            Expect(long.TryParse(await Read(), out long handle) && handle != 0, "dedicated typing fixture");
            nint window = (nint)handle;
            Native.GetWindowThreadProcessId(window, out uint pid);
            Expect(pid == child.Id, "simulation confined to dedicated process");
            async Task<string> Run(bool pro = true, CancellationToken token = default)
                => await Task.Run(() => SimulatedTyping.Run(sample, pro, window, token));
            async Task SelectField(string kind)
            {
                AllowSetForegroundWindow(child.Id);
                child.StandardInput.WriteLine(kind);
                Expect(await Read() == kind && Native.GetForegroundWindow() == window, "focused " + kind + " fixture");
            }

            await SelectField("edit");
            Expect((await Run(false)).Contains("Pro"), "free run blocked before injection");
            Expect((await Run(true, new CancellationToken(true))).Contains("停止"), "cancel before first key");
            Expect((await Run()).Contains("结束"), "Pro sends Unicode text events");
            await Task.Delay(100);
            await SelectField("readonly");
            Expect((await Run()).Contains("无法核实"), "read-only simulation rejected");
            await SelectField("password");
            Expect((await Run()).Contains("无法核实"), "secure simulation rejected");
            panel.Reveal();
            Expect((await Run()).Contains("无法核实"), "refuse background simulation");
            child.StandardInput.WriteLine("read");
            Expect(await Read() == "甲" + sample + "乙", "simulated text reached only the test field once");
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

    private static async Task InputChecks(Desk panel)
    {
        static void Click(Button item) => item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        panel.Editor.Text = "甲替换乙";
        panel.Editor.Select(1,2);
        Click(panel.InputMenu);
        Expect(panel.PinyinPad.IsVisible, "Chinese UI opens Pinyin after a language switch");
        panel.PinyinPad.Composition.Text = "nihao";
        await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
        Save(panel, "pinyin");
        Expect(panel.PinyinPad.Handle(Key.Space, ModifierKeys.None) && panel.Editor.Text == "甲你好乙" &&
            panel.PinyinPad.Composition.IsKeyboardFocused, "pinyin replaces selected text and keeps input active");
        Click(panel.InkMode);
        Save(panel, "handwriting");
        Expect(panel.InkPad.Pad.ActualHeight > 100 && panel.InkPad.Pad.ActualWidth > 250, "writing surface fits drawer");
        Click(panel.SymbolMode);
        Save(panel, "symbols");
        Click((Button)panel.Characters.Children[0]);
        Expect(panel.Editor.Text == "甲你好，乙", "symbol insertion at caret");
        Click(panel.InputMenu);
        panel.Editor.Undo();
        Expect(panel.Editor.Text == "甲你好乙" && !panel.Modes.IsVisible, "undo only last insertion");
        panel.Editor.Clear();
        panel.Editor.IsUndoEnabled = false;
        panel.Editor.IsUndoEnabled = true;
    }
}
