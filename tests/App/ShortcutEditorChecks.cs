using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static T ShortcutControl<T>(ShortcutEditor editor, Feature feature, string tag) where T : Control
    {
        var row = editor.Rows.Children.Cast<FrameworkElement>().Single(item => Equals(item.Tag, feature));
        static System.Collections.Generic.IEnumerable<Control> Controls(DependencyObject root)
        {
            foreach (var item in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (item is Control control) yield return control;
                foreach (var child in Controls(item)) yield return child;
            }
        }
        return Controls(row).OfType<T>().Single(control => Equals(control.Tag, tag));
    }

    private static void ShortcutEditorChecks()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static Button KeyButton(ShortcutEditor editor, Feature feature, string tag = "bind0") =>
            ShortcutControl<Button>(editor, feature, tag);
        void Render(ShortcutEditor editor, string name, double width, double height, Feature? capture = null)
        {
            var view = (FrameworkElement)editor.Content;
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            if (capture is { } feature) Click(KeyButton(editor, feature));
            view.UpdateLayout();
            Expect(editor.Rows.Children.Count == (name.StartsWith("favorites") ? Features.All.Count(Features.CanPin) : Features.All.Length) &&
                editor.Rows.ActualWidth > 240 &&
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
            defaults.Save.ToString() == "Ctrl+S" &&
            defaults.Simulate.ToString() == "Ctrl+F" && Features.All.SelectMany(defaults.KeysFor).All(c =>
                c.Modifiers == ModifierKeys.Control && "WRSF1234".Contains(c.ToString().Last())),
            "all defaults use Control and one left-hand key");
        var parked = defaults.WithPins([Feature.Pick, Feature.Deliver, Feature.Help, Feature.Undo, Feature.Clear, Feature.Scan]);
        Expect(parked.Valid && parked.Pins.SequenceEqual(new[] { Feature.Scan }) &&
            !parked.Registrations().Any(r => r.Action == Feature.Pick) &&
            !parked.Local(KeyScope.Workspace).ContainsValue(Feature.Deliver) &&
            !Features.All.Any(f => f is Feature.Pick or Feature.Deliver or Feature.Detach or Feature.Help or Feature.Undo or Feature.Clear) &&
            Features.All.Contains(Feature.ClearRecent) && Features.All.Contains(Feature.Tutorial),
            "hidden legacy actions leave the tutorial and recent-note clearing available");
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
        void Start(Feature feature) => Click(KeyButton(editor, feature));
        try
        {
            Render(editor, "shortcuts", editor.Width, editor.Height);
            Expect(editor.Value == initial && !editor.Record(Key.X, ModifierKeys.Control), "record only after selecting an action");
            Start(Feature.Entry);
            editor.Record(Key.P, ModifierKeys.None);
            editor.Record(Key.P, ModifierKeys.Shift);
            editor.Record(Key.F12, ModifierKeys.Control);
            Expect(editor.Value == initial && !editor.Apply.IsEnabled && editor.Message.Text.Length > 0,
                "invalid shortcut keeps previous binding");
            editor.Record(Key.Z, ModifierKeys.Control);
            Expect(editor.Value == initial && editor.Message.Text.Contains("Ctrl+Z") && !editor.Apply.IsEnabled,
                "reserved edit shortcut explains why it cannot be assigned");
            Expect(editor.Record(Key.Escape, ModifierKeys.None) && editor.Apply.IsEnabled && editor.Value == initial,
                "escape cancels one recording");
            foreach (var key in new[] { Key.D, Key.Q })
            {
                Start(Feature.Entry);
                editor.Record(key, ModifierKeys.Control);
                Expect(editor.Apply.IsEnabled && editor.Value.Entry == new Chord(key, ModifierKeys.Control),
                    "inactive target bindings leave the global shortcut available " + key);
            }
            foreach (var key in new[] { Key.F, Key.R, Key.W })
            {
                Start(Feature.Entry);
                editor.Record(key, ModifierKeys.Control);
                Expect(editor.Message.Text.Contains("Ctrl+" + key) && !editor.Apply.IsEnabled,
                    "workspace shortcut cannot be shadowed by a new global key " + key);
            }
            Start(Feature.Entry);
            editor.Record(Key.D2, ModifierKeys.Control);
            Expect(!editor.Apply.IsEnabled && !editor.TryApply() && calls == 0 && editor.Message.Text.Contains("Ctrl+2"),
                "duplicate shortcuts cannot be applied");
            Start(Feature.Recent);
            editor.Record(Key.K, ModifierKeys.Alt);
            Expect(editor.Value.Valid && editor.Value.Entry == initial.Recent && editor.Value.Recent == initial.Entry,
                "existing shortcuts can be exchanged");
            Click(editor.Reset);
            Expect(editor.Value.Entry == defaults.Entry && initial.Entry.Key == Key.K && calls == 0,
                "restoring defaults is staged until apply");
            const Feature entry = Feature.Entry;
            Click(KeyButton(editor, entry, "add"));
            editor.Record(Key.F1, ModifierKeys.Control);
            Click(KeyButton(editor, entry, "add"));
            editor.Record(Key.NumPad9, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            Expect(editor.Value.KeysFor(entry).Length == 3 && editor.Apply.IsEnabled, "add function and numpad aliases");
            Render(editor, "shortcuts-aliases", 390, 450);
            editor.Filter.Text = "numpad9";
            Expect(editor.Rows.Children.Cast<FrameworkElement>().Count(row => row.Visibility == Visibility.Visible) == 1,
                "find actions by alternative shortcuts");
            editor.Filter.Clear();
            Click(KeyButton(editor, entry, "remove1"));
            Click(KeyButton(editor, entry, "remove0"));
            Expect(editor.Value.KeysFor(entry).Single().Key == Key.NumPad9, "delete one alias without losing others");
            Start(Feature.Entry);
            editor.Record(Key.Delete, ModifierKeys.None);
            Expect(editor.Value.KeysFor(entry).Length == 0 && editor.Apply.IsEnabled, "can unbind the last shortcut");
            Start(Features.All[^1]);
            editor.Record(Key.F24, ModifierKeys.Alt);
            Expect(editor.Value.KeysFor(Features.All[^1]).First().Key == Key.F24 && editor.Apply.IsEnabled,
                "can assign an action beyond the initial list");
            Click(editor.Reset);
            Start(Feature.Save);
            editor.Record(Key.LeftCtrl, ModifierKeys.Control);
            var chord = new Chord(Key.Z, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            editor.Record(chord.Key, chord.Modifiers);
            Click(editor.Apply);
            Expect(calls == 1 && submitted == null && editor.Message.Text.Contains("冲突") && editor.Value.Save == chord,
                "registration conflict keeps corrected map editable");
            Expect(editor.TryApply() && calls == 2 && submitted is { } saved && saved.Save == chord &&
                Features.All.All(f => saved.KeysFor(f).SequenceEqual((KeyMap.Default with { Save = chord }).KeysFor(f))),
                "only a successful retry applies the complete map");
        }
        finally { editor.Close(); }

        var visible = new ShortcutEditor(Appearance.Default, defaults, _ => "快捷键已被占用，请更换 Ctrl+F");
        try
        {
            visible.Show();
            void CheckWarning(System.Action trigger, string chord)
            {
                string? warning = null;
                var close = visible.Dispatcher.InvokeAsync(() =>
                {
                    var prompt = visible.OwnedWindows.OfType<Confirmation.Dialog>().FirstOrDefault();
                    if (prompt == null) return;
                    warning = prompt.Message.Text;
                    prompt.Close();
                }, DispatcherPriority.ApplicationIdle);
                trigger();
                close.Abort();
                Expect(warning != null && warning.Contains(chord) && warning == visible.Message.Text,
                    "visible shortcut conflict shows the same chord in the dialog and editor " + chord);
            }
            Click(KeyButton(visible, Feature.Entry));
            CheckWarning(() => visible.Record(Key.D2, ModifierKeys.Control), "Ctrl+2");
            Expect(!visible.Apply.IsEnabled, "dismissing duplicate warning keeps Apply disabled");
            Click(visible.Reset);
            CheckWarning(() => visible.TryApply(), "Ctrl+F");
            Expect(visible.IsVisible && visible.Apply.IsEnabled, "occupied key warning leaves the map editable");
        }
        finally { visible.Close(); }

        foreach (bool dark in new[] { true, false })
        {
            var style = Appearance.Default with { English = true, Dark = dark, Ivory = !dark };
            var other = new ShortcutEditor(style, initial, _ => { calls++; return null; });
            Render(other, dark ? "shortcuts-dark" : "shortcuts-ivory", dark ? 390 : other.Width, dark ? 390 : other.Height, Feature.Simulate);
            Expect(other.Title == "Keyboard shortcuts" && ((string)other.KeysPage.ToolTip).StartsWith("Select an action") &&
                (string)other.Apply.Content == "Apply" && (string)other.Cancel.Content == "Cancel" &&
                (string)other.Reset.Content == "Reset to defaults" && other.Message.Text.StartsWith("Press Esc") &&
                AutomationProperties.GetName(KeyButton(other, Feature.Simulate)).Contains("Press keys"),
                "English shortcut actions, recording prompt and accessibility label");
            Click(other.Cancel);
            Expect(calls == 2, "cancel discards shortcuts without registration");
        }

        var pins = new[] { Feature.Entry, Feature.Recent };
        Window? owner = null;
        var favorites = new ShortcutEditor(Appearance.Default, initial.WithPins(pins), value => { submitted = value; return null; },
            true, window => owner = window);
        try
        {
            Render(favorites, "favorites", favorites.Width, favorites.Height);
            Click(favorites.Downloads);
            Expect(owner == favorites && favorites.Downloads.IsEnabled && favorites.Downloads.Content is "功能下载" &&
                ((string)favorites.PinsPage.ToolTip).Contains("独立组件"), "downloads open from Favorites with the editor as owner");
            Click(ShortcutControl<Button>(favorites, pins[1], "up"));
            Expect(favorites.Value.Pins.SequenceEqual(pins.Reverse()), "change favorite order");
            Click(favorites.ClearPins);
            Expect(!favorites.Value.Pins.Any() && favorites.Value.Entry == initial.Entry, "empty favorites preserve shortcuts");
            var check = ShortcutControl<CheckBox>(favorites, pins[0], "pin");
            check.IsChecked = true;
            check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(favorites.Value.Pins.SequenceEqual(new[] { pins[0] }), "re-add a removed favorite");
            void ToggleTyping(bool enabled)
            {
                var startTyping = ShortcutControl<CheckBox>(favorites, Feature.StartTyping, "pin");
                startTyping.IsChecked = enabled;
                startTyping.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Expect(ShortcutControl<CheckBox>(favorites, Feature.Simulate, "pin").IsChecked == enabled,
                    "typing and its confirmation shortcut are selected as a pair");
            }
            ToggleTyping(true);
            ToggleTyping(false);
            Click(favorites.KeysPage);
            Click(favorites.Reset);
            Expect(favorites.Value.Pins.SequenceEqual(new[] { pins[0] }) && favorites.Value.Entry == defaults.Entry,
                "reset shortcuts without losing favorites");
            Click(favorites.PinsPage);
            Click(favorites.Reset);
            Expect(favorites.TryApply() && submitted!.Pins.SequenceEqual(defaults.Pins), "restore default favorites and apply");
            bool Confirm(ShortcutEditor settings, bool accept, bool remove)
            {
                string? warning = null;
                var answer = settings.Dispatcher.InvokeAsync(() =>
                {
                    var prompt = Application.Current.Windows.OfType<Confirmation.Dialog>().Single();
                    warning = prompt.Message.Text;
                    Click(accept ? prompt.AcceptAction : prompt.CancelAction);
                }, DispatcherPriority.ApplicationIdle);
                bool applied = settings.TryApply(remove);
                answer.Abort();
                Expect(warning == "这样会移除所有‘常用功能’以外的所有功能哦", "explicit removal warning");
                return applied;
            }
            submitted = null;
            Expect(favorites.RemoveUnused.Content is "移除不常用" && !Confirm(favorites, false, true) &&
                submitted == null && !favorites.Value.Removed, "cancel removal without applying any setting");
            Expect(Confirm(favorites, true, true) && submitted is { Removed: true } &&
                submitted.Pins.SequenceEqual(defaults.Pins), "explicit confirmation applies removal");
            var removed = new ShortcutEditor(Appearance.Default, favorites.Value, value => { submitted = value; return null; }, true);
            try
            {
                Click(removed.ClearPins);
                submitted = null;
                Expect(!Confirm(removed, false, false) && submitted == null, "confirm further removals on Apply");
                Expect(removed.TryApply(true) && submitted is { Removed: false }, "restore all without a removal prompt");
            }
            finally { removed.Close(); }
            var restored = new ShortcutEditor(Appearance.Default with { English = true, Dark = true }, favorites.Value,
                value => { submitted = value; return null; }, true, window => owner = window);
            try
            {
                Render(restored, "favorites-removed-dark", 390, 420);
                Expect(restored.Title == "Favorites" && restored.RemoveUnused.Content is "Restore all features" &&
                    restored.Downloads.Content is "Downloads",
                    "English recovery route is available after removal");
                var restoreEntry = ShortcutControl<CheckBox>(restored, Feature.Entry, "pin");
                Expect(AutomationProperties.GetHelpText(restoreEntry).Contains("Removed"), "removed item explains restoration");
                restoreEntry.IsChecked = true;
                restoreEntry.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Expect(restored.TryApply() && submitted is { Removed: true } && submitted.Enabled(Feature.Entry) &&
                    !submitted.Enabled(Feature.Recent), "restore just one feature without prompting or enabling others");
            }
            finally { restored.Close(); }
        }
        finally { favorites.Close(); }
    }
}
