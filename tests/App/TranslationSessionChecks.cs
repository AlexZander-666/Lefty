using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task TranslationSessionChecks(Desk desk)
    {
        Expect(TranslationText.Detect("𠀋你好 123") == (true, false) &&
            TranslationText.Detect("Hello! 3:45") == (false, true) &&
            TranslationText.Detect("中文 ABC") == (true, true) &&
            TranslationText.Detect("42! 🌟") == (false, false), "language detection ignores digits and punctuation");
        Expect(TranslationText.Detect("请看 https://example.org") == (true, false) &&
            TranslationText.Detect("联系 a@example.org") == (true, false) &&
            TranslationText.Detect("https://example.org") == (false, false) &&
            TranslationText.Detect("Hello 中文 https://example.org") == (true, true),
            "links and email addresses alone do not switch language or start translation");
        string mixed = "Hello 明天见\r\nhttps://example.org/🌙";
        Expect(TranslationText.Convert(mixed, true, (s, _) => s == "明天见" ? "See you tomorrow" : "?", default)
                == "Hello See you tomorrow\r\nhttps://example.org/🌙" &&
            TranslationText.Convert(mixed, false, (s, _) => s == "Hello" ? "你好" : "?", default)
                == "你好 明天见\r\nhttps://example.org/🌙", "mixed text keeps target passages, links, spacing and lines");
        var longText = new string('文', 420);
        Expect(TranslationText.Convert(longText, true, (s, _) => s.Length <= 140 ? s : "?", default) == longText,
            "long input is split without dropping the tail");
        Expect(TranslationText.Detect("🌙 𠀋 https://example.org/123\r\nme@example.org") == (true, false) &&
            TranslationText.Detect("https://example.org\tABC 𠀋 me@example.org") == (true, true),
            "language detection skips literals without losing adjacent non-BMP text");
        int calls = 0;
        string TranslateOnce(string s, System.Threading.CancellationToken _) { calls++; return s == "Hi" ? "嗨" : "你好"; }
        Expect(TranslationText.Convert(" Hi \r\nHi\tHI\nHI", false, TranslateOnce, default) == " 嗨 \r\n嗨\t你好\n你好" &&
            calls == 2 && TranslationText.Convert("HI", false, TranslateOnce, default) == "你好" && calls == 3,
            "reuse only exact consecutive segments within one request, preserving whitespace");
        using (var cancelled = new System.Threading.CancellationTokenSource())
        {
            try
            {
                TranslationText.Convert(longText, true, (_, _) => { cancelled.Cancel(); return "ok"; }, cancelled.Token);
                Expect(false, "cancel between chunks");
            }
            catch (OperationCanceledException) { Expect(true, "cancellation also stops repeated chunks"); }
        }
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            Expect(AppearanceStore.Save(temp, AppearanceProfile.Default with { AutoTranslate = false }) &&
                !AppearanceStore.Load(temp).AutoTranslate, "translation preference persists independently of text");
        }
        finally { File.Delete(temp); }

        string? copy = null;
        var session = new DesktopSession(AppearanceProfile.Default, desk, value => copy = value);
        static void CheckFocus(Window window, TextBox field, string checkpoint)
        {
            var front = Native.GetForegroundWindow();
            string owner = front == window.Handle() ? "expected" : front == 0 ? "none" :
                Native.IsOurWindow(front) ? "another Lefty test window" : "external";
            Expect(window.IsActive && field.IsKeyboardFocused && front == window.Handle(),
                $"{checkpoint} (active: {window.IsActive}, editor focus: {field.IsKeyboardFocused}, foreground: {owner})");
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task PrepareEmptyEditor(Window window,TextBox field)
        {
            // Only the empty synthetic workbench may request activation. Never
            // refocus an editor during inference or after the result arrives.
            var handle = window.Handle();
            if (!Program.Testing || handle == 0 || !Native.IsOurWindow(handle) || field.Text.Length != 0)
                throw new InvalidOperationException("Unexpected translation fixture.");
            if (Native.GetForegroundWindow() != handle)
            {
                await Task.Run(() =>
                {
                    var element = System.Windows.Automation.AutomationElement.FromHandle(handle);
                    if (element.Current.ProcessId != Environment.ProcessId || element.Current.NativeWindowHandle != handle)
                        throw new InvalidOperationException("Unexpected translation window.");
                    element.SetFocus();
                });
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (Native.GetForegroundWindow() == handle) field.Focus();
            }
            for (int i = 0; i < 30 && (!window.IsActive || !field.IsKeyboardFocused ||
                Native.GetForegroundWindow() != handle); ++i) await Task.Delay(20);
        }
        static async Task Ready(TranslationPreview preview)
        {
            for (int i = 0; i < 500 && preview.Output.Text.Length == 0; i++) await Task.Delay(30);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(preview.IsVisible && preview.Output.IsVisible && preview.Copy.IsEnabled, "offline model produces a preview");
        }
        async Task WaitForRelease()
        {
            for (int i = 0; i < 180 && session.HasTranslationModel; i++) await Task.Delay(30);
        }
        try
        {
            session.ShowDesk();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            // Wait for the requested activation across input queues. Never
            // refocus after translation starts or weaken the focus checks.
            await PrepareEmptyEditor(desk,desk.Editor);
            CheckFocus(desk, desk.Editor, "workspace editor starts focused before translation");
            desk.Editor.Text = "你好";
            await Ready(desk.Translation);
            Expect(desk.Translation.Output.Text.Contains("Hello", StringComparison.OrdinalIgnoreCase),
                "real offline Chinese to English in workspace");
            Expect(desk.Editor.Text == "你好" && copy == null, "translation preserves draft and clipboard");
            CheckFocus(desk, desk.Editor, "translation keeps editor focus");
            Save(desk, "translate-workspace");
            desk.Editor.Text = "Hello 明天见";
            await Ready(desk.Translation);
            Expect(desk.Translation.Targets.IsVisible && desk.Translation.Output.Text.StartsWith("Hello ") &&
                !TranslationText.Detect(desk.Translation.Output.Text).Chinese && desk.Editor.Text == "Hello 明天见",
                "real mixed-language input automatically translates to English without changing the draft");
            Click(desk.Translation.ToChinese);
            await Ready(desk.Translation);
            Click(desk.Translation.Copy);
            Expect(copy != null && copy.Contains("你好") && copy.Contains("明天见") && desk.Editor.Text == "Hello 明天见",
                "mixed input translates only the English part on request");
            Click(desk.Translation.ToEnglish);
            await Ready(desk.Translation);
            Expect(desk.Translation.Output.Text.StartsWith("Hello ") &&
                !TranslationText.Detect(desk.Translation.Output.Text).Chinese, "switch a real mixed result to English");
            Click(desk.Translation.Dismiss);
            session.ShowEntry();
            var quick = Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible);
            quick.Entry.Text = "Good morning";
            await Task.Delay(520);
            Expect(!quick.Translation.IsVisible, "disabling translation covers both editors");
            quick.Entry.Clear();
            session.ShowDesk();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Click(desk.TranslateButton);
            session.ShowEntry();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await PrepareEmptyEditor(quick,quick.Entry);
            CheckFocus(quick, quick.Entry, "quick entry starts focused before translation");
            quick.Entry.Text = "Good morning";
            await Ready(quick.Translation);
            Expect(quick.Translation.Output.Text.Contains("早"), "real offline English to Chinese in quick entry");
            Expect(quick.Entry.Text == "Good morning", "quick translation preserves the draft");
            CheckFocus(quick, quick.Entry, "quick translation keeps focus");
            desk.Fold();
            await Task.Delay(3400);
            Expect(session.HasTranslationModel && quick.Translation.Output.Text.Contains("早"),
                "folding the workspace keeps a visible quick translation warm");
            session.ShowRecent();
            Expect(!quick.Translation.IsVisible && quick.Translation.Output.Text.Length == 0,
                "recent notes never display a draft translation");
            await Task.Delay(200);
            Expect(session.HasTranslationModel, "brief editor switches do not cause a model reload");
            await WaitForRelease();
            Expect(!session.HasTranslationModel && quick.Entry.Text == "Good morning" && desk.Editor.Text == "Hello 明天见",
                "hiding both editors releases the shared model without losing either draft");
            session.ShowDesk();
            await Ready(desk.Translation);
            Expect(session.HasTranslationModel && desk.Translation.Output.Text.StartsWith("Hello "),
                "reopening the workspace reloads translation for the same mixed draft");
            desk.Editor.Clear();
            await WaitForRelease();
            Expect(!session.HasTranslationModel && desk.Editor.IsVisible && !desk.Translation.IsVisible,
                "an empty visible editor does not keep the model resident");
            desk.Editor.Text = "Good morning";
            await Ready(desk.Translation);
            desk.Editor.Text = string.Concat(Enumerable.Range(1, 200).Select(i => $"I would like to translate sentence {i}.\r\n"));
            for (int i = 0; i < 100 && !desk.Translation.Status.IsVisible; i++) await Task.Delay(20);
            await Task.Delay(550);
            var start = Environment.TickCount64;
            session.Dispose();
            Expect(!desk.Translation.IsVisible && Environment.TickCount64 - start < 5000,
                "quitting cancels a long translation without waiting for every line");
        }
        finally { session.Dispose(); }
    }
}
