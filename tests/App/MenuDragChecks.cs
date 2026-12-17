using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckMenuDrag(Desk panel)
    {
        var original = panel.Shortcuts;
        string draft = panel.Editor.Text;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        Point Center(FrameworkElement item) =>
            item.TranslatePoint(new Point(item.ActualWidth / 2, item.ActualHeight / 2), panel);
        async Task Layout()
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
        }
        async Task DropOn(Button button, Button destination)
        {
            panel.PressHomeIcon((Panel)button.Parent, Center(button));
            panel.BeginHomeReorder();
            var target = Center(destination);
            Expect(panel.MoveHomeIcon(target) && panel.ReleaseHomeIcon(target), "drag a home icon to the target");
            await Layout();
        }
        Feature[] Menu()
        {
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = panel.More.ContextMenu!;
            try { return menu.Items.OfType<MenuItem>().Select(item => (Feature)item.Tag).ToArray(); }
            finally { menu.IsOpen = false; }
        }
        Button VoiceSettings() => panel.Favorites.Children.OfType<Button>()
            .Single(b => b.IsVisible && b.Tag is Feature.VoiceSettings);
        try
        {
            // These gesture fixtures explicitly group two or three buttons on the lower bar.
            panel.Shortcuts = KeyMap.Default.WithPins([Feature.Voice, Feature.Scan]).WithRemoval(true) with
            {
                InHeader = new() { [Feature.Voice] = false }
            };
            panel.UpdateShortcutHints();
            await Layout();
            var blank = panel.Favorites.TranslatePoint(new Point(panel.Favorites.ActualWidth - 2, 2), panel);
            var end = panel.Mic.TranslatePoint(new Point(2, panel.Mic.ActualHeight - 2), panel);
            panel.PressHomeIcon(panel.Favorites, blank);
            Expect(panel.MoveHomeIcon(end) && panel.ReleaseHomeIcon(end),
                "dragging from empty toolbar space selects a group");
            int edits = 0;
            void Saved(KeyMap _) => edits++;
            panel.HomeOrderChanged += Saved;
            try { await DropOn(panel.Scan, panel.More); }
            finally { panel.HomeOrderChanged -= Saved; }
            Expect(edits == 1 && panel.Shortcuts.Pins.Length == 0 && panel.Shortcuts.Enabled(Feature.Scan) &&
                panel.Shortcuts.Enabled(Feature.Voice) && Menu().Order().SequenceEqual(new[] { Feature.Scan, Feature.Voice }) &&
                panel.Editor.Text == draft && !panel.Voice.Active && !panel.IsModal,
                "one group drop clears both stars and keeps the installed commands without activating them");
            await Layout();
            panel.BeginMenuDrag([Feature.Entry, Feature.CopyNote, Feature.Simulate], Center(panel.More));
            Expect(!panel.ReleaseHomeIcon(Center(panel.DraftBox)) && !panel.HomeCanvas.IsMouseCaptured,
                "removed and contextual menu rows alone cannot begin a drag");
            panel.BeginMenuDrag([Feature.Scan, Feature.Entry, Feature.Voice], Center(panel.More));
            Expect(panel.ReleaseHomeIcon(Center(panel.DraftBox)) &&
                panel.Shortcuts.Pins.SequenceEqual(new[] { Feature.Scan, Feature.Voice }) &&
                !panel.Shortcuts.Enabled(Feature.Entry) && !panel.Voice.Active && !panel.IsModal,
                "dragged tools return from a reduced menu without reviving a stale removed command");
            var group = KeyMap.Default.WithPins([Feature.Voice, Feature.Scan, Feature.Search,
                Feature.FileSearch, Feature.Pin, Feature.StartTyping, Feature.Simulate]) with
            {
                InHeader = new() { [Feature.Voice] = false, [Feature.StartTyping] = true }
            };
            panel.Shortcuts = group;
            panel.UpdateShortcutHints();
            panel.Editor.Text = "group selection";
            panel.Editor.Select(2, 6);
            await Layout();
            void Sweep(Button from, Button to)
            {
                panel.PressHomeIcon((Panel)from.Parent, Center(from));
                panel.BeginHomeSelection();
                Expect(panel.MoveHomeIcon(Center(to)) && panel.ReleaseHomeIcon(Center(to)) &&
                    Selector.GetIsSelected(from) && Selector.GetIsSelected(to) &&
                    !Selector.GetIsSelected(panel.More) && !Selector.GetIsSelected(panel.FoldButton),
                    "a long press selects icons without including fixed buttons");
            }
            bool ClickTool(Button button, ModifierKeys keys)
            {
                panel.PressHomeIcon((Panel)button.Parent, Center(button), keys);
                return panel.ReleaseHomeIcon(Center(button));
            }
            panel.HomeOrderChanged += Saved;
            try
            {
                edits = 0;
                bool pinned = panel.Topmost;
                Expect(ClickTool(panel.WebSearch, ModifierKeys.Control) && ClickTool(panel.Mic, ModifierKeys.Control) &&
                    Selector.GetIsSelected(panel.WebSearch) && Selector.GetIsSelected(panel.Mic) &&
                    !Selector.GetIsSelected(panel.Scan) && !panel.Voice.Active, "Ctrl selects nonadjacent home tools");
                Expect(ClickTool(panel.Scan, ModifierKeys.Shift) && Selector.GetIsSelected(panel.Mic) &&
                    Selector.GetIsSelected(panel.Scan) && !Selector.GetIsSelected(panel.WebSearch),
                    "Shift replaces the home selection from the last Ctrl anchor");
                Expect(ClickTool(panel.Pin, ModifierKeys.Control | ModifierKeys.Shift) &&
                    Selector.GetIsSelected(panel.Pin) && Selector.GetIsSelected(panel.Simulate) &&
                    Selector.GetIsSelected(panel.Mic) && Selector.GetIsSelected(panel.Scan) &&
                    !Selector.GetIsSelected(panel.More) && !Selector.GetIsSelected(panel.FindFilesButton),
                    "Ctrl+Shift adds a reverse range across both toolbars without selecting fixed controls");
                Expect(ClickTool(panel.Pin, ModifierKeys.None) && panel.Topmost == pinned && edits == 0 &&
                    !Selector.GetIsSelected(panel.Pin) && !Selector.GetIsSelected(panel.Simulate) &&
                    !Selector.GetIsSelected(panel.Mic) && !Selector.GetIsSelected(panel.Scan),
                    "an ordinary home click clears the selection without toggling Pin");
                Expect(ClickTool(panel.Mic, ModifierKeys.Shift) && Selector.GetIsSelected(panel.Mic) &&
                    !Selector.GetIsSelected(panel.Scan) && !panel.Voice.Active &&
                    ClickTool(panel.WebSearch, ModifierKeys.None) && !Selector.GetIsSelected(panel.Mic),
                    "Shift without an anchor starts a new selection and an unchecked tool can dismiss it");
                // Acquiring WPF capture can synchronously replay a move. The synthetic
                // gesture begins after capture so it never depends on a physical press.
                Expect(panel.WebSearch.CaptureMouse() && panel.WebSearch.IsMouseCaptured,
                    $"a tool initially owns the press as a regular button (active={panel.IsActive}, visible={panel.WebSearch.IsVisible}, enabled={panel.WebSearch.IsEnabled})");
                panel.PressHomeIcon(panel.Favorites, Center(panel.WebSearch));
                panel.BeginHomeSelection();
                Expect(panel.Favorites.IsMouseCaptured && !panel.WebSearch.IsMouseCaptured,
                    "holding transfers capture from the button to the toolbar");
                Expect(panel.MoveHomeIcon(Center(panel.Mic)) && panel.ReleaseHomeIcon(Center(panel.Mic)) &&
                    Selector.GetIsSelected(panel.WebSearch) && Selector.GetIsSelected(panel.Scan) &&
                    Selector.GetIsSelected(panel.Mic) && !panel.Favorites.IsMouseCaptured,
                    "a fast sweep selects intermediate icons even when mouse moves are coalesced");
                blank = panel.Favorites.TranslatePoint(new Point(panel.Favorites.ActualWidth - 2, 2), panel);
                panel.PressHomeIcon(panel.Favorites, blank);
                Expect(panel.ReleaseHomeIcon(blank) && !Selector.GetIsSelected(panel.Scan) &&
                    !Selector.GetIsSelected(panel.WebSearch) && !Selector.GetIsSelected(panel.Mic) && edits == 0,
                    "a click on empty toolbar space cancels the selection without committing");
                Sweep(panel.Scan, panel.Mic);
                await Layout();
                Expect(panel.Mic.Template.FindName("SelectedOutline", panel.Mic) is Border { IsVisible: true } &&
                    panel.Scan.Template.FindName("SelectedOutline", panel.Scan) is Border { IsVisible: true },
                    "group selection remains highlighted after releasing the mouse");
                Save(panel, "home-group-selected");
                panel.PressHomeIcon(panel.Header, Center(panel.Pin), ModifierKeys.Control);
                Expect(panel.ReleaseHomeIcon(Center(panel.Pin)) && Selector.GetIsSelected(panel.Pin),
                    "Ctrl-click extends the selection instead of activating a tool");
                panel.PressHomeIcon(panel.Header, Center(panel.Pin), ModifierKeys.Control);
                Expect(panel.ReleaseHomeIcon(Center(panel.Pin)) && !Selector.GetIsSelected(panel.Pin),
                    "Ctrl-clicking a selected icon removes only that icon");
                panel.PressHomeIcon(panel.Favorites, Center(panel.Mic));
                Expect(panel.MoveHomeIcon(Center(panel.More)) && panel.HomeCanvas.Children.OfType<Border>()
                    .Any(b => b.Child is TextBlock { Text: "2" }), "drag preview shows the group size");
                panel.UpdateLayout();
                var badge = panel.HomeCanvas.Children.OfType<Border>().Single();
                var badgeCenter = Center(badge);
                var hit = panel.InputHitTest(badgeCenter);
                var corner = panel.CornerButtons.TranslatePoint(new Point(), panel);
                Expect(!new Rect(corner, panel.CornerButtons.RenderSize).Contains(badgeCenter) &&
                    hit != badge && badge.ActualWidth >= 16,
                    "fixed controls cannot cover the count and the preview does not steal input");
                Save(panel, "home-group-drag");
                Expect(panel.HandleKey(Key.Escape, ModifierKeys.None) && !panel.ReleaseHomeIcon(Center(panel.More)) &&
                    !Selector.GetIsSelected(panel.Scan) && panel.HomeCanvas.Children.Count == 0 && edits == 0 &&
                    panel.IsVisible, "Escape cancels the whole drag without changing layout");
                Sweep(panel.Scan, panel.Mic);
                await DropOn(panel.Scan, panel.FindFilesButton);
                Expect(panel.Header.Children.OfType<Button>().Where(b => b.IsVisible).Take(3)
                    .SequenceEqual(new[] { panel.Mic, panel.Scan, panel.FindFilesButton }) &&
                    panel.Shortcuts.Pins.SequenceEqual(group.Pins) && edits == 1,
                    "dragging a group across toolbars keeps screen order and commits once");
                Sweep(panel.Mic, panel.Scan);
                await DropOn(panel.Mic, panel.WebSearch);
                Expect(panel.Favorites.Children.OfType<Button>().SequenceEqual(new[] { panel.Mic, panel.Scan, panel.WebSearch }) &&
                    panel.Shortcuts.Pins.SequenceEqual(group.Pins) && edits == 2,
                    "a group can return to the lower bar without changing stars");
                Sweep(panel.Simulate, panel.Mic);
                await DropOn(panel.Simulate, panel.More);
                Expect(edits == 3 && !panel.Shortcuts.OnHome(Feature.Voice) && !panel.Shortcuts.OnHome(Feature.StartTyping) &&
                    !panel.Shortcuts.Pins.Contains(Feature.Simulate) && panel.Shortcuts.InMenu(Feature.StartTyping) &&
                    !panel.Shortcuts.InMenu(Feature.Simulate) && !panel.TypingRow.IsVisible && !panel.Voice.Active &&
                    !panel.HandleKey(Key.D5, ModifierKeys.Control) && panel.Editor.Text == "group selection" &&
                    panel.Editor.SelectedText == "oup se" && panel.Shortcuts.Global().SequenceEqual(group.Global()),
                    "a mixed drop keeps draft selection and shortcuts without starting or confirming typing");

                var minimal = KeyMap.Default.WithPins([Feature.FileSearch, Feature.Pin, Feature.Search]) with
                {
                    MoreOrder = [Feature.Updates, Feature.Tutorial, Feature.Record, Feature.Save,
                        Feature.StartTyping, Feature.Scroll, Feature.VoiceSettings]
                };
                panel.Shortcuts = minimal;
                panel.UpdateShortcutHints();
                await Layout();
                edits = 0;
                Feature[] fromMenu = [Feature.Record, Feature.Save, Feature.Simulate, Feature.Record, Feature.More,
                    Feature.StartTyping, Feature.CopyNote, Feature.CopyCapture, Feature.Pin, Feature.Desk];
                panel.BeginMenuDrag(fromMenu, Center(panel.More));
                Expect(panel.HomeCanvas.Children.OfType<Border>().Single().Child is TextBlock { Text: "3" } &&
                    panel.HandleKey(Key.Escape, ModifierKeys.None) && !panel.ReleaseHomeIcon(Center(panel.WebSearch)) &&
                    edits == 0 && !panel.HomeCanvas.IsMouseCaptured && panel.HomeCanvas.Children.Count == 0,
                    "a cancelled menu group filters duplicates, fixed, contextual and already pinned actions");
                panel.BeginMenuDrag(fromMenu, Center(panel.More));
                Expect(panel.ReleaseHomeIcon(Center(panel.More)) && panel.Shortcuts == minimal && edits == 0,
                    "dropping a menu selection onto More does not change membership");
                panel.BeginMenuDrag(fromMenu, Center(panel.More));
                Expect(panel.ReleaseHomeIcon(Center(panel.FindFilesButton)), "dock a menu selection on the header");
                await Layout();
                var topItems = panel.Header.Children.OfType<Button>().Where(b => b.IsVisible).ToArray();
                Expect(edits == 1 && topItems is [{ Tag: Feature.Record }, { Tag: Feature.Save }, _, _, _] &&
                    topItems[2] == panel.Simulate && topItems[3] == panel.FindFilesButton &&
                    panel.Shortcuts.Pins.TakeLast(4).SequenceEqual(new[] { Feature.Record, Feature.Save, Feature.StartTyping, Feature.Simulate }) &&
                    !panel.Shortcuts.MenuFeatures().Intersect(fromMenu).Any() && !panel.TypingRow.IsVisible &&
                    !panel.IsModal && panel.Editor.Text == "group selection" && panel.Editor.SelectedText == "oup se",
                    "one menu-to-header drop stars the ordered group without executing or duplicating commands");
                panel.BeginMenuDrag([Feature.Updates, Feature.Tutorial], Center(panel.More));
                Expect(panel.ReleaseHomeIcon(Center(panel.WebSearch)), "dock a menu selection on the bottom bar");
                await Layout();
                Expect(edits == 2 && panel.Favorites.Children.OfType<Button>().ToArray()
                    is [{ Tag: Feature.Updates }, { Tag: Feature.Tutorial }, _] &&
                    panel.Favorites.Children[2] == panel.WebSearch,
                    "the bottom bar uses the supplied menu order and inserts before the existing target");
                panel.BeginMenuDrag([Feature.Scroll, Feature.VoiceSettings], Center(panel.More));
                var lower = panel.DraftBox.TranslatePoint(new Point(12, panel.DraftBox.ActualHeight - 2), panel);
                Expect(panel.MoveHomeIcon(lower) && panel.ReleaseHomeIcon(lower), "drop menu tools over the draft");
                await Layout();
                Expect(edits == 3 && panel.Favorites.Children.OfType<Button>().TakeLast(2).ToArray()
                    is [{ Tag: Feature.Scroll }, { Tag: Feature.VoiceSettings }] &&
                    panel.Shortcuts.MoreOrder!.SequenceEqual(minimal.MoreOrder!) &&
                    panel.Shortcuts.Global().SequenceEqual(minimal.Global()) && panel.HomeCanvas.Children.Count == 0,
                    "the entire menu group docks to the nearest bar in one change and preserves shortcuts");
            }
            finally
            {
                panel.HomeOrderChanged -= Saved;
                panel.Editor.Text = draft;
            }
            // A pre-layout profile omits both menu arrays. Preserve its custom bindings.
            panel.Shortcuts = KeyMap.Default with { InMore = [Feature.CopyNote] };
            panel.UpdateShortcutHints();
            await Layout();
            Expect(!Menu().Contains(Feature.CopyNote) && panel.Shortcuts.Enabled(Feature.CopyNote) &&
                panel.Shortcuts.Hint(Feature.CopyNote) == "Ctrl+D", "Copy Selected stays in Recent even with a legacy menu placement");
            var legacy = KeyMap.Default.WithKeys(Feature.Search, [new(Key.F7, ModifierKeys.Alt)]);
            File.WriteAllText(path, JsonSerializer.Serialize(new AppearanceProfile(Appearance.Default, legacy),
                new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }));
            panel.Shortcuts = AppearanceStore.Load(path).Shortcuts!;
            panel.UpdateShortcutHints();
            await Layout();
            Expect(panel.Shortcuts.Hint(Feature.Search) == "Alt+F7" && !panel.WebSearch.IsVisible &&
                !panel.Customize.IsVisible && Menu().SequenceEqual(StockMoreItems),
                "older profiles retain the default menu and custom shortcuts");
            foreach (var feature in StockMoreItems)
            {
                await Layout();
                panel.BeginMenuDrag(feature, Center(panel.More));
                Expect(panel.ReleaseHomeIcon(Center(panel.Pin)), $"drag {feature} out of More");
                await Layout();
                var icon = panel.Header.Children.OfType<Button>().Single(b => feature switch
                {
                    Feature.Appearance => b == panel.Customize,
                    Feature.Search => b == panel.WebSearch,
                    _ => b.Tag is Feature f && f == feature
                });
                Expect(icon.IsVisible && icon.Content as string == Features.Name(feature, false) &&
                    panel.Shortcuts.Pins.Contains(feature) && !Menu().Contains(feature) &&
                    panel.Simulate.IsVisible && !panel.TypingRow.IsVisible,
                    $"{feature} appears once on the header without running the command");
                await Layout();
                await DropOn(icon, panel.More);
                int copies = Menu().Count(f => f == feature);
                Expect(!icon.IsVisible && !panel.Shortcuts.Pins.Contains(feature) && copies == 1 &&
                    panel.Editor.Text == draft && !panel.TypingRow.IsVisible,
                    $"return {feature} to More without activating it or changing the draft (visible={icon.IsVisible}, " +
                    $"pinned={panel.Shortcuts.Pins.Contains(feature)}, menu={copies}, unchanged={panel.Editor.Text == draft}, " +
                    $"typing={panel.TypingRow.IsVisible})");
            }
            panel.ResetHomeIcons();
            await Layout();

            // Bring both commands out of More so the cross-bar and persistence checks
            // also exercise the default menu's two pre-existing XAML buttons.
            panel.BeginMenuDrag(Feature.Search, Center(panel.More));
            Expect(panel.ReleaseHomeIcon(Center(panel.Scan)), "move web search to the bottom bar");
            await Layout();
            panel.BeginMenuDrag(Feature.Appearance, Center(panel.More));
            Expect(panel.ReleaseHomeIcon(Center(panel.Pin)), "move appearance to the header");
            await Layout();
            var header = (Panel)panel.FindFilesButton.Parent;
            int top = header.Children.OfType<Button>().Count(b => b.IsVisible);
            int bottom = panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible);
            await DropOn(panel.WebSearch, panel.FindFilesButton);
            Expect(header.Children.Contains(panel.WebSearch) && header.Children.Contains(panel.FindFilesButton) &&
                header.Children.OfType<Button>().Count(b => b.IsVisible) == top + 1 &&
                panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible) == bottom - 1,
                "dropping Search on Find files inserts it into the header without displacing Find files");
            await DropOn(panel.WebSearch, panel.Scan);
            Expect(panel.Favorites.Children.Contains(panel.WebSearch) && panel.Favorites.Children.Contains(panel.Scan) &&
                header.Children.OfType<Button>().Count(b => b.IsVisible) == top &&
                panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible) == bottom,
                "the bottom toolbar grows again without swapping out capture");

            await DropOn(panel.WebSearch, panel.More);
            await DropOn(panel.FindFilesButton, panel.More);
            Expect(!panel.FindFilesButton.IsVisible && Menu().Count(f => f == Feature.FileSearch) == 1 &&
                panel.Shortcuts.Hint(Feature.FileSearch) == "Ctrl+G" && panel.HandleKey(Key.G, ModifierKeys.Control, repeat: true),
                "file search moves to More without a duplicate and keeps Ctrl+G");
            await Layout();
            panel.BeginMenuDrag(Feature.FileSearch, Center(panel.More));
            Expect(panel.ReleaseHomeIcon(Center(panel.Pin)), "return file search to the top bar");
            await Layout();
            Expect(panel.FindFilesButton.IsVisible && !Menu().Contains(Feature.FileSearch),
                "file search leaves More when restored to the toolbar");
            await Layout();
            await DropOn(panel.Customize, panel.More);
            await DropOn(panel.Favorites.Children.OfType<Button>().Single(b => b.Tag is Feature.Shortcuts), panel.More);
            var entries = Menu();
            Expect(!panel.WebSearch.IsVisible && !panel.Customize.IsVisible &&
                !panel.Favorites.Children.OfType<Button>().Any(b => b.IsVisible && b.Tag is Feature.Shortcuts) &&
                entries.Count(f => f == Feature.Search) == 1 && entries.Count(f => f == Feature.Appearance) == 1 &&
                entries.Count(f => f == Feature.Shortcuts) == 1 && panel.Shortcuts.Hint(Feature.Search) == "Alt+F7",
                "both toolbars can move into More without duplicating Hotkeys or disabling shortcuts");
            await Layout();
            var target = panel.DraftBox.TranslatePoint(new Point(panel.DraftBox.ActualWidth / 2,
                panel.DraftBox.ActualHeight - 2), panel);
            panel.BeginMenuDrag(Feature.VoiceSettings, Center(panel.More));
            Expect(panel.MoveHomeIcon(target) && panel.HandleKey(Key.Escape, ModifierKeys.None) &&
                !panel.ReleaseHomeIcon(target) && panel.IsVisible && Menu().Contains(Feature.VoiceSettings),
                "Escape cancels a menu drag without hiding the workspace");
            await Layout();
            panel.BeginMenuDrag(Feature.VoiceSettings, Center(panel.More));
            Expect(panel.MoveHomeIcon(target) && panel.ReleaseHomeIcon(target), "drag a menu action onto the workspace");
            await Layout();
            Expect(VoiceSettings().IsVisible && VoiceSettings().ToolTip is string tip && tip.Contains("Ctrl+Shift+W") &&
                panel.HomeCanvas.Children.Count == 0 && !Menu().Contains(Feature.VoiceSettings),
                "dragging a menu item onto the lower draft docks it in the bottom toolbar");
            await Layout();
            await DropOn(panel.Simulate, panel.More);
            Expect(!panel.Shortcuts.Pins.Contains(Feature.StartTyping) && !panel.Shortcuts.Pins.Contains(Feature.Simulate) &&
                Menu().Count(f => f == Feature.StartTyping) == 1 && !Menu().Contains(Feature.Simulate),
                "moving the typing request unstars both bindings but only the launcher appears in More");
            await Layout();
            panel.BeginMenuDrag(Feature.StartTyping, Center(panel.More));
            Expect(panel.ReleaseHomeIcon(Center(panel.Scan)), "dock the typing request on the bottom toolbar");
            await Layout();
            Expect(AppearanceStore.Save(path, new(Appearance.Default, panel.Shortcuts)),
                "save the customized menu layout");
            panel.Shortcuts = AppearanceStore.Load(path).Shortcuts!;
            panel.UpdateShortcutHints();
            await Layout();
            Expect(panel.Shortcuts.InMore?.Contains(Feature.Search) == true &&
                panel.Shortcuts.InMore?.Contains(Feature.Appearance) == true &&
                panel.Shortcuts.FromMore?.Contains(Feature.VoiceSettings) == true &&
                VoiceSettings().IsVisible && !panel.Customize.IsVisible &&
                Menu().Count(f => f == Feature.Shortcuts) == 1, "menu changes and icon placement survive restart");
            Expect(panel.Simulate.Parent == panel.Favorites && panel.Simulate.ToolTip is "不让粘贴？  Ctrl+Shift+D" &&
                panel.Simulate.IsVisible && !Menu().Any(f => f is Feature.Simulate or Feature.StartTyping) &&
                panel.Shortcuts.Pins.Contains(Feature.StartTyping) && panel.Shortcuts.Pins.Contains(Feature.Simulate) &&
                !panel.HandleKey(Key.D5, ModifierKeys.Control), "the restored launcher keeps both stars without bypassing confirmation");
            await Layout();
            await DropOn(panel.Simulate, panel.More);
            Expect(!panel.Simulate.IsVisible && Menu().Count(f => f == Feature.StartTyping) == 1,
                "the restored typing launcher returns to More exactly once");
            await Layout();
            await DropOn(VoiceSettings(), panel.More);
            Expect(Menu().Count(f => f == Feature.VoiceSettings) == 1 &&
                !panel.Favorites.Children.OfType<Button>().Any(b => b.Tag is Feature.VoiceSettings),
                "return the docked settings icon to More");
            var currentPins = panel.Shortcuts.Pins;
            panel.ResetHomeIcons();
            await Layout();
            Expect(!panel.WebSearch.IsVisible && !panel.Customize.IsVisible && panel.Shortcuts.Pins.SequenceEqual(currentPins) &&
                panel.Shortcuts.InMore is null or [] && panel.Shortcuts.FromMore is null or [],
                "resetting positions preserves explicit stars and discarded placements cannot revive icons");
            panel.Shortcuts = panel.Shortcuts.WithPins(KeyMap.Default.Pins).ResetLayout();
            panel.UpdateShortcutHints();
            await Layout();
            Expect(!panel.IsMouseCaptureWithin && panel.HomeCanvas.Children.Count == 0 &&
                !panel.Header.Children.OfType<Button>().Concat(panel.Favorites.Children.OfType<Button>())
                    .Any(Selector.GetIsSelected) && !panel.ReleaseHomeIcon(Center(panel.More)),
                "reset leaves no captured pointer, active drag, selection or preview");
            var resetMenu = Menu();
            int shortcutCount = panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible && b.Tag is Feature.Shortcuts);
            Expect(!panel.WebSearch.IsVisible && !panel.Customize.IsVisible && shortcutCount == 1 &&
                panel.Header.Children.Contains(panel.Mic) && panel.Favorites.Children.Contains(panel.Simulate) &&
                panel.Shortcuts.Pins.SequenceEqual(legacy.Pins),
                $"reset favorites restores the default toolbars (search={panel.WebSearch.IsVisible}, " +
                $"appearance={panel.Customize.IsVisible}, hotkeys={shortcutCount}, stars={panel.Shortcuts.Pins.Length})");
            Expect(resetMenu.SequenceEqual(StockMoreItems) && panel.Shortcuts.InMore is null or [] &&
                panel.Shortcuts.FromMore is null or [], $"reset favorites restores default menu order ({string.Join(",",resetMenu)})");
            Expect(panel.Shortcuts.Hint(Feature.Search) == "Alt+F7", "reset favorites preserves bindings");
            Expect(panel.Editor.Text == draft, "reset favorites preserves draft");
        }
        finally
        {
            if (panel.More.ContextMenu is { } menu) menu.IsOpen = false;
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
            await Layout();
            File.Delete(path);
        }
    }
}
