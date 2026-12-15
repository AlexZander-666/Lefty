using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void ShortcutEditorChecks()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Render(ShortcutEditor editor, string name, double width, double height, int capture = -1)
        {
            var view = (FrameworkElement)editor.Content;
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            if (capture >= 0) Click((Button)editor.Rows.Children[capture]);
            view.UpdateLayout();
            Expect(editor.Rows.Children.Count == 7 && editor.Rows.ActualWidth > 240 &&
                editor.Apply.ActualWidth > 50 && editor.Apply.TranslatePoint(new Point(), view).Y < height - 30,
                "shortcut layout " + name);
            if (snapshots == null) return;
            var image = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create(Path.Combine(snapshots, name + ".png"));
            encoder.Save(output);
        }

        int calls = 0;
        var defaults = KeyMap.Default;
        Expect(defaults.Valid && defaults.Entry.ToString() == "Ctrl+1" && defaults.Recent.ToString() == "Ctrl+2" &&
            defaults.Desk.ToString() == "Ctrl+3" && defaults.Scan.ToString() == "Ctrl+4" &&
            defaults.Pick.ToString() == "Ctrl+5" && defaults.Save.ToString() == "Ctrl+S" &&
            defaults.Simulate.ToString() == "Ctrl+G", "all defaults use Control and one left-hand key");
        var old = defaults with
        {
            Pick = new(Key.V, ModifierKeys.Control | ModifierKeys.Alt),
            Simulate = new(Key.S, ModifierKeys.Control | ModifierKeys.Alt)
        };
        var customized = old with { Entry = new(Key.W, ModifierKeys.Control) };
        Expect(old.UpgradeDefaults() == defaults && customized.UpgradeDefaults() == customized && customized.Valid,
            "upgrade the exact old defaults without replacing custom assignments");
        KeyMap? submitted = null;
        var initial = KeyMap.Default with { Entry = new Chord(Key.K, ModifierKeys.Alt) };
        var editor = new ShortcutEditor(Appearance.Default, initial, value =>
        {
            calls++;
            if (calls == 1) return "冲突，请换一个组合键。";
            submitted = value;
            return null;
        });
        void Start(int index) => Click((Button)editor.Rows.Children[index]);
        try
        {
            Render(editor, "shortcuts", editor.Width, editor.Height);
            Expect(editor.Value == initial && !editor.Record(Key.X, ModifierKeys.Control), "record only after selecting an action");
            Start(0);
            editor.Record(Key.P, ModifierKeys.None);
            editor.Record(Key.P, ModifierKeys.Shift);
            editor.Record(Key.F1, ModifierKeys.Control);
            Expect(editor.Value == initial && !editor.Apply.IsEnabled && editor.Message.Text.Length > 0,
                "invalid shortcut keeps previous binding");
            editor.Record(Key.E, ModifierKeys.Control);
            Expect(editor.Value == initial && editor.Message.Text.Contains("Ctrl+E") && !editor.Apply.IsEnabled,
                "reserved workspace shortcut explains why it cannot be assigned");
            foreach (var key in new[] { Key.Q, Key.W, Key.R, Key.F, Key.D, Key.B })
            {
                editor.Record(key, ModifierKeys.Control);
                Expect(editor.Value == initial && editor.Message.Text.Contains("Ctrl+" + key) && !editor.Apply.IsEnabled,
                    "workspace shortcut cannot be replaced by a new global key " + key);
            }
            Expect(editor.Record(Key.Escape, ModifierKeys.None) && editor.Apply.IsEnabled && editor.Value == initial,
                "escape cancels one recording");
            Start(0);
            editor.Record(Key.D2, ModifierKeys.Control);
            Expect(!editor.Apply.IsEnabled && !editor.TryApply() && calls == 0 && editor.Message.Text.Contains("Ctrl+2"),
                "duplicate shortcuts cannot be applied");
            Start(1);
            editor.Record(Key.K, ModifierKeys.Alt);
            Expect(editor.Value.Valid && editor.Value.Entry == initial.Recent && editor.Value.Recent == initial.Entry,
                "existing shortcuts can be exchanged");
            Click(editor.Reset);
            Expect(editor.Value == KeyMap.Default && initial.Entry.Key == Key.K && calls == 0,
                "restoring defaults is staged until apply");
            Start(6);
            editor.Record(Key.LeftCtrl, ModifierKeys.Control);
            var chord = new Chord(Key.Z, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            editor.Record(chord.Key, chord.Modifiers);
            Click(editor.Apply);
            Expect(calls == 1 && submitted == null && editor.Message.Text.Contains("冲突") && editor.Value.Save == chord,
                "registration conflict keeps corrected map editable");
            Expect(editor.TryApply() && calls == 2 && submitted == (KeyMap.Default with { Save = chord }),
                "only a successful retry applies the complete map");
        }
        finally { editor.Close(); }

        foreach (bool dark in new[] { true, false })
        {
            var style = Appearance.Default with { English = true, Dark = dark, Ivory = !dark };
            var other = new ShortcutEditor(style, initial, _ => { calls++; return null; });
            Render(other, dark ? "shortcuts-dark" : "shortcuts-ivory", dark ? 390 : other.Width, dark ? 390 : other.Height, 5);
            Expect(other.Title == "Keyboard shortcuts" && other.Guide.Text.StartsWith("Select an action") &&
                (string)other.Apply.Content == "Apply" && (string)other.Cancel.Content == "Cancel" &&
                (string)other.Reset.Content == "Reset to defaults" && other.Message.Text.StartsWith("Press Esc") &&
                AutomationProperties.GetName(other.Rows.Children[5]).Contains("Confirm typing  Press keys"),
                "English shortcut actions, recording prompt and accessibility label");
            Click(other.Cancel);
            Expect(calls == 2, "cancel discards shortcuts without registration");
        }
    }
}
