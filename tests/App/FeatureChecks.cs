using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal static partial class Checks
{
    private static readonly Feature[] MoreCommands =
    [
        Feature.VoiceSettings, Feature.Simulate, Feature.Avatar, Feature.Tutorial, Feature.Updates,
        Feature.ResetAppearance, Feature.ClearRecent
    ];

    private static void FeatureChecks()
    {
        var oldCaptureMap = KeyMap.Default.WithPins([Feature.Board, Feature.Scan, Feature.PinCapture, Feature.Monitor])
            .WithKeys(Feature.Monitor, [new(Key.M, ModifierKeys.Alt)]).ChangePin(Feature.More, true);
        Expect(oldCaptureMap.Valid && oldCaptureMap.Pins.SequenceEqual(new[] { Feature.Scan, Feature.PinCapture, Feature.More }) &&
            oldCaptureMap.Favorites!.Contains(Feature.Board) && !oldCaptureMap.Registrations().Any(r => r.Action == Feature.Monitor) &&
            !Features.All.Any(f => f is Feature.Edit or Feature.OpenDesk or Feature.Window or Feature.Monitor or Feature.Delay or
                Feature.Pick or Feature.Deliver or Feature.Undo or Feature.Clear or Feature.Help or
                >= Feature.Markup and <= Feature.Detach or >= Feature.Board and <= Feature.ClosePins),
            "only basic capture commands can be shown or registered, legacy settings retained");
        var upgraded = KeyMap.Default.WithKeys(Feature.Search, [new(Key.G, ModifierKeys.Control)])
            .WithKeys(Feature.More, []).WithKeys(Feature.Simulate, [new(Key.D5, ModifierKeys.Control)]).UpgradeDefaults();
        Expect(upgraded.Valid && upgraded.Hint(Feature.Search) == "Ctrl+G" && upgraded.Hint(Feature.More) == "" &&
            upgraded.Hint(Feature.Simulate) == "Ctrl+5" && upgraded.KeysFor(Feature.FileSearch) is [var alternative] &&
            alternative.Key != Key.G && upgraded.Hint(Feature.Translate) == (Features.TranslationAvailable ? "Ctrl+Q" : ""),
            "an upgrade preserves existing assignments and deliberate clears before adding defaults");
        var scoped = KeyMap.Default.WithKeys(Feature.Save, [new(Key.D, ModifierKeys.Control)]).UpgradeDefaults();
        Expect(scoped.Valid && scoped.Hint(Feature.Save) == "Ctrl+D" && scoped.Hint(Feature.CopyNote) == "Ctrl+D",
            "valid key reuse in separate scopes survives an upgrade");
        var early = (KeyMap.Default with { Bindings = new() { [Feature.Search] = [KeyMap.DefaultVoice] } }).UpgradeDefaults();
        Expect(early.Valid && early.Hint(Feature.Search) == "Ctrl+W" && early.Hint(Feature.Voice) != "Ctrl+W",
            "an explicit old assignment takes priority over the implicit voice shortcut");
        var saveOnly = KeyMap.Default.WithPins([]).WithRemoval(true).ChangePin(Feature.Save, true);
        Expect(saveOnly.Valid && saveOnly.Pins.SequenceEqual(new[] { Feature.Save }) &&
            !saveOnly.Global().Any() && saveOnly.Local(KeyScope.Workspace)[saveOnly.Save] == Feature.Save,
            "workspace Save remains available without enabling the Quick note global shortcut");
        var quickKey = new Chord(Key.F7, ModifierKeys.Alt);
        foreach (var f in new[] { Feature.Appearance, Feature.Pin,
            Feature.Search, Feature.StartTyping, Feature.VoiceSettings, Feature.ImageTools, Feature.More,
            Feature.Tutorial, Feature.Updates, Feature.ResetAppearance, Feature.Favorites, Feature.Shortcuts,
            Feature.Translate, Feature.Uninstall, Feature.FileSearch })
        {
            var shared = KeyMap.Default.WithKeys(f, [quickKey]);
            if (f == Feature.Translate && !Features.TranslationAvailable)
            {
                Expect(shared.Valid && !shared.Local(KeyScope.Quick).ContainsKey(quickKey) &&
                    !shared.Local(KeyScope.Workspace).ContainsKey(quickKey) && !shared.Local(KeyScope.History).ContainsKey(quickKey),
                    "a dormant translation key cannot dispatch even when a Full profile assigned it");
                continue;
            }
            Expect(shared.Valid && shared.Local(KeyScope.Quick)[quickKey] == f &&
                shared.Local(KeyScope.Workspace)[quickKey] == f && !shared.Local(KeyScope.History).ContainsKey(quickKey) &&
                !shared.WithPins([]).WithRemoval(true).Local(KeyScope.Quick).ContainsKey(quickKey),
                $"quick note and workspace share enabled {f} bindings only");
        }
        var isolated = KeyMap.Default.WithKeys(Feature.PinCapture, [quickKey])
            .WithKeys(Feature.CopyNote, [new(Key.F8, ModifierKeys.Alt)]);
        Expect(!isolated.Local(KeyScope.Quick).Values.Any(f => Features.IsCapture(f) ||
            Features.Context(f) is KeyScope.Global or KeyScope.History or KeyScope.Confirm),
            "capture results, global hooks, history and confirmation never become quick-note actions");
        var withoutEntry = saveOnly.ChangePin(Feature.OpenDesk, true).ChangePin(Feature.Entry, false);
        Expect(withoutEntry.Enabled(Feature.Save) && !withoutEntry.Enabled(Feature.OpenDesk) &&
            !withoutEntry.Enabled(Feature.Entry), "removing Quick note keeps shared Save and removes only its dependent action");
        var legacy = (KeyMap.Default with { Simulate = new(Key.R, ModifierKeys.Control),
            VoiceOverride = new(Key.T, ModifierKeys.Alt), Entry = new(Key.C, ModifierKeys.Control) }).UpgradeDefaults();
        Expect(legacy.Valid && legacy.Entry == default && legacy.Voice?.Key == Key.T &&
            legacy.KeysFor(Feature.Appearance).Single().Key == Key.B, "migrate legacy reserved assignments independently");
        var reassigned = KeyMap.Default.WithPins([Feature.Entry]).WithRemoval(true)
            .WithKeys(Feature.Entry, [KeyMap.Default.Scan]);
        Expect(reassigned.Valid && reassigned.Global().Count() == 1 && !reassigned.WithRemoval(false).Valid,
            "removed hotkeys are reusable and restoration rechecks conflicts");
        var chords = Enumerable.Range((int)Key.A, 26).Select(i => new Chord((Key)i, ModifierKeys.Alt)).ToArray();
        var map = KeyMap.Default.WithKeys(Feature.Entry, chords)
            .WithKeys(Feature.Voice, []).WithKeys(Feature.Save, [])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control), new(Key.NumPad3, ModifierKeys.Alt)])
            .WithPins([Feature.More, Feature.Recent, Feature.Search]);
        Expect(map.Valid && map.Voice == null && map.Save == default && map.Global().Count() == 6 &&
            map.Global().Select(k => k.Id).Distinct().Count() == 6 &&
            map.KeysFor(Feature.Entry).SequenceEqual(chords.Take(1)) && map.Hint(Feature.More) == "Ctrl+F6",
            "each action exposes at most one shortcut and empty keys remain empty");
        Expect(!map.WithKeys(Feature.Search, [chords[0]]).Valid &&
            !map.WithKeys(Feature.Scan, [new(Key.F12, ModifierKeys.Control)]).Valid &&
            map.WithKeys(Feature.Search, [chords[1]]).Valid,
            "the first shortcut conflicts, discarded extra shortcuts are free for reassignment");
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var oldMap = map with
            {
                Bindings = new()
                {
                    [Feature.Entry] = chords[1..], [Feature.Simulate] = [chords[2]],
                    [Feature.More] = [new(Key.F6, ModifierKeys.Control), chords[3]],
                    [Feature.Appearance] = [], [Feature.Search] = [chords[1], chords[3]]
                }
            };
            File.WriteAllBytes(file, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new AppearanceProfile(Appearance.Default, oldMap)));
            var migrated = AppearanceStore.Load(file).Shortcuts!;
            Expect(migrated.Valid && migrated.Pins.SequenceEqual(map.Pins) &&
                migrated.KeysFor(Feature.Entry).SequenceEqual([chords[0]]) &&
                migrated.KeysFor(Feature.Simulate).SequenceEqual([map.Simulate]) &&
                migrated.KeysFor(Feature.Appearance).Length == 0 && migrated.Hint(Feature.Search) == "Alt+B" &&
                !migrated.Local(KeyScope.Workspace).ContainsKey(chords[3]) &&
                migrated.Bindings!.All(pair => pair.Key > Feature.Voice && pair.Value.Length <= 1),
                "loading an older profile trims aliases without losing favorites or cleared defaults");
            Expect(AppearanceStore.Save(file, new(Appearance.Default, migrated)) &&
                AppearanceStore.Load(file).Shortcuts is { } reloaded && Features.All.All(f => reloaded.KeysFor(f).SequenceEqual(migrated.KeysFor(f))), "one shortcut survives a second load");
            Expect(AppearanceStore.Save(file, new(Appearance.Default, map)), "save extended map");
            var saved = AppearanceStore.Load(file).Shortcuts;
            Expect(saved != null && saved.Pins.SequenceEqual(map.Pins) &&
                Features.All.All(f => saved.KeysFor(f).SequenceEqual(map.KeysFor(f))), "restart retains actions and pin order");
            Expect(AppearanceStore.Save(file, new(Appearance.Default, map.WithPins([]))) &&
                AppearanceStore.Load(file).Shortcuts?.Pins.Length == 0, "empty favorites survive restart");
            var custom = map with
            {
                HomeOrder = [Feature.Recent, Feature.Entry, Feature.Search],
                HeaderOrder = [Feature.Pin, Feature.FileSearch]
            };
            Expect(AppearanceStore.Save(file, new(Appearance.Default, custom)) &&
                AppearanceStore.Load(file).Shortcuts is { } loaded &&
                loaded.HomeOrder!.SequenceEqual(custom.HomeOrder) &&
                loaded.HeaderOrder!.SequenceEqual(custom.HeaderOrder) &&
                loaded.WithRemoval(true).WithRemoval(false).HomeOrder!.SequenceEqual(custom.HomeOrder),
                "icon positions survive restart and hiding or restoring tools");
            Feature[] retired = [Feature.Copy, Feature.Follow, Feature.Drag];
            var oldToolbar = KeyMap.Default.WithPins([Feature.Copy, Feature.Save, Feature.Follow, Feature.Drag])
                .WithKeys(Feature.Copy, [new(Key.D, ModifierKeys.Control)])
                .WithKeys(Feature.Follow, [new(Key.E, ModifierKeys.Control)])
                .WithKeys(Feature.Drag, [new(Key.T, ModifierKeys.Control)]);
            Expect(AppearanceStore.Save(file, new(Appearance.Default, oldToolbar)) &&
                AppearanceStore.Load(file).Shortcuts is { } restored &&
                restored.Pins.SequenceEqual(new[] { Feature.Save }) &&
                retired.All(f => !Features.All.Contains(f) && !Features.CanPin(f) && !restored.Enabled(f) &&
                    !restored.WithRemoval(true).Enabled(f) && restored.Hint(f) == "") &&
                restored.WithKeys(Feature.Search, [new(Key.E, ModifierKeys.Control)]).Valid,
                "old draft tools stay retired after restart and their shortcuts can be reused");
        }
        finally { File.Delete(file); }
    }

    private static bool ShowsKey(DependencyObject node, string key)
    {
        if (node is TextBlock label && label.IsVisible && label.Text == key && label.ActualWidth > 0) return true;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (ShowsKey(VisualTreeHelper.GetChild(node, i), key)) return true;
        return false;
    }

    private static async System.Threading.Tasks.Task CheckFavorites(Desk panel)
    {
        var original = panel.Shortcuts;
        Expect(panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible && b.Tag is Feature.Uninstall) == 1,
            "the default toolbar exposes one uninstall icon");
        Expect(Features.All.All(f => FeatureIcons.For(f).Bounds is { Width: > 0, Height: > 0, Right: <= 24.1, Bottom: <= 24.1 }),
            "every command has a usable vector icon");
        panel.Shortcuts = original.WithPins(Features.All);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        var tools = Features.All.Except(MoreCommands).Except(new[]
        {
            Feature.FileSearch, Feature.Appearance, Feature.Pin, Feature.Translate, Feature.Desk, Feature.Save,
            Feature.Simulate, Feature.StartTyping, Feature.More, Feature.ImageTools, Feature.Scroll,
            Feature.Record, Feature.PinCapture, Feature.CopyCapture, Feature.CopyFull, Feature.CopyNote
        }).ToArray();
        Expect(panel.Viewport.ScrollableHeight < 1 && panel.Favorites.Children.Count == tools.Length && panel.Favorites.Children.OfType<Button>()
            .All(b => b.ContentTemplate != null && b.ToolTip is string { Length: > 0 }), "all pinned commands use labeled icons");
        CheckHomeCorner(panel, "all favorites");
        Save(panel, "all-favorites");
        Expect(ShowsKey(panel.Customize, "Ctrl+R") && ShowsKey(panel.Mic, "Ctrl+W") && ShowsKey(panel.Scan, "Ctrl+4"),
            "default shortcuts are readable beside the home icons");
        panel.Shortcuts = original.WithPins([Feature.More, Feature.Search, Feature.Recent])
            .WithKeys(Feature.Appearance, [])
            .WithKeys(Feature.Search, [new(Key.G, ModifierKeys.Alt), new(Key.U, ModifierKeys.Control)])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control), new(Key.NumPad3, ModifierKeys.Alt)]);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        Button[] header = Features.TranslationAvailable
            ? [panel.FindFilesButton, panel.Customize, panel.Pin, panel.TranslateButton]
            : [panel.FindFilesButton, panel.Customize, panel.Pin];
        var last = header[^1];
        var end = last.TranslatePoint(new Point(last.ActualWidth, 0), panel.Header);
        var keyboard = panel.Simulate.TranslatePoint(new Point(), panel.Header);
        Expect(panel.Header.Children.Cast<UIElement>().Skip(1).Take(header.Length).SequenceEqual(header) &&
            panel.Header.Children.Contains(panel.TranslateButton) == Features.TranslationAvailable &&
            panel.FindFilesButton.ToolTip is "找个东西  Ctrl+G" && end.X <= keyboard.X,
            $"installed tools follow the logo and precede typing ({panel.FindFilesButton.ToolTip}, {end} to {keyboard})");
        var icons = panel.Favorites.Children.OfType<Button>().ToArray();
        Expect(icons.Length == tools.Length && icons[0] == panel.WebSearch && icons[1].Tag is Feature.Recent &&
            icons.All(b => b.IsVisible && b.ContentTemplate != null) && panel.FavoriteScroll.ScrollableHeight < 1 &&
            icons.Select(System.Windows.Automation.AutomationProperties.GetHelpText)
                .Select(h => h.Split('\n')[0].Split("  ")[0]).Order().SequenceEqual(tools.Select(f => Features.Name(f, false)).Order()),
            "all home icons appear once, favorites first");
        Save(panel, "favorites-workspace");
        Expect(panel.WebSearch.ToolTip is string searchHint && searchHint == "搜它  Alt+G" &&
            AutomationProperties.GetHelpText(panel.WebSearch).Contains("必应") &&
            icons.All(b => b.ToolTip is string tip && !tip.Contains('\n')) &&
            panel.More.ToolTip is string more && more.Contains("Ctrl+F6") && !more.Contains("NumPad3") && ShowsKey(panel.More, "Ctrl+F6") &&
            !ShowsKey(panel.More, "Alt+NumPad3") && !ShowsKey(panel.Customize, "Ctrl+R") &&
            panel.Customize.ToolTip is "皮肤" && ShowsKey(panel.WebSearch, "Alt+G") &&
            searchHint.Contains("Alt+G") && !searchHint.Contains("Ctrl+U"),
            "tooltips show only the retained key and clearing a key removes the label");
        bool pinned = panel.Topmost;
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(panel.Topmost != pinned && panel.Pin.ToolTip is "钉住  Ctrl+T" &&
            AutomationProperties.GetName(panel.Pin).Contains(pinned ? "已关闭" : "已开启"),
            "pin icon follows the window state");
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#if LEFTY_LITE
        Expect(!panel.TranslateButton.IsVisible && !panel.HandleKey(Key.Q, ModifierKeys.Control) &&
            panel.Translation.Visibility == Visibility.Collapsed, "no translation icon or hotkey in the Lite workspace");
#else
        foreach (bool enabled in new[] { true, false })
        {
            panel.ConfigureTranslation(enabled, false);
            Expect(panel.TranslateButton.Content is "啥意思" && panel.TranslateButton.ToolTip is "啥意思  Ctrl+Q" &&
                AutomationProperties.GetName(panel.TranslateButton).Contains(enabled ? "已开启" : "已关闭") &&
                !panel.Status.IsVisible, "translation state stays on the icon and in its accessible name");
        }
#endif
        Expect(!panel.HandleKey(Key.E, ModifierKeys.Control) && !panel.HandleKey(Key.F6, ModifierKeys.Control, true) &&
            !panel.HandleKey(Key.NumPad3, ModifierKeys.Alt) && panel.HandleKey(Key.F6, ModifierKeys.Control) &&
            panel.More.ContextMenu is { IsOpen: true } && !panel.Drawer.IsVisible, "only the current key works outside IME composition");
        var menu = panel.More.ContextMenu!;
        Expect(menu.Items.OfType<MenuItem>().Select(item => (Feature)item.Tag).SequenceEqual(MoreCommands) &&
            icons.Any(b => b.Tag is Feature.Uninstall) && panel.FindFilesButton.IsVisible &&
            !menu.Items.OfType<MenuItem>().Any(i => i.Tag is Feature.Uninstall or Feature.FileSearch),
            "Uninstall and file search stay on the home screen only by default");
        var confirm = menu.Items.OfType<MenuItem>().Single(item => item.Tag is Feature.Simulate);
        Expect(confirm.Header is "真敲了啊" && confirm.InputGestureText == "Ctrl+F" &&
            AutomationProperties.GetAcceleratorKey(confirm) == "Ctrl+F" &&
            AutomationProperties.GetHelpText(confirm).Contains("确认") && panel.Simulate.IsVisible,
            "More shows the confirmation key separately from the request button");
        panel.HandleKey(Key.Escape, ModifierKeys.None);
        Expect(!menu.IsOpen && panel.IsVisible, "Escape dismisses More without folding the workspace");
        Feature? requested = null;
        void Observe(Feature feature) => requested = feature;
        panel.CommandRequested += Observe;
        try
        {
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            panel.More.ContextMenu!.Items.OfType<MenuItem>().Single(item => item.Tag is Feature.ClearRecent)
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(requested == Feature.ClearRecent, "Clear recent notes requests confirmation instead of just opening history");
        }
        finally { panel.CommandRequested -= Observe; }
        await CheckHomeOrder(panel);
        CheckFreeIcons(panel);
        panel.Shortcuts = original.WithPins([]).WithRemoval(true);
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        Expect(!panel.Pick.IsVisible && panel.Favorites.Children.Count == 0 && panel.More.IsVisible &&
            !panel.FindFilesButton.IsVisible, "More remains a drop target even with no enabled tools");
        CheckHomeCorner(panel, "empty toolbars");
        panel.Shortcuts = original;
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
    }

    private static async System.Threading.Tasks.Task CheckHomeOrder(Desk panel)
    {
        var map = panel.Shortcuts;
        var pins = map.Pins.ToArray();
        var original = panel.Favorites.Children.OfType<Button>().ToArray();
        var draft = panel.Editor.Text;
        int edits = 0;
        void Observe(KeyMap value) => edits++;
        Point Center(Button button) => button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), panel);
        panel.HomeOrderChanged += Observe;
        try
        {
            panel.Favorites.MaxWidth = 205;
            panel.ConstrainLayout(780);
            await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
            Save(panel, "wrapped-home");
            panel.PressHomeIcon(panel.Favorites, Center(panel.WebSearch));
            Expect(!panel.ReleaseHomeIcon(Center(panel.WebSearch)), "short press still reaches the regular button");
            panel.PressHomeIcon(panel.Favorites, Center(panel.WebSearch));
            panel.BeginHomeReorder();
            Expect(panel.HandleKey(Key.Escape, ModifierKeys.None) && panel.IsVisible && edits == 0,
                "Escape cancels the hold without closing the desk");
            panel.PressHomeIcon(panel.Favorites, Center(panel.WebSearch));
            panel.BeginHomeReorder();
            Expect(panel.ReleaseHomeIcon(new Point(-5, -5)) && edits == 0, "dropping outside the window cancels");
            panel.PressHomeIcon(panel.Favorites, Center(panel.WebSearch));
            panel.BeginHomeReorder();
            Expect(Center(original[^1]).Y > Center(panel.WebSearch).Y &&
                panel.MoveHomeIcon(Center(original[^1])) && panel.ReleaseHomeIcon(Center(original[^1])) && edits == 1 &&
                panel.Favorites.Children.OfType<Button>().Last() == panel.WebSearch,
                $"move an icon across wrapped rows {Center(panel.WebSearch)} -> {Center(original[^1])}, edits {edits}, bounds {panel.HomeCanvas.RenderSize}");
            panel.Favorites.ClearValue(FrameworkElement.MaxWidthProperty);
            panel.ConstrainLayout(780);
            panel.UpdateLayout();
            panel.PressHomeIcon(panel.Header, Center(panel.Pin));
            panel.BeginHomeReorder();
            Expect(panel.ReleaseHomeIcon(Center(panel.FindFilesButton)) && edits == 2 &&
                panel.Header.Children[1] == panel.Pin && panel.Shortcuts.Pins.SequenceEqual(pins) &&
                panel.Shortcuts.Global().SequenceEqual(map.Global()) && panel.Editor.Text == draft,
                "move header icons independently without changing favorites, keys or draft");
            panel.Shortcuts = panel.Shortcuts.WithRemoval(true);
            panel.UpdateShortcutHints();
            panel.UpdateLayout();
            Expect(panel.Favorites.Children.Count == 2 && panel.Favorites.Children[1] == panel.WebSearch &&
                !panel.FindFilesButton.IsVisible, "saved order only renders enabled features");
            var hidden = panel.Shortcuts.HomeOrder![1..^1];
            panel.PressHomeIcon(panel.Favorites, Center(panel.WebSearch));
            panel.BeginHomeReorder();
            Expect(panel.ReleaseHomeIcon(Center((Button)panel.Favorites.Children[0])) && edits == 3 &&
                panel.Shortcuts.HomeOrder![1..^1].SequenceEqual(hidden),
                "moving visible icons keeps the slots of hidden tools");
            panel.Shortcuts = panel.Shortcuts.WithRemoval(false);
            panel.UpdateShortcutHints();
            panel.UpdateLayout();
            Expect(panel.Header.Children[1] == panel.Pin && panel.Favorites.Children[0] == panel.WebSearch &&
                panel.Favorites.Children.OfType<Button>().Last().Tag is Feature.Recent &&
                panel.Favorites.Children.Count == original.Length && panel.FindFilesButton.IsVisible,
                "restoring hidden features preserves custom order");
        }
        finally
        {
            panel.Favorites.ClearValue(FrameworkElement.MaxWidthProperty);
            panel.HomeOrderChanged -= Observe;
        }
    }
}
