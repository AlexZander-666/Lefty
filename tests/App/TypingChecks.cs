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
        async Task<string?> Read(int seconds = 10) => await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(seconds));
        try
        {
            Expect(long.TryParse(await Read(30), out long handle) && handle != 0, "dedicated typing fixture");
            nint window = (nint)handle;
            Native.GetWindowThreadProcessId(window, out uint pid);
            Expect(pid == child.Id, "simulation confined to dedicated process");
            async Task<string> Run(CancellationToken token = default)
                => await Task.Run(() => SimulatedTyping.Run(sample, window, token));
            Task SelectField(string kind) => FocusReceiver(child, window, kind, "focused " + kind + " fixture");

            await SelectField("edit");
            Expect(SimulatedTyping.Writable(false, false) &&
                !SimulatedTyping.Writable(System.Windows.Automation.AutomationElement.NotSupported, false) &&
                !SimulatedTyping.Writable(false, System.Windows.Automation.AutomationElement.NotSupported) &&
                !SimulatedTyping.Writable(true, false) && !SimulatedTyping.Writable(false, true),
                "simulation requires explicit non-password and writable properties");
            using (var guard = Delivery.FocusWatch.Capture(window))
            {
                Expect(guard?.StillFocused == true, "confirm the fixture field before queueing typing");
                await SelectField("button");
                await SelectField("edit");
                Expect(guard?.StillFocused == false,
                    "switching controls in the same window invalidates confirmation even on return");
            }
            Expect((await Run(new CancellationToken(true))).Contains("停止"), "cancel before first key");
            string outcome = await Run();
            Expect(outcome == "", $"simulated typing completes silently (foreground: {Native.GetForegroundWindow() == window}, rejected: {outcome.Contains("无法核实")})");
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
        foreach (var key in new[] { Key.Q, Key.B, Key.G, Key.F })
            Expect(!panel.HandleKey(key, ModifierKeys.Control) && !panel.Drawer.IsVisible &&
                panel.Editor.SelectedText == "替换", "retired input command leaves selection intact " + key);
        panel.Editor.SelectedText = "你好，Lefty";
        Expect(panel.Editor.Text == "甲你好，Lefty乙", "mixed text replaces selection in native editor");
        panel.Editor.Undo();
        Expect(panel.Editor.Text == "甲替换乙", "one native undo restores selected text");
        panel.Editor.Clear();
        panel.Editor.IsUndoEnabled = false;
        panel.Editor.IsUndoEnabled = true;
    }
}
