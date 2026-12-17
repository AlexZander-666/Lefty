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
        static bool Symbol(Button button) => button.ContentTemplate != null && button.ToolTip is string { Length: > 0 } label &&
            AutomationProperties.GetName(button) == label;
        static bool FeatureTab(Button button, Feature tool) => Symbol(button) &&
            button.ContentTemplate.LoadContent() is System.Windows.Shapes.Path path && path.Data == FeatureIcons.For(tool);
        void Render(ShortcutEditor editor, string name, double width, double height, Feature? capture = null)
        {
            var view = (FrameworkElement)editor.Content;
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            if (capture is { } feature) Click(KeyButton(editor, feature));
            view.UpdateLayout();
            Expect(editor.Rows.Children.OfType<DockPanel>().Count() == (name.StartsWith("favorites") ? Features.All.Count(Features.CanPin) : Features.All.Length) &&
                editor.Rows.ActualWidth > 240 &&
                editor.Filter.ActualWidth >= width - 105 &&
                editor.Apply.ActualWidth > 50 && editor.Apply.TranslatePoint(new Point(), view).Y < height - 30,
                "shortcut layout " + name);
            var header = editor.MoveArea;
            Expect(FeatureTab(editor.KeysPage,Feature.Shortcuts) && FeatureTab(editor.PinsPage,Feature.Favorites) &&
                editor.KeysPage.Background != editor.PinsPage.Background,
                "both settings tabs use their own vector and highlight only the current page " + name);
            var top = header.TranslatePoint(new Point(), view);
            var aboveTabs = VisualTreeHelper.HitTest(view, new Point(width / 2, top.Y + 5))?.VisualHit;
            var besideTabs = VisualTreeHelper.HitTest(view, new Point(view.ActualWidth - 8, top.Y + 26))?.VisualHit;
            var listTop = editor.ListScroll.TranslatePoint(new Point(), view).Y;
            var filterBottom = editor.Filter.TranslatePoint(new Point(0, editor.Filter.ActualHeight), view).Y;
            Expect((editor.Message.Text.Length != 0 || editor.Message.Visibility == Visibility.Collapsed) &&
                listTop - filterBottom is >= 0 and < 14, "no reserved instructions under either tab " + name);
            Expect(editor.FindName("SelectionHint") == null && top.Y <= 14 && top.X <= 14 &&
                header.ActualWidth >= width - 30 &&
                aboveTabs == header && besideTabs == header &&
                editor.Filter.TranslatePoint(new Point(), view).Y >= top.Y + header.ActualHeight - 1,
                $"full-width draggable header {name} {top} {header.RenderSize}");
            if (snapshots == null) return;
            var image = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create(Path.Combine(snapshots, name + ".png"));
            encoder.Save(output);
        }

        int calls = 0;
        double offset = 0;
        for (int i = 0; i < 8; i++) offset = WheelScroll.Destination(offset, -15, 3, 300, 500);
        Expect(offset == WheelScroll.Destination(0, -120, 3, 300, 500) && offset == 48 &&
            WheelScroll.Destination(offset, 240, 3, 300, 500) == 0 &&
            WheelScroll.Destination(offset, -240, -1, 300, 500) == 500,
            "precision wheels, multi-detent input and page settings preserve bounded pixel distances");
        var defaults = KeyMap.Default;
        Expect(defaults.Valid && defaults.Entry.ToString() == "Ctrl+1" && defaults.Recent.ToString() == "Ctrl+2" &&
            defaults.Desk.ToString() == "Ctrl+3" && defaults.Scan.ToString() == "Ctrl+4" &&
            defaults.Save.ToString() == "Ctrl+S" &&
            defaults.Simulate.ToString() == "Ctrl+5" && Features.All.All(f => defaults.KeysFor(f) is [var c] &&
                (c.Modifiers == ModifierKeys.Control || c.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) &&
                (f == Feature.Trick ? c == new Chord(Key.Space, ModifierKeys.Control) :
                    "QWERTASDFGZXCVB12345".Contains(c.ToString().Last()))) &&
            Features.All.SelectMany(defaults.KeysFor).Distinct().Count() == Features.All.Length,
            "every available command has a distinct, single left-hand shortcut");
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
            Expect(Symbol(editor.KeysPage) && Symbol(editor.PinsPage) && Symbol(editor.Reset) &&
                Symbol(editor.Cancel) && Symbol(editor.Apply) && Symbol(editor.ClearFilter) &&
                Symbol(KeyButton(editor,Feature.Simulate,"remove0")) &&
                KeyButton(editor,Feature.Simulate) is { Content: "Ctrl+5", ContentTemplate: null },
                "shortcut icons expose their action names and preserve readable key labels");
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
            foreach (var key in new[] { Key.H, Key.J, Key.F })
            {
                Start(Feature.Entry);
                editor.Record(key, ModifierKeys.Control);
                Expect(editor.Apply.IsEnabled && editor.Value.Entry == new Chord(key, ModifierKeys.Control),
                    "inactive target bindings leave the global shortcut available " + key);
            }
            foreach (var key in new[] { Key.D5, Key.R, Key.W, Key.D, Key.Q })
            {
                Start(Feature.Entry);
                editor.Record(key, ModifierKeys.Control);
                if (key == Key.Q && !Features.TranslationAvailable)
                {
                    Expect(editor.Apply.IsEnabled && editor.Value.Valid && editor.Value.Entry == new Chord(Key.Q,ModifierKeys.Control),
                        "Lite frees Ctrl+Q for an explicit shortcut without displaying a translation command");
                    continue;
                }
                Expect(editor.Message.Text.Contains(new Chord(key,ModifierKeys.Control).ToString()) && !editor.Apply.IsEnabled,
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
            static bool SingleBindingRow(DockPanel row)
            {
                var controls = row.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<Button>()).ToArray();
                return controls.Count(b => b.Tag is "bind0") == 1 &&
                    controls.All(b => b.Tag is "bind0" or "remove0") &&
                    !row.Children.OfType<Button>().Any(b => b.Tag is "add");
            }
            Expect(editor.Rows.Children.OfType<DockPanel>().All(SingleBindingRow),
                "each action exposes exactly one binding and no add button");
            Start(entry);
            editor.Record(Key.F1, ModifierKeys.Control);
            Expect(editor.Value.KeysFor(entry).Single() == new Chord(Key.F1, ModifierKeys.Control) &&
                !editor.Value.Registrations().Any(r => r.Hotkey == defaults.Entry),
                "reassigning an action replaces its previous global shortcut");
            Start(entry);
            editor.Record(Key.NumPad9, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            Expect(editor.Value.KeysFor(entry).Single().Key == Key.NumPad9 && editor.Apply.IsEnabled,
                "a multi-modifier chord is one replacement, not an additional binding");
            Render(editor, "shortcuts-replaced", 390, 450);
            editor.Filter.Text = "numpad9";
            Expect(editor.Rows.Children.Cast<FrameworkElement>().Count(row => row.Visibility == Visibility.Visible) == 1,
                "find an action by its replacement shortcut");
            Click(KeyButton(editor, entry, "remove0"));
            Expect(editor.Value.KeysFor(entry).Length == 0 && editor.NoResults.Visibility == Visibility.Visible,
                "clearing the only binding refreshes a hotkey filter");
            editor.Filter.Clear();
            Expect(KeyButton(editor, entry).Content is "设置快捷键" && Symbol(KeyButton(editor,entry)),
                "a cleared action offers one assignment button");
            Start(entry);
            Expect(KeyButton(editor,entry) is { ContentTemplate: null, Content: "按下组合键…" } &&
                KeyButton(editor,entry).ToolTip as string == AutomationProperties.GetName(KeyButton(editor, entry)) &&
                editor.Record(Key.Escape, ModifierKeys.None) && Symbol(KeyButton(editor,entry)) &&
                ((string)KeyButton(editor,entry).ToolTip).Contains("设置快捷键"),
                "recording temporarily replaces the assignment icon and restores it on Escape");
            Start(entry);
            editor.Record(Key.F1, ModifierKeys.Control);
            Start(entry);
            editor.Record(Key.Delete, ModifierKeys.None);
            Expect(editor.Value.KeysFor(entry).Length == 0 && editor.Apply.IsEnabled, "Delete clears the assigned shortcut");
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

        var visible = new ShortcutEditor(Appearance.Default, defaults, _ => "快捷键已被占用，请更换 Ctrl+5");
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
            CheckWarning(() => visible.TryApply(), "Ctrl+5");
            Expect(visible.IsVisible && visible.Apply.IsEnabled, "occupied key warning leaves the map editable");
        }
        finally { visible.Close(); }

        foreach (bool dark in new[] { true, false })
        {
            var style = Appearance.Default with { English = true, Dark = dark, Ivory = !dark };
            var other = new ShortcutEditor(style, initial, _ => { calls++; return null; });
            Render(other, dark ? "shortcuts-dark" : "shortcuts-gray", dark ? 390 : other.Width, dark ? 390 : other.Height, Feature.Simulate);
            Expect(other.Title == "Hotkeys" && other.KeysPage.ToolTip is "Hotkeys" &&
                Symbol(other.KeysPage) && Symbol(other.PinsPage) && Symbol(other.Apply) && Symbol(other.Cancel) &&
                AutomationProperties.GetHelpText(other.KeysPage).StartsWith("Select an action") &&
                (string)other.Apply.Content == "Apply" && (string)other.Cancel.Content == "Cancel" &&
                (string)other.Reset.Content == "Reset to defaults" && other.Message.Text.Length == 0 &&
                AutomationProperties.GetName(KeyButton(other, Feature.Simulate)).Contains("Press keys"),
                "English shortcut actions, recording prompt and accessibility label");
            if (dark)
            {
                other.ToggleRow(Feature.Desk);
                other.ToggleRow(Feature.Scan);
                Render(other, "shortcuts-multi-dark", 390, 420);
                Expect(other.DoneSelecting.Visibility == Visibility.Visible && Symbol(other.DoneSelecting) &&
                    other.DoneSelecting.ToolTip is "Done (2)" && other.Apply.IsEnabled,
                    "multi-selection ends shortcut recording without changing bindings");
                Click(other.DoneSelecting);
            }
            Click(other.Cancel);
            Expect(calls == 2, "cancel discards shortcuts without registration");
        }

        var pins = new[] { Feature.Entry, Feature.Recent };
        var favorites = new ShortcutEditor(Appearance.Default, initial.WithPins(pins), value => { submitted = value; return null; }, true);
        try
        {
            Render(favorites, "favorites", favorites.Width, favorites.Height);
            Expect(Symbol(favorites.ClearPins) && Symbol(favorites.RemoveUnused) &&
                favorites.RemoveUnused.ToolTip is "移除不常用", "favorites symbols distinguish clearing stars from removal");
            Click(ShortcutControl<Button>(favorites, pins[1], "up"));
            Expect(favorites.Value.Pins.SequenceEqual(pins.Reverse()), "change favorite order");
            Click(favorites.ClearPins);
            Expect(!favorites.Value.Pins.Any() && favorites.Value.Entry == initial.Entry, "empty favorites preserve shortcuts");
            Click(ShortcutControl<Button>(favorites, pins[0], "pin"));
            Expect(favorites.Value.Pins.SequenceEqual(new[] { pins[0] }), "re-add a removed favorite");
            void ToggleTyping(bool enabled)
            {
                Click(ShortcutControl<Button>(favorites, Feature.StartTyping, "pin"));
                Expect(favorites.Value.Pins.Contains(Feature.Simulate) == enabled &&
                    ShortcutControl<Button>(favorites, Feature.Simulate, "pin").Content is string mark && mark == (enabled ? "★" : "☆"),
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
                Expect(warning == "未标星的功能和快捷键会停用，并卸载对应独立组件。是否继续？", "explicit removal warning");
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
            var reduced = favorites.Value.WithPins([Feature.Voice, Feature.Scan]);
            var restored = new ShortcutEditor(Appearance.Default with { English = true, Dark = true }, reduced,
                value => { submitted = value; return null; }, true);
            try
            {
                Render(restored, "favorites-removed-dark", 390, 420);
                Expect(restored.Title == "My Faves" && restored.RemoveUnused.Content is "Restore all features" &&
                    restored.RemoveUnused.IsEnabled && Symbol(restored.RemoveUnused) &&
                    restored.RemoveUnused.ToolTip is "Restore all features",
                    "English recovery route is available after removal");
                restored.ToggleRow(Feature.Voice);
                restored.ToggleRow(Feature.Scan);
                Render(restored, "favorites-multi-dark", 390, 420);
                var voice = restored.Rows.Children.OfType<DockPanel>().Single(row => row.Tag is Feature.Voice);
                var shortcut = voice.Children.OfType<DockPanel>().Single().Children.OfType<WrapPanel>().Single()
                    .Children.OfType<TextBlock>().Single(t => t.Text == "Ctrl+W");
                Expect(shortcut.TextWrapping == TextWrapping.NoWrap && shortcut.ActualWidth >= 40 &&
                    shortcut.ActualHeight < 25, "a narrow multi-select row keeps Ctrl+W together");
                Click(restored.DoneSelecting);
                var restoreEntry = ShortcutControl<Button>(restored, Feature.Entry, "pin");
                Expect(AutomationProperties.GetHelpText(restoreEntry).Contains("Removed"), "removed item explains restoration");
                Click(restoreEntry);
                Expect(restored.TryApply() && submitted is { Removed: true } && submitted.Enabled(Feature.Entry) &&
                    !submitted.Enabled(Feature.Recent), "restore just one feature without prompting or enabling others");
            }
            finally { restored.Close(); }
        }
        finally { favorites.Close(); }
        CheckModelessSettings();
    }

    private static void CheckModelessSettings()
    {
        var desk = new Desk();
        string? copied = null;
        var session = new DesktopSession(AppearanceProfile.Default, desk, text => copied = text);
        try
        {
            desk.Reveal();
            desk.Editor.Text = "draft";
            static void Edit(FrameworkElement source, int command) =>
                ((MenuItem)source.ContextMenu.Items[command]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Edit(desk.FindFilesButton, 1);
            var settings = Application.Current.Windows.OfType<ShortcutEditor>().Single(w => w.IsVisible);
            Expect(desk.IsVisible && desk.IsEnabled && !desk.IsModal && settings.Title == Features.Name(Feature.Shortcuts, false) &&
                !settings.Apply.IsEnabled && settings.Record(Key.Escape, ModifierKeys.None),
                "right-click shortcut action starts recording without launching the tool or disabling Home");
            ShortcutControl<Button>(settings, Feature.Entry, "bind0").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            session.DispatchShortcut(session.Map.Registrations().Single(k => k.Action == Feature.Entry).Id);
            Expect(settings.Apply.IsEnabled && desk.IsVisible && !Application.Current.Windows.OfType<Quick>().Any(q => q.IsVisible),
                "recording a registered hotkey cannot launch its tool");
            session.TrayClick(System.Windows.Forms.MouseButtons.Left);
            desk.Editor.AppendText("!");
            desk.RunFeature(Feature.Favorites);
            Expect(Application.Current.Windows.OfType<ShortcutEditor>().Single(w => w.IsVisible) == settings &&
                settings.Title == Features.Name(Feature.Favorites, false) && desk.IsVisible && desk.IsEnabled,
                "favorites switches pages in the same window without hiding Home");
            ShortcutControl<Button>(settings, Feature.Search, "pin").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(desk.HandleKey(Key.S, ModifierKeys.Control) && copied == "draft!" &&
                desk.Shortcuts.OnHome(Feature.Search) && !settings.Value.OnHome(Feature.Search),
                "Home accepts text and Save while favorites edits remain pending");
            var row = settings.Rows.Children.OfType<DockPanel>().Single(r => r.Tag is Feature.FileSearch);
            Edit(row, 0);
            var rename = Application.Current.Windows.OfType<FeatureRename>().Single(w => w.IsVisible);
            rename.Field.Text = "定位文档";
            rename.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(session.Map.Label(Feature.FileSearch, false) == "定位文档" &&
                desk.FindFilesButton.ToolTip is "定位文档  Ctrl+G" && !settings.Value.OnHome(Feature.Search),
                "renaming updates the live toolbar without committing pending stars");
            settings.Filter.Text = Features.DefaultName(Feature.FileSearch, false);
            var match = settings.Rows.Children.OfType<DockPanel>().Single(r => r.Tag is Feature.FileSearch);
            Expect(match.Visibility == Visibility.Visible, "the original name remains searchable");
            Edit(match, 1);
            Expect(!settings.Apply.IsEnabled && settings.Filter.Text == "" &&
                settings.Record(Key.Escape, ModifierKeys.None), "favorites context action jumps directly to shortcut recording");
            settings.SyncLayout(session.Map.PlaceOnHome(Feature.Record, true));
            Expect(settings.Value.OnHome(Feature.Record) && !settings.Value.OnHome(Feature.Search),
                "home placement merges with pending favorite changes");
            settings.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!settings.IsVisible && session.Map.OnHome(Feature.Search) && !session.Map.OnHome(Feature.Record) &&
                session.Map.Label(Feature.FileSearch, false) == "定位文档" && desk.IsVisible,
                "cancel keeps the workspace and the saved name, but discards pending favorites");
        }
        finally { session.Dispose(); desk.Close(); }
    }
}
