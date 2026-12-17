using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task MoreGestureChecks(Desk panel, Action<FrameworkElement, string> snapshot)
    {
        var original = panel.Shortcuts;
        var draft = panel.Editor.Text;
        int edits = 0, commands = 0;
        void Commit(KeyMap map) => edits++;
        void Command(Feature f) => commands++;
        panel.HomeOrderChanged += Commit;
        panel.CommandRequested += Command;
        async Task<ContextMenu> Open()
        {
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var popup = panel.More.ContextMenu!;
            popup.UpdateLayout();
            return popup;
        }
        try
        {
            // Keep Save in the fifth slot. The second and fourth rows will be
            // moved out of the menu before the final ordinary-click check.
            var map = KeyMap.Default with
            {
                MoreOrder = [Feature.VoiceSettings, Feature.Scroll, Feature.Record, Feature.Appearance, Feature.Save, Feature.Search]
            };
            panel.Shortcuts = map;
            panel.UpdateShortcutHints();
            panel.Editor.Text = "synthetic note";
            panel.Editor.Select(1, 4);
            var menu = await Open();
            var drag = panel.MenuGesture!;
            MenuItem Row(int i) => (MenuItem)menu.Items[i];
            Point At(int i, double ratio = .5) => Row(i).TranslatePoint(new Point(52, Row(i).ActualHeight * ratio), menu);
            var before = map.MenuFeatures().ToArray();
            void Pick(int index, ModifierKeys keys)
            {
                drag.Press(Row(index), At(index), modifiers: keys);
                drag.Release(At(index));
            }
            bool Only(params int[] rows) => menu.Items.OfType<MenuItem>()
                .Select((row,index) => row.IsChecked == rows.Contains(index)).All(ok => ok);
            Pick(4, ModifierKeys.Control);
            Pick(1, ModifierKeys.Control);
            Expect(Only(1,4), "Ctrl selects separate menu rows without invoking commands");
            Pick(2, ModifierKeys.Shift);
            Expect(Only(1,2), "Shift replaces menu selection starting at the last Ctrl anchor");
            Pick(5, ModifierKeys.Control | ModifierKeys.Shift);
            Pick(3, ModifierKeys.Shift);
            Expect(Only(1,2,3), "repeated Shift clicks keep the same menu anchor");
            Pick(4, ModifierKeys.Control);
            Pick(5, ModifierKeys.Control | ModifierKeys.Shift);
            Expect(Only(1,2,3,4,5), "Ctrl+Shift appends a menu range");
            Pick(4, ModifierKeys.None);
            Row(4).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(Only() && menu.IsOpen && edits == 0 && commands == 0, "clearing a menu selection never runs Save");
            Row(2).IsEnabled = false;
            Pick(3, ModifierKeys.Shift);
            Expect(Only(3), "Shift with no remaining menu anchor selects just the target");
            Pick(1, ModifierKeys.Shift);
            Expect(Only(1,3), "a reverse Shift range cannot select disabled menu actions");
            Pick(4, ModifierKeys.None);
            Row(2).IsEnabled = true;
            Expect(Only() && menu.IsOpen && commands == 0, "clicking outside the selected rows only clears selection");
            Pick(1, ModifierKeys.Control);
            drag.Press(Row(3), At(3), modifiers: ModifierKeys.Shift);
            drag.Release(At(5));
            Expect(Only(1,2,3,4,5) && edits == 0 && commands == 0,
                "a Shift sweep extends from the click anchor without reordering the popup");
            Pick(1, ModifierKeys.None);
            drag.Press(Row(3), At(3));
            drag.Move(At(1));
            drag.Release(At(1));
            Expect(menu.IsOpen && Row(1).IsChecked && Row(2).IsChecked && Row(3).IsChecked &&
                !Row(0).IsChecked && !Row(4).IsChecked && edits == 0 && commands == 0,
                "sweeping up across More selects all crossed tools without running them");
            drag.Press(Row(2), At(2), modifiers: ModifierKeys.Control);
            drag.Release(At(2));
            Expect(!Row(2).IsChecked && Row(1).IsChecked && Row(3).IsChecked, "Ctrl-click removes only the middle tool");
            drag.Press(Row(3), At(3));
            drag.Move(At(5,.9));
            menu.UpdateLayout();
            var line = (Border)menu.Template.FindName("Insertion",menu);
            Expect(line.IsVisible && ((FrameworkElement)Row(1).Template.FindName("Selection",Row(1))).IsVisible,
                "the menu shows the whole selection and an insertion line");
            snapshot(menu,"more-group-drop");
            drag.Release(At(5,.9));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var reordered = new[] { before[0],before[2],before[4],before[5],before[1],before[3] }.Concat(before.Skip(6));
            Expect(menu.IsOpen && !line.IsVisible && edits == 1 && commands == 0 &&
                menu.Items.OfType<MenuItem>().Select(i => (Feature)i.Tag).SequenceEqual(reordered) &&
                panel.Shortcuts.MenuFeatures().SequenceEqual(reordered) && panel.Shortcuts.Pins.SequenceEqual(map.Pins),
                "a disjoint group moves once in menu order and the popup stays open");
            menu.IsOpen = false;
            menu = await Open();
            drag = panel.MenuGesture!;
            Expect((Feature)Row(4).Tag == before[1] && (Feature)Row(5).Tag == before[3] &&
                !menu.Items.OfType<MenuItem>().Any(i => i.IsChecked), "More reopens in saved order without stale checks");
            drag.Press(Row(4),At(4));
            drag.BeginSelection();
            drag.Release(At(5));
            drag.Press(Row(5),At(5));
            var point = panel.Mic.PointToScreen(new Point(6, 6));
            var target = menu.PointFromScreen(point);
            Expect(!new Rect(menu.RenderSize).Contains(target), "home target lies outside the popup");
            drag.Release(target);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(!menu.IsOpen && edits == 2 && commands == 0 && panel.Shortcuts.OnHome(before[1]) &&
                panel.Shortcuts.OnHome(before[3]) && panel.Shortcuts.Global().SequenceEqual(map.Global()) &&
                panel.Editor.Text == "synthetic note" && panel.Editor.SelectionStart == 1 && panel.Editor.SelectionLength == 4,
                "dropping a More selection on Home stars both tools and preserves text, selection and bindings");
            menu = await Open();
            drag = panel.MenuGesture!;
            drag.Press(Row(1),At(1),onIcon:true);
            drag.Move(At(3));
            menu.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu)!, 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            drag.Release(At(3));
            Expect(!menu.IsOpen && edits == 2 && commands == 0, "Escape cancels an in-menu drag and ignores a late release");
            menu = await Open();
            drag = panel.MenuGesture!;
            int save = menu.Items.OfType<MenuItem>().ToList().FindIndex(item => item.Tag is Feature.Save);
            var clicked = Row(save);
            drag.Press(clicked, At(save));
            drag.Release(At(save));
            clicked.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(!menu.IsOpen && commands == 1 && edits == 2 && panel.Editor.Text == "synthetic note",
                "an ordinary click dispatches once and a delayed click on a closed menu does nothing");
        }
        finally
        {
            if (panel.More.ContextMenu is { } menu) menu.IsOpen = false;
            panel.CommandRequested -= Command;
            panel.HomeOrderChanged -= Commit;
            panel.Editor.Text = draft;
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }
}
