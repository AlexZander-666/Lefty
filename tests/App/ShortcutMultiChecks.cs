using System;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    internal static void CheckShortcutMulti()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static Feature[] RowsOf(ShortcutEditor window) => window.Rows.Children.OfType<DockPanel>()
            .Select(row => (Feature)row.Tag).ToArray();
        static CheckBox[] Boxes(ShortcutEditor window) => window.Rows.Children.OfType<DockPanel>()
            .SelectMany(row => row.Children.OfType<CheckBox>()).ToArray();
#if LEFTY_LITE
        // Full and Lite read the same profile. Neither ordering page may delete a parked row.
        var spare = new Chord(Key.F7, ModifierKeys.Alt);
        foreach (var binding in new Chord[][] { [spare], [], [KeyMap.Default.Save] })
        {
            var custom = KeyMap.Default.WithKeys(Feature.Translate, binding)
                .WithKeys(Feature.Search, [new(Key.F8, ModifierKeys.Alt)]) with
            {
                Favorites = binding.Length == 0 ? [Feature.Scan, Feature.Voice] : [Feature.Scan, Feature.Translate, Feature.Voice],
                ShortcutOrder = [Feature.Entry, Feature.Translate, Feature.Save],
                FavoriteOrder = [Feature.Scan, Feature.Voice, Feature.Translate, Feature.Appearance]
            };
            if (binding.Contains(KeyMap.Default.Save))
                custom = custom.WithKeys(Feature.Save, KeyMap.Default.KeysFor(Feature.FileSearch))
                    .WithKeys(Feature.FileSearch, [spare]);
            var lite = new ShortcutEditor(Appearance.Default, custom, _ => null);
            try
            {
                lite.ToggleRow(Feature.Entry);
                lite.MoveSelection(Features.All.Length);
                Expect(RowsOf(lite)[^1] == Feature.Entry && !RowsOf(lite).Contains(Feature.Translate) &&
                    lite.Value.ShortcutOrder?[1] == Feature.Translate,
                    "Lite moves active hotkeys around the stored Full translation slot");
                lite.EndSelection();
                Click(lite.Reset);
                Expect(lite.Value.Valid && lite.Value.KeysFor(Feature.Translate).SequenceEqual(binding) &&
                    lite.Value.KeysFor(Feature.Search).SequenceEqual(KeyMap.Default.KeysFor(Feature.Search)) &&
                    lite.Value.KeysFor(Feature.Save).SequenceEqual(custom.KeysFor(Feature.Save)) &&
                    lite.Value.KeysFor(Feature.FileSearch).SequenceEqual(custom.KeysFor(Feature.FileSearch)) &&
                    lite.Value.Favorites!.SequenceEqual(custom.Favorites!) && lite.Value.ShortcutOrder?[1] == Feature.Translate,
                    "resetting Lite keys keeps the Full binding, explicit clear, favorite membership and position");
                Click(lite.PinsPage);
                lite.ToggleRow(Feature.Appearance);
                lite.MoveSelection(Features.All.Length);
                Expect(RowsOf(lite)[^1] == Feature.Appearance && !RowsOf(lite).Contains(Feature.Translate) &&
                    lite.Value.FavoriteOrder?[2] == Feature.Translate,
                    "Lite moves active favorites around the stored Full translation slot");
                lite.EndSelection();
                Click(lite.Reset);
                Expect(lite.TryApply() && lite.Value.FavoriteOrder?[2] == Feature.Translate &&
                    lite.Value.KeysFor(Feature.Translate).SequenceEqual(binding) &&
                    lite.Value.Favorites!.Contains(Feature.Translate) == custom.Favorites!.Contains(Feature.Translate),
                    "resetting Lite favorites preserves the dormant translation row and key");
            }
            finally { lite.Close(); }
        }
#endif
        var initial = KeyMap.Default.WithPins([Feature.Scan, Feature.Voice, Feature.Translate])
            .WithKeys(Feature.Search, [new(Key.F7, ModifierKeys.Alt)]);
        KeyMap? saved = null;
        var editor = new ShortcutEditor(Appearance.Default, initial, value => { saved = value; return null; });
        try
        {
            foreach (bool pins in new[] { false, true })
            {
                if (pins) Click(editor.PinsPage);
                var original = RowsOf(editor);
                Expect(editor.FindName("FileNotice") == null && editor.Rows.Children.OfType<DockPanel>().All(row =>
                {
                    var f = (Feature)row.Tag;
                    var info = row.Children.OfType<DockPanel>().Single();
                    var contents = info.Children.OfType<WrapPanel>().Single();
                    return info.Children.Count == 2 && contents.Children.OfType<Viewbox>().Single().Child is TextBlock label &&
                        label.Text == Features.Name(f, false) && label.TextWrapping == TextWrapping.NoWrap &&
                        contents.Children.OfType<TextBlock>().All(t => t.Text == editor.Value.Hint(f)) &&
                        info.ToolTip == null && AutomationProperties.GetHelpText(info).Contains(Features.Description(f, false)) &&
                        AutomationProperties.GetHelpText(info).Contains(Features.Scope(f, false));
                }), "both pages keep descriptions in screen reader help only");
                Expect(Boxes(editor).Length == Features.All.Length && Boxes(editor).All(box => box.Visibility == Visibility.Collapsed),
                    "neither page shows selection boxes before a hold");
                if (pins)
                    Expect(editor.Title == "好喜欢" && editor.Rows.Children.OfType<Border>().Count() == 2,
                        "My Faves separates starred and other commands");
                else Expect(editor.Title == "一键搞定", "the hotkey tab uses the display name");
                foreach (var (feature, aliases) in new[]
                {
                    (Feature.Favorites, new[] { "好喜欢", "My Faves", "功能", "常用功能", "Favorites", "Features" }),
                    (Feature.Shortcuts, new[] { "一键搞定", "Hotkeys", "快捷键", "Shortcuts", "keyboard shortcuts" }),
                    (Feature.Scan, new[] { "截图", "capture" }),
                    (Feature.Save, new[] { "保存", "Save", "保存并复制", "存好顺便抄", "Save & Copy" }),
                    (Feature.Desk, new[] { "闪现", "Peekaboo", "开工收工", "Clock In / Out" }),
                    (Feature.Entry, new[] { Features.Scope(Feature.Entry, false), Features.Scope(Feature.Entry, true) }),
                    (Feature.Voice, new[] { "语音转文字", "听写", "语音输入" }),
                    (Feature.Translate, new[] { "翻译", "中英互译" }),
                    (Feature.FileSearch, new[] { "找个东西", "上哪儿找去", "查找文件", "Find files" }),
                    (Feature.Uninstall, new[] { "卸载软件", "Uninstall software" })
                })
                {
                    bool expected = feature != Feature.Translate || Features.TranslationAvailable;
                    bool matches = aliases.Append(Features.Name(feature, false)).Append(Features.Name(feature, true)).All(alias =>
                    {
                        editor.Filter.Text = alias;
                        return editor.Rows.Children.OfType<DockPanel>().Any(r => Equals(r.Tag, feature) &&
                            r.Visibility == Visibility.Visible) == expected;
                    });
                    Expect(matches, $"settings search shows {feature} by name and alias only when installed");
                }
                editor.Filter.Clear();
                // Choose nonadjacent items in reverse order. A move preserves their display order.
                var selected = pins ? new[] { Feature.Appearance, Feature.Search } : new[] { original[0], original[^1] };
                editor.ToggleRow(selected[1]);
                editor.ToggleRow(selected[0]);
                Expect(Boxes(editor).Count(box => box.IsChecked == true && box.Visibility == Visibility.Visible) == 2,
                    "selection boxes reflect multi-selection independently of stars");
                editor.MoveSelection(original.Length);
                var down = RowsOf(editor);
                Expect(down.SequenceEqual(original.Except(selected).Concat(selected)) &&
                    editor.Value.Pins.SequenceEqual(initial.Pins) &&
                    Features.All.All(f => editor.Value.KeysFor(f).SequenceEqual(initial.KeysFor(f))),
                    "move disjoint rows to the bottom in display order without changing commands");
                editor.MoveSelection(0, pins);
                Expect(RowsOf(editor).Take(2).SequenceEqual(selected),
                    "move the selected group back to the start");
                if (pins)
                {
                    Expect(editor.Value.Pins.SequenceEqual(selected.Concat(initial.Pins)),
                        "crossing the divider into favorites stars both rows in order");
                    editor.MoveSelection(original.Length);
                    Expect(editor.Value.Pins.SequenceEqual(initial.Pins), "moving back removes only the moved stars");
                    editor.EndSelection();
                    editor.ToggleRow(Feature.StartTyping);
                    editor.MoveSelection(0, true);
                    Expect(editor.Value.Pins.Contains(Feature.Simulate), "group moves maintain paired confirmation actions");
                    editor.MoveSelection(original.Length);
                    Expect(!editor.Value.Pins.Contains(Feature.Simulate), "moving out preserves the same dependency rules");
                }
                editor.EndSelection();
                editor.Filter.Text = "Ctrl+";
                var filtered = editor.Rows.Children.OfType<DockPanel>().Where(row => row.Visibility == Visibility.Visible)
                    .Select(row => (Feature)row.Tag).ToArray();
                var before = RowsOf(editor);
                var start = pins ? filtered.Count(initial.Pins.Contains) : 0;
                editor.ToggleRow(filtered[^1]);
                editor.MoveSelection(start);
                editor.Filter.Clear();
                var after = RowsOf(editor);
                Expect(after[Array.IndexOf(before, filtered[start])] == filtered[^1] &&
                    !before.Where((f, i) => !filtered.Contains(f) && after[i] != f).Any() &&
                    Boxes(editor).All(b => b.Visibility == Visibility.Collapsed),
                    "filtered moves preserve hidden slots and clearing the filter ends selection");
                if (pins)
                    Expect(editor.Value.Pins.SequenceEqual(initial.Pins), "sorting within a group keeps all stars");
            }
            Expect(saved == null && editor.TryApply() && saved != null, "only Apply commits both list orders");
            var restored = JsonSerializer.Deserialize<KeyMap>(JsonSerializer.Serialize(saved))!;
            var reopened = new ShortcutEditor(Appearance.Default, restored, _ => throw new InvalidOperationException());
            try
            {
                Expect(RowsOf(reopened).SequenceEqual(saved!.ShortcutOrder!), "shortcut order survives reload");
                Click(reopened.PinsPage);
                Expect(RowsOf(reopened).SequenceEqual(saved.FavoriteOrder!), "favorite order survives reload independently");
                reopened.ToggleRow(RowsOf(reopened)[0]);
                reopened.MoveSelection(RowsOf(reopened).Length);
                Click(reopened.Cancel);
                Expect(reopened.Value == restored, "Cancel discards pending list edits");
            }
            finally { if (reopened.IsVisible) reopened.Close(); }
        }
        finally { editor.Close(); }
    }
}
