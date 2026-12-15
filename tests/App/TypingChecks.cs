using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task TypingChecks(Desk panel)
    {
        const string sample = "草稿🌙abc";
        Expect(SimulatedTyping.Rejection(sample) == null, "single-line simulated typing available by default");
        Expect(SimulatedTyping.Rejection("a\tb") != null && SimulatedTyping.Rejection("a\nb") != null &&
            SimulatedTyping.Rejection(new string('a', 4097)) != null && SimulatedTyping.Rejection("") != null &&
            SimulatedTyping.Rejection("\ud800") != null, "simulation rejects bad lengths, invalid text and controls");
        using var child = StartFixture("--test-receiver");
        async Task<string?> Read() => await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            Expect(long.TryParse(await Read(), out long handle) && handle != 0, "dedicated typing fixture");
            nint window = (nint)handle;
            Native.GetWindowThreadProcessId(window, out uint pid);
            Expect(pid == child.Id, "simulation confined to dedicated process");
            async Task<string> Run(CancellationToken token = default)
                => await Task.Run(() => SimulatedTyping.Run(sample, window, token));
            async Task SelectField(string kind)
            {
                AllowSetForegroundWindow(child.Id);
                child.StandardInput.WriteLine(kind);
                Expect(await Read() == kind && Native.GetForegroundWindow() == window, "focused " + kind + " fixture");
            }

            await SelectField("edit");
            Expect((await Run(new CancellationToken(true))).Contains("停止"), "cancel before first key");
            Expect((await Run()).Contains("结束"), "simulated typing sends Unicode text events");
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
        panel.Editor.Text = "甲替换乙";
        panel.Editor.Select(1,2);
        panel.Editor.Focus();
        await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
        Expect(InputMethod.GetIsInputMethodEnabled(panel.Editor) && panel.Editor.IsKeyboardFocused &&
            panel.Editor.SelectedText == "替换", "system input available in Chinese draft");
        foreach (var key in new[] { Key.Q, Key.W, Key.R, Key.F })
            Expect(!panel.HandleKey(key, ModifierKeys.Control) && !panel.Drawer.IsVisible &&
                panel.Editor.SelectedText == "替换", "retired input command leaves selection intact " + key);
        panel.Editor.SelectedText = "你好，Zephyr";
        Expect(panel.Editor.Text == "甲你好，Zephyr乙", "mixed text replaces selection in native editor");
        panel.Editor.Undo();
        Expect(panel.Editor.Text == "甲替换乙", "one native undo restores selected text");
        panel.Editor.Clear();
        panel.Editor.IsUndoEnabled = false;
        panel.Editor.IsUndoEnabled = true;
    }
}
