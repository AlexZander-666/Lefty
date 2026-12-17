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
                var host = (FrameworkElement)editor.Content;
                host.Measure(new Size(390, 670));
                host.Arrange(new Rect(0, 0, 390, 670));
                host.UpdateLayout();
                Point At(Feature f)
                {
                    var row = editor.Rows.Children.OfType<DockPanel>().Single(r => Equals(r.Tag, f));
                    return row.TranslatePoint(new Point(80, row.ActualHeight / 2), editor.ListScroll);
                }
                Feature[] Checked() => editor.Rows.Children.OfType<DockPanel>()
                    .Where(r => ((CheckBox)r.Children[0]).IsChecked == true).Select(r => (Feature)r.Tag).ToArray();
                void Pick(Feature feature, ModifierKeys modifiers)
                {
                    Point origin = At(feature);
                    editor.PressRow(feature,origin,modifiers);
                    editor.ReleaseRows(origin);
                    host.UpdateLayout();
                }
                var beforeModifiers = editor.Value;
                Pick(original[1],ModifierKeys.None);
                Pick(original[4],ModifierKeys.Shift);
                Expect(Checked().SequenceEqual(original[1..5]), "Shift selects a range from a plain label click");
                Pick(original[0],ModifierKeys.Shift);
                Expect(Checked().SequenceEqual(original[..2]), "Shift shrinks and reverses a range from the same anchor");
                Pick(original[4],ModifierKeys.Control);
                Expect(Checked().SequenceEqual(new[] {original[0],original[1],original[4]}),
                    "Ctrl adds a nonadjacent row without activating its action");
                Pick(original[6],ModifierKeys.Control | ModifierKeys.Shift);
                Expect(Checked().SequenceEqual(original[..2].Concat(original[4..7])),
                    "Ctrl+Shift appends the range from the last Ctrl click");
                Pick(original[4],ModifierKeys.Control);
                Expect(Checked().SequenceEqual(original[..2].Concat(original[5..7])), "Ctrl toggles one row off");
                Pick(original[0],ModifierKeys.None);
                Expect(Checked().Length == 0 && editor.Value == beforeModifiers && editor.Apply.IsEnabled &&
                    editor.DoneSelecting.Visibility == Visibility.Collapsed, "plain click on a checked row only exits selection");
                Pick(original[2],ModifierKeys.Control);
                Pick(original[5],ModifierKeys.Control);
                Pick(original[3],ModifierKeys.None);
                Expect(Checked().Length == 0 && editor.Value == beforeModifiers && saved == null,
                    "plain click on an unchecked row exits without recording, starring or moving anything");
                // The same press must select rows rather than drop the anchor onto the last row.
                // Skip over rows in one event and reverse without releasing the button.
                var beforeHold = editor.Value;
                editor.PressRow(original[0], At(original[0]));
                editor.ReleaseRows(At(original[0]));
                Expect(Checked().Length == 0 && editor.Value == beforeHold,
                    "an ordinary label click does not enter selection or edit the command");
                editor.PressRow(original[1], At(original[1]));
                editor.HoldRow();
                host.UpdateLayout();
                editor.MoveHeldRows(At(original[4]));
                Expect(Checked().SequenceEqual(original[1..5]) && editor.DropMarker.Visibility == Visibility.Collapsed,
                    "left hold selects every crossed row without a drop marker");
                editor.MoveHeldRows(At(original[0]));
                Expect(Checked().SequenceEqual(original[..2]), "reversing a sweep contracts the range past its anchor");
                editor.ReleaseRows(At(original[3]));
                Expect(Checked().SequenceEqual(original[1..4]) && RowsOf(editor).SequenceEqual(original) &&
                    editor.Value == beforeHold && saved == null,
                    "release samples the final row without changing order, groups or shortcuts");
                Expect(editor.DoneSelecting.ContentTemplate != null && editor.SelectedCount.Text == "3" &&
                    editor.SelectedCount.Visibility == Visibility.Visible &&
                    AutomationProperties.GetName(editor.DoneSelecting) == "完成 (3)",
                    "the selection icon preserves the visible and spoken selection count");
                Expect(At(original[6]).Y < editor.ListScroll.ViewportHeight,
                    "both group headings and the target of the second sweep fit in the fixture");
                editor.PressRow(original[5], At(original[5]));
                editor.MoveHeldRows(At(original[6]));
                editor.ReleaseRows(At(original[6]));
                Expect(Checked().SequenceEqual(original[1..4].Concat(original[5..7])),
                    "a second sweep from an unchecked row adds a disjoint range");
                editor.EndSelection();
                host.UpdateLayout();
                editor.PressRow(original[0], At(original[0]));
                var edge = new Point(80, editor.ListScroll.ActualHeight + 30);
                editor.MoveHeldRows(edge);
                int firstPage = Checked().Length;
                editor.ListScroll.ScrollToBottom();
                host.UpdateLayout();
                editor.ReleaseRows(edge);
                Expect(firstPage > 1 && firstPage < original.Length && Checked().SequenceEqual(original) &&
                    editor.Value == beforeHold, "dragging past the viewport selects only rows reached while scrolling");
                editor.ListScroll.ScrollToTop();
                editor.Filter.Text = "Ctrl+Shift+";
                host.UpdateLayout();
                var sweepRows = editor.Rows.Children.OfType<DockPanel>().Where(r => r.Visibility == Visibility.Visible)
                    .Select(r => (Feature)r.Tag).ToArray();
                Pick(sweepRows[3],ModifierKeys.Shift);
                Expect(Checked().SequenceEqual(new[] {sweepRows[3]}), "filtering discards the earlier selection anchor");
                Pick(sweepRows[0],ModifierKeys.Shift);
                Expect(Checked().SequenceEqual(sweepRows[..4]), "Shift includes visible matches only, skipping filtered rows and dividers");
                editor.EndSelection();
                host.UpdateLayout();
                editor.PressRow(sweepRows[2], At(sweepRows[2]));
                editor.MoveHeldRows(At(sweepRows[0]));
                Expect(Checked().SequenceEqual(sweepRows[..3]), "reverse sweeps skip filtered rows and section labels");
                editor.EndSelection();
                editor.ReleaseRows(At(sweepRows[1]));
                Expect(Checked().Length == 0 && editor.Value == beforeHold, "late button-up cannot commit a cancelled sweep");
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
                // A new drag on a checked row keeps the original sorting gesture.
                editor.ListScroll.ScrollToBottom();
                host.UpdateLayout();
                editor.PressRow(selected[0], At(selected[0]));
                var top = new Point(80, 1);
                editor.MoveHeldRows(top);
                editor.ListScroll.ScrollToTop();
                host.UpdateLayout();
                editor.ReleaseRows(top);
                Expect(RowsOf(editor).Take(2).SequenceEqual(selected),
                    "drag the checked rows together back to the start after releasing a selection");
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
