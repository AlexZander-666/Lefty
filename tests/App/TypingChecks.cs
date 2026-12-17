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
        var confirm = KeyMap.Default.Simulate;
        const int ctrl5 = (0x35 << 16) | 2;
        Expect(confirm.MatchesHotkey(ctrl5) && !confirm.MatchesHotkey(ctrl5 | 4) &&
            !confirm.MatchesHotkey((0x47 << 16) | 2) && !confirm.MatchesHotkey(0) &&
            !default(Chord).MatchesHotkey(0) && !confirm.MatchesHotkey(ctrl5 | 0x4000),
            "typing confirmation requires its exact virtual key and modifiers, without registration-only flags");
        const string sample = "草稿🌙abc";
        Expect(SimulatedTyping.Rejection(sample) == null, "single-line simulated typing available by default");
        Expect(SimulatedTyping.Rejection("甲\r\n\r\n乙\n丙\r丁\u2028字\u2029") == null,
            "simulated typing accepts mixed line endings and blank lines");
        Expect(SimulatedTyping.Rejection("a\tb") != null && SimulatedTyping.Rejection("a\0b") != null &&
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
            const string resumeDraft = "abcdefghijklmno";
            var checkpoint = new SimulatedTyping.Progress();
            var partial = SimulatedTyping.Run(resumeDraft,window,default,checkpoint);
            for (int n = 0; n < 200 && !partial.IsCompleted && checkpoint.Sent < 2; ++n) await Task.Delay(12);
            checkpoint.PauseRequested = true;
            var paused = await partial;
            Expect(paused == "" && checkpoint.Paused && checkpoint.Offset == checkpoint.Sent &&
                checkpoint.Offset > 0 && checkpoint.Offset < resumeDraft.Length,
                "a capture handoff stops at the next verified character boundary");
            checkpoint.PauseRequested = checkpoint.Paused = false;
            Expect(await SimulatedTyping.Run(resumeDraft,window,default,checkpoint) == "",
                "explicit reconfirmation continues only the verified suffix");
            await CheckText("甲" + resumeDraft + "乙");
            await SelectField("reset");
            Expect((await SimulatedTyping.Run(resumeDraft,window,default,checkpoint)).Contains("停止"),
                "a changed target after capture cannot receive the rest of an old draft");
            await CheckText("甲乙");
            const string lines = "A\r\n\r\n中\n🌙\rC\u2028末\u2029";
            async Task<string> Multiline() => await Task.Run(() => SimulatedTyping.Run(lines, window, default));
            async Task CheckText(string expected)
            {
                child.StandardInput.WriteLine("check-lines");
                string reply = await Read() ?? "";
                var reference = "0:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(expected));
                if (reply != reference)
                    Console.WriteLine($"Synthetic receiver: noEnter={reply.StartsWith("0:",StringComparison.Ordinal)}, expectedSize={reply.Length == reference.Length}, foreground={Native.GetForegroundWindow() == window}");
                Expect(reply == reference,
                    "exact text, selection, empty lines and zero Enter key events");
            }
            await SelectField("single");
            Expect((await Multiline()).Contains("多行"), "single-line target refuses the entire draft before its first character");
            await CheckText("甲乙");
            await SelectField("limited");
            Expect((await Multiline()).Contains("长度限制"), "multiline preflight respects the native length limit");
            await CheckText("甲乙");
            await SelectField("lines");
            var multiResult = await Multiline();
            Expect(multiResult == "", multiResult == "" ? "multiline typing into a verified native editor" :
                $"Edit refused (foreground={Native.GetForegroundWindow() == window}): {multiResult}");
            await CheckText("甲" + lines.ReplaceLineEndings("\r\n") + "乙");
            await SelectField("rich");
            var richResult = await Multiline();
            Expect(richResult == "", richResult == "" ? "multiline typing in RichEdit" :
                $"RichEdit refused (foreground={Native.GetForegroundWindow() == window}): {richResult}");
            await CheckText("甲" + lines.ReplaceLineEndings("\r\n") + "乙");
            await SelectField("reset");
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
            Expect((await Multiline()).Contains("无法核实"), "multiline input also refuses a read-only field");
            await SelectField("password");
            Expect((await Run()).Contains("无法核实"), "secure simulation rejected");
            Expect((await Multiline()).Contains("无法核实"), "multiline input also refuses a password field");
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
        foreach (var key in new[] { Key.Q, Key.B, Key.G })
            Expect(panel.HandleKey(key, ModifierKeys.Control, repeat: true) == (key != Key.Q || Features.TranslationAvailable) &&
                !panel.HandleKey(key, ModifierKeys.Control, imeActive: true) && !panel.Drawer.IsVisible &&
                panel.Editor.SelectedText == "替换", "local shortcuts leave the selection intact during composition " + key);
        Expect(!panel.HandleKey(Key.D5, ModifierKeys.Control) && !panel.Drawer.IsVisible &&
            panel.Editor.SelectedText == "替换", "confirmation is not an editor shortcut");
        panel.Editor.SelectedText = "你好，Lefty";
        Expect(panel.Editor.Text == "甲你好，Lefty乙", "mixed text replaces selection in native editor");
        panel.Editor.Undo();
        Expect(panel.Editor.Text == "甲替换乙", "one native undo restores selected text");
        panel.Editor.Clear();
        panel.Editor.IsUndoEnabled = false;
        panel.Editor.IsUndoEnabled = true;
    }
}
