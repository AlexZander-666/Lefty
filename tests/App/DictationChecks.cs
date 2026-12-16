using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void DeskDictationChecks(Desk panel)
    {
        var bar = panel.Voice;
        var field = panel.Editor;
        var start = DictationAnchor.Capture(field);
        try
        {
            Expect(panel.HandleKey(Key.Q, ModifierKeys.Control, repeat: true) == Features.TranslationAvailable &&
                !panel.HandleKey(Key.D, ModifierKeys.Control) &&
                panel.HandleKey(Key.W, ModifierKeys.Control, repeat: true) &&
                panel.HandleKey(Key.B, ModifierKeys.Control, repeat: true) && !panel.HandleKey(Key.F, ModifierKeys.Control),
                "installed voice, translation and favorites are local, history and typing confirmation are not desk actions");
            Expect(panel.Mic.IsVisible && !bar.Active && AutomationProperties.GetName(panel.Mic).Contains("听我说"),
                "workspace microphone is visible without starting a recorder");
            void Recording()
            {
                foreach (double level in new[] { 0.06, 0.21, 0.48, 0.06, 0.25, 0.88, 0.65, 0.04, 0.07 })
                    bar.ShowLevel(TimeSpan.FromSeconds(12), level);
            }
            Recording();
            Save(panel, "dictation");
            Expect(bar.State.Text.Contains("00:12") && bar.Wave.IsVisible && bar.Action.IsVisible &&
                panel.HandleKey(Key.Escape, ModifierKeys.None) &&
                !bar.Active && panel.IsVisible, "Escape exits dictation only");
            panel.ApplyAppearance(Appearance.Default with { Dark = true, English = true });
            field.Text = "Send the draft";
            field.Select(9, 5);
            var before = DictationAnchor.Capture(field);
            Recording();
            Save(panel, "dictation-dark");
            EnglishSurface(panel, "workspace recording");
            byte[] bytes = { 1, 2 };
            var transcription = bar.TranscribeAsync(before, bytes, _ =>
            {
                Save(panel, "dictation-processing");
                field.CaretIndex = 0;
                return Task.FromResult("Please ");
            });
            Expect(transcription.IsCompletedSuccessfully && bytes[0] == 0 && bar.Review.IsVisible &&
                field.Text == before.Text && bar.Transcript.Text == "Please ", "review a result at a changed caret");
            Save(panel, "dictation-preview");
            EnglishSurface(panel, "workspace transcript preview");
            bar.Action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!bar.Active && field.Text == "Please Send the draft", "confirm insertion only in the original workspace");
            field.Undo();
            Expect(field.Text == before.Text, "one undo restores the draft");
            Recording();
            var stale = bar.TranscribeAsync(DictationAnchor.Capture(field), new byte[] { 3 }, token =>
            {
                bar.Cancel();
                Expect(token.IsCancellationRequested, "cancel the recognizer as well as its progress indicator");
                return Task.FromResult("late");
            });
            Expect(stale.IsCompletedSuccessfully && !bar.Active && field.Text == before.Text,
                "ignore late results from canceled sessions");
            panel.ApplyAppearance(Appearance.Default with { Ivory = true, English = true });
            field.Select(9, 5);
            Recording();
            Save(panel, "dictation-ivory");
            var insert = bar.TranscribeAsync(DictationAnchor.Capture(field), new byte[] { 4 }, _ => Task.FromResult("notes"));
            Expect(insert.IsCompletedSuccessfully && !bar.Active && field.Text == "Send the notes",
                "unchanged selection accepts the transcript in place");
        }
        finally
        {
            bar.Cancel();
            panel.ApplyAppearance(Appearance.Default);
            field.Text = start.Text;
            field.Select(start.Start, start.Length);
            field.IsUndoEnabled = false;
            field.IsUndoEnabled = true;
            field.Focus();
        }
    }

    private static void DictationChecks()
    {
        var keys = KeyMap.Default;
        var voice = new Chord(Key.W, ModifierKeys.Control);
        Expect(keys.Voice == voice && keys.Valid, "dictation has a local left-hand shortcut");
        var legacy = JsonSerializer.Deserialize<KeyMap>(JsonSerializer.Serialize(new
            { Entry = voice, keys.Recent, keys.Desk, keys.Scan, keys.Pick, keys.Simulate, keys.Save }))!;
        Expect(legacy.Valid && legacy.Voice == null && legacy.UpgradeDefaults().Entry == voice,
            "a legacy assignment takes precedence over the new voice shortcut");
        var editor = new ShortcutEditor(Appearance.Default, legacy, _ => null);
        try
        {
            void Start() => ShortcutControl<Button>(editor, Feature.Voice, "bind0").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(editor.Apply.IsEnabled && editor.Value.Voice == null, "legacy shadowed voice binding starts unassigned");
            foreach (var key in new[] { Key.D, Key.E })
            {
                Start();
                editor.Record(key, ModifierKeys.Control);
                Expect(editor.Apply.IsEnabled && editor.Value.Voice == new Chord(key, ModifierKeys.Control),
                    "a history-only or retired shortcut can be reassigned to voice");
            }
            Start();
            editor.Record(Key.Q, ModifierKeys.Control);
            Expect(!editor.Apply.IsEnabled && editor.Message.Text.Contains("Ctrl+Q"),
                "voice cannot claim the translation shortcut reserved by the shared profile");
            Start();
            editor.Record(Key.F, ModifierKeys.Control);
            Expect(!editor.Apply.IsEnabled && editor.Message.Text.Contains("Ctrl+F"), "voice never shadows typing confirmation");
            Start();
            editor.Record(Key.Z, ModifierKeys.Control);
            Expect(!editor.Apply.IsEnabled && editor.Message.Text.Contains("Ctrl+Z"), "retain editor undo");
            editor.Record(Key.T, ModifierKeys.Alt);
            var rebound = JsonSerializer.Deserialize<KeyMap>(JsonSerializer.Serialize(editor.Value));
            Expect(editor.Apply.IsEnabled && rebound?.Voice == new Chord(Key.T, ModifierKeys.Alt) &&
                rebound.Entry == voice, "rebind and save an app-local voice key");
        }
        finally { editor.Close(); }

        var quick = new Quick(_ => { }) { ShowActivated = false, Opacity = 0, Topmost = false };
        try
        {
            quick.ShowEntry();
            int setup = 0;
            quick.Voice.SettingsRequested += () => setup++;
            string absent = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"), "Lefty Voice");
            Expect(!quick.Voice.EnsureReady(VoiceStore.Defaults(absent)) && setup == 1 && !quick.Voice.Active &&
                !System.IO.Directory.Exists(absent), "missing voice files open setup without downloading or recording");
            foreach (var style in new[] { Appearance.Default, Appearance.Default with { English = true, Dark = true },
                Appearance.Default with { English = true, Ivory = true } })
            {
                quick.Configure(style);
                Expect(quick.Mic.IsVisible && AutomationProperties.GetName(quick.Mic).Contains(style.English ? "Talk to Type" : "听我说") &&
                    (string)quick.Mic.ToolTip == AutomationProperties.GetName(quick.Mic) + "  Ctrl+W" &&
                    AutomationProperties.GetAcceleratorKey(quick.Mic) == "Ctrl+W",
                    "microphone labels follow language and theme, shortcut stays available to assistive tools");
            }
            var remapped = keys.WithKeys(Feature.Voice, [new(Key.T, ModifierKeys.Alt), new(Key.F6, ModifierKeys.Control)]);
            quick.ConfigureKeys(remapped);
            quick.Voice.ShowLevel(TimeSpan.FromSeconds(1), .2);
            Expect(quick.Mic.ToolTip is "Stop and transcribe  Alt+T" &&
                AutomationProperties.GetAcceleratorKey(quick.Mic) == "Alt+T" &&
                quick.HandleKey(Key.T, ModifierKeys.Alt, repeat: true) &&
                !quick.HandleKey(Key.F6, ModifierKeys.Control, repeat: true),
                "the microphone displays and accepts only the first shortcut during recording");
            quick.Voice.Cancel();
            quick.ConfigureKeys(keys.WithKeys(Feature.Voice, []));
            Expect(quick.Mic.ToolTip is "Talk to Type" && AutomationProperties.GetAcceleratorKey(quick.Mic) == "",
                "clearing a shortcut removes both visual and accessible hints");
            quick.ConfigureKeys(keys);
            Expect(!quick.HandleKey(voice.Key, voice.Modifiers, true) &&
                quick.HandleKey(voice.Key, voice.Modifiers, false, true) && !quick.Voice.Active,
                "ignore IME and key repeats without starting a microphone");
            var field = quick.Entry;
            field.Text = "first old last";
            field.Select(6, 3);
            var anchor = DictationAnchor.Capture(field);
            Expect(anchor.Matches(field) && DictationAnchor.Insert(field, "你好") && field.Text == "first 你好 last" &&
                field.CaretIndex == 8 && field.CanUndo, "replace only the original selection and advance the caret");
            field.Undo();
            Expect(field.Text == "first old last", "undo a complete transcript in one action");
            field.CaretIndex = 0;
            Expect(!anchor.Matches(field), "a moved caret requires dictation preview");
            field.Text = "other old last";
            field.Select(6, 3);
            Expect(!anchor.Matches(field), "different draft with identical range requires preview");
            quick.Voice.Preview("new");
            Expect(quick.Voice.Active && field.Text == "other old last" &&
                quick.HandleKey(Key.Escape, ModifierKeys.None) && !quick.Voice.Active &&
                quick.IsVisible && field.Text == "other old last", "Escape discards preview without folding or editing");
            quick.Voice.Preview("discard");
            quick.ShowRecent();
            Expect(!quick.Voice.Active && quick.Voice.Transcript.Text.Length == 0 &&
                !quick.HandleKey(voice.Key, voice.Modifiers), "switching to history drops pending speech");
            quick.ShowEntry();
            quick.Voice.Preview("discard");
            quick.Hide();
            Expect(!quick.Voice.Active && quick.Voice.Transcript.Text.Length == 0, "hiding drops dictation state");
            field.Text = new string('x', 32767);
            field.CaretIndex = 0;
            Expect(!DictationAnchor.Insert(field, "x") && field.Text.Length == 32767, "reject oversized speech atomically");
        }
        finally { quick.Shutdown(); }
    }
}
