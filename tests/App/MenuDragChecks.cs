using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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
            Expect(panel.Shortcuts.Hint(Feature.Search) == "Alt+F7" && panel.WebSearch.IsVisible &&
                panel.Customize.IsVisible && Menu().SequenceEqual(MoreCommands),
                "older profiles retain the default menu and custom shortcuts");
            foreach (var feature in MoreCommands)
            {
                await Layout();
                panel.BeginMenuDrag(feature, Center(panel.More));
                Expect(panel.ReleaseHomeIcon(Center(panel.Pin)), $"drag {feature} out of More");
                await Layout();
                var icon = panel.Header.Children.OfType<Button>().Single(b => b.Tag is Feature f && f == feature);
                Expect(icon.IsVisible && icon.Content as string == Features.Name(feature, false) &&
                    !Menu().Contains(feature) && panel.Simulate.IsVisible && !panel.TypingRow.IsVisible,
                    $"{feature} appears once on the header without running the command");
                await Layout();
                await DropOn(icon, panel.More);
                Expect(!icon.IsVisible && Menu().Count(f => f == feature) == 1 &&
                    panel.Editor.Text == draft && !panel.TypingRow.IsVisible,
                    $"return {feature} to More without activating it or changing the draft");
            }
            panel.ResetHomeIcons();
            await Layout();

            var header = (Panel)panel.FindFilesButton.Parent;
            int top = header.Children.OfType<Button>().Count(b => b.IsVisible);
            int bottom = panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible);
            await DropOn(panel.WebSearch, panel.FindFilesButton);
            Expect(header.Children.Contains(panel.WebSearch) && header.Children.Contains(panel.FindFilesButton) &&
                header.Children.OfType<Button>().Count(b => b.IsVisible) == top + 1 &&
                panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible) == bottom - 1,
                "dropping Search on Find files inserts it into the header without displacing Find files");
            await DropOn(panel.WebSearch, panel.Mic);
            Expect(panel.Favorites.Children.Contains(panel.WebSearch) && panel.Favorites.Children.Contains(panel.Mic) &&
                header.Children.OfType<Button>().Count(b => b.IsVisible) == top &&
                panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible) == bottom,
                "the bottom toolbar grows again without swapping out the microphone");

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
            await DropOn(panel.Favorites.Children.OfType<Button>().Single(b => b.Tag is Feature.Uninstall), panel.More);
            var entries = Menu();
            Expect(!panel.WebSearch.IsVisible && !panel.Customize.IsVisible &&
                !panel.Favorites.Children.OfType<Button>().Any(b => b.IsVisible && b.Tag is Feature.Uninstall) &&
                entries.Count(f => f == Feature.Search) == 1 && entries.Count(f => f == Feature.Appearance) == 1 &&
                entries.Count(f => f == Feature.Uninstall) == 1 && panel.Shortcuts.Hint(Feature.Search) == "Alt+F7",
                "both toolbars can move into More without duplicating Uninstall or disabling shortcuts");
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
            panel.BeginMenuDrag(Feature.Simulate, Center(panel.More));
            Expect(panel.ReleaseHomeIcon(Center(panel.Mic)), "dock the confirmation shortcut on the bottom toolbar");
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
                Menu().Count(f => f == Feature.Uninstall) == 1, "menu changes and icon placement survive restart");
            var confirmation = panel.Favorites.Children.OfType<Button>().Single(b => b.Tag is Feature.Simulate);
            Expect(confirmation.IsVisible && confirmation.ToolTip is "真敲了啊  Ctrl+F" &&
                panel.Simulate.IsVisible && !Menu().Contains(Feature.Simulate) &&
                !panel.HandleKey(Key.F, ModifierKeys.Control), "restored confirmation stays separate from the typing request and cannot bypass confirmation");
            await Layout();
            await DropOn(confirmation, panel.More);
            Expect(!confirmation.IsVisible && Menu().Count(f => f == Feature.Simulate) == 1,
                "the restored confirmation returns to More exactly once");
            await Layout();
            await DropOn(VoiceSettings(), panel.More);
            Expect(Menu().Count(f => f == Feature.VoiceSettings) == 1 &&
                !panel.Favorites.Children.OfType<Button>().Any(b => b.Tag is Feature.VoiceSettings),
                "return the docked settings icon to More");
            panel.ResetHomeIcons();
            await Layout();
            Expect(panel.WebSearch.IsVisible && panel.Customize.IsVisible && Menu().SequenceEqual(MoreCommands) &&
                panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible && b.Tag is Feature.Uninstall) == 1 &&
                panel.Shortcuts.InMore is null or [] && panel.Shortcuts.FromMore is null or [] &&
                panel.Shortcuts.Hint(Feature.Search) == "Alt+F7" && panel.Shortcuts.Pins.SequenceEqual(legacy.Pins) &&
                panel.Editor.Text == draft, "reset restores the default toolbars and menu while preserving bindings and draft");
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
