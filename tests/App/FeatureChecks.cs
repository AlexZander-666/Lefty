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
        Feature.VoiceSettings, Feature.Scroll, Feature.Record, Feature.ImageTools, Feature.Save, Feature.LinkDownload, Feature.Avatar,
        Feature.Trick, Feature.Tutorial, Feature.Updates, Feature.ResetAppearance, Feature.ClearRecent
    ];

    internal static void LinkDownloadChecks()
    {
        var linkKey = new Chord(Key.X, ModifierKeys.Control | ModifierKeys.Shift);
        var existing = KeyMap.Default.WithKeys(Feature.Search, [linkKey]).UpgradeDefaults();
        Expect(!KeyMap.Default.Local(KeyScope.Workspace).ContainsKey(linkKey) &&
            !KeyMap.Default.Local(KeyScope.Quick).ContainsKey(linkKey) &&
            KeyMap.Default.Registrations().Single(k => k.Action == Feature.LinkDownload).Hotkey == linkKey &&
            existing.Valid && existing.KeysFor(Feature.Search).Single() == linkKey &&
            existing.KeysFor(Feature.LinkDownload).Single() != linkKey,
            "link download is global and preserves existing shortcuts during migration");
        var custom = new Chord(Key.F8, ModifierKeys.Alt);
        var remapped = KeyMap.Default.WithKeys(Feature.LinkDownload, [custom]).UpgradeDefaults();
        var sharedWithHistory = remapped.WithKeys(Feature.CopyNote, [custom]).UpgradeDefaults();
        Expect(remapped.Valid && remapped.Registrations().Single(k => k.Action == Feature.LinkDownload).Hotkey == custom &&
            !remapped.WithKeys(Feature.LinkDownload, []).UpgradeDefaults().Registrations().Any(k => k.Action == Feature.LinkDownload) &&
            sharedWithHistory.Valid && sharedWithHistory.Hint(Feature.CopyNote) == custom.ToString() &&
            sharedWithHistory.Hint(Feature.LinkDownload) == linkKey.ToString(),
            "custom and cleared download keys survive migration, and older shared history keys stay usable");
        foreach (bool english in new[] { false, true })
        foreach (var style in new[] { Appearance.Default, Appearance.Default with { Dark = true }, Appearance.Default with { Ivory = true } })
        {
            var dialog = new LinkDownloadWindow(style with { English = english });
            try
            {
                Expect(dialog.Title == (english ? "Download from Link" : "链接下载") &&
                    dialog.Link.Text.Length == 0 && dialog.Video.IsChecked == true && !dialog.Start.IsEnabled,
                    "download starts with an empty link and no automatic action");
                dialog.Link.Text = "https://example.org/fixture";
                Expect(dialog.Start.IsEnabled && dialog.More.Visibility == Visibility.Visible &&
                    dialog.Link.FontSize >= 17 && dialog.Heading.Source == Wordmark.Bolt &&
                    dialog.BrandName.OpacityMask == Wordmark.Mask && dialog.FolderButton.Content is System.Windows.Shapes.Path,
                    "download uses Downloads by default and exposes settings");
                dialog.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(dialog.SettingsPane.Visibility == Visibility.Visible && dialog.Quality.Children.Count == 6 &&
                    dialog.Inputs.Visibility == Visibility.Collapsed, "settings offer quality and destination");
                dialog.Done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(dialog.SettingsPane.Visibility == Visibility.Collapsed && dialog.Link.Text == "https://example.org/fixture",
                    "download settings preserve the input");
                dialog.Subtitles.IsChecked = true;
                Expect(dialog.Start.IsEnabled && dialog.Video.IsChecked == false &&
                    dialog.Status.Visibility == Visibility.Collapsed, "subtitle selection does not add a second explanation");
                dialog.Together.IsChecked = true;
                Expect(dialog.Subtitles.IsChecked == false && dialog.Together.IsChecked == true, "combined download selection");
                dialog.ShowTransfer(LinkKind.All);
                Expect(dialog.SendBack.Visibility == Visibility.Visible && dialog.Dismiss.Content.ToString() ==
                    (english ? "Cancel" : "取消") && dialog.Start.Visibility == Visibility.Collapsed &&
                    dialog.Dots.Children.Count == 6 && dialog.Dots.HorizontalAlignment == HorizontalAlignment.Center &&
                    dialog.Status.Visibility == Visibility.Collapsed, "six dots with background and cancel actions");
                dialog.EndTransfer();
                dialog.Link.Clear();
                Expect(!dialog.Start.IsEnabled, "clearing the link disables download");
            }
            finally { dialog.Close(); }
            var quick = new LinkDownloadWindow(style with { English = english }, quick: true);
            try
            {
                Expect(quick.LinkBox.Visibility == Visibility.Visible && quick.Choices.Visibility == Visibility.Collapsed &&
                    quick.Heading.Visibility == Visibility.Collapsed && quick.Actions.Visibility == Visibility.Collapsed &&
                    quick.Options.Visibility == Visibility.Collapsed && quick.SettingsPane.Visibility == Visibility.Collapsed &&
                    quick.Status.Visibility == Visibility.Collapsed && !quick.ShowInTaskbar && quick.Topmost,
                    "download hotkey shows only the link input");
                quick.Link.Text = "file:///example";
                quick.HandleCompactKey(Key.Enter, false);
                Expect(quick.Status.Visibility == Visibility.Visible && quick.Choices.Visibility == Visibility.Collapsed,
                    "unsupported links stay editable");
                quick.Link.Text = "https://example.org/fixture";
                quick.HandleCompactKey(Key.Enter, false);
                quick.HandleCompactKey(Key.Enter, true);
                quick.Frame.Measure(new Size(quick.Width, double.PositiveInfinity));
                Expect(quick.Choices.Visibility == Visibility.Visible && quick.LinkBox.Visibility == Visibility.Collapsed &&
                    quick.Status.Visibility == Visibility.Collapsed && quick.QuickMore.Visibility == Visibility.Visible &&
                    quick.Frame.DesiredSize.Height < 100 && quick.Width < 500,
                    "Enter reveals type choices without accessing the filesystem");
                quick.HandleCompactKey(Key.Escape, false);
                Expect(quick.Link.Text == "https://example.org/fixture" && quick.LinkBox.Visibility == Visibility.Visible &&
                    quick.Choices.Visibility == Visibility.Collapsed, "Escape returns to the editable link");
            }
            finally { quick.Close(); }
        }
    }

    private static void FeatureChecks()
    {
        FeatureLabelChecks();
        LinkDownloadChecks();
        var toolsOnly = KeyMap.Default.WithPins([]).WithRemoval(true).ChangePin(Feature.ImageTools, true);
        Expect(toolsOnly.Enabled(Feature.Scan) && toolsOnly.Enabled(Feature.ImageTools) &&
            !toolsOnly.ChangePin(Feature.Scan, false).Enabled(Feature.ImageTools),
            "screen grabs restores a capture mode and leaves with the last mode");
        foreach (var mode in new[] { Feature.Scroll, Feature.Record })
        {
            var alternate = KeyMap.Default.WithPins([mode]).WithRemoval(true).ChangePin(Feature.ImageTools, true);
            Expect(alternate.Enabled(Feature.ImageTools) && !alternate.Enabled(Feature.Scan) &&
                !alternate.ChangePin(mode, false).Enabled(Feature.ImageTools) &&
                toolsOnly.ChangePin(mode, true).ChangePin(Feature.Scan, false).Enabled(Feature.ImageTools),
                "screen grabs can use " + mode + " without enabling a new global key");
        }
        var trick = new Chord(Key.Space, ModifierKeys.Control);
        var explicitSpace = KeyMap.Default.WithKeys(Feature.Entry, [trick]);
        var upgradedSpace = explicitSpace.UpgradeDefaults();
        Expect(!explicitSpace.Valid && upgradedSpace.Valid && upgradedSpace.Entry == trick &&
            upgradedSpace.KeysFor(Feature.Trick).Single() != trick &&
            KeyMap.Default.WithKeys(Feature.Trick, []).UpgradeDefaults().KeysFor(Feature.Trick).Length == 0,
            "a new shortcut conflicts with Shuffle, an existing assignment wins migration, and clearing sticks");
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
            Feature.Translate, Feature.FileSearch })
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
        Expect(map.Valid && map.Voice == null && map.Save == default && map.Global().Count() == 8 &&
            map.Global().Select(k => k.Id).Distinct().Count() == 8 &&
            map.Registrations().Single(k => k.Action == Feature.Trick).Hotkey.ToString() == "Ctrl+Space" &&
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
        var retiredKey = new Chord(Key.G, ModifierKeys.Control | ModifierKeys.Shift);
        var previous = KeyMap.Default.WithPins([Feature.Uninstall, Feature.Entry])
            .WithKeys(Feature.Uninstall, [retiredKey]).UpgradeDefaults();
        Expect(!Features.All.Contains(Feature.Uninstall) && !previous.Enabled(Feature.Uninstall) &&
            !previous.MenuFeatures().Contains(Feature.Uninstall) && previous.Pins.SequenceEqual([Feature.Entry]) &&
            previous.WithKeys(Feature.Search, [retiredKey]).Valid &&
            !panel.HandleKey(Key.G, retiredKey.Modifiers, repeat: true) &&
            typeof(Desk).Assembly.GetType("Luobi.UninstallWindow") == null &&
            typeof(Desk).Assembly.GetType("Luobi.UninstallService") == null,
            "no uninstall implementation or shortcut remains, including when an old profile is loaded");
        var original = panel.Shortcuts;
        var legacy = original with { Favorites = null, InMore = [Feature.Search], FromMore = [Feature.Updates] };
        Expect(!legacy.Pins.Contains(Feature.Search) && legacy.Pins.Contains(Feature.Updates) &&
            legacy.Pins.Contains(Feature.FileSearch), "legacy layout becomes favorites before the first edit");
        var reduced = original.WithPins([Feature.Record, Feature.StartTyping, Feature.Simulate]).WithRemoval(true);
        var stored = reduced.PlaceOnHome(Feature.Record, false).PlaceOnHome(Feature.StartTyping, false);
        var reopened = System.Text.Json.JsonSerializer.Deserialize<KeyMap>(System.Text.Json.JsonSerializer.Serialize(stored))!;
        Expect(reopened.Valid && reopened.Pins.Length == 0 && reopened.InMenu(Feature.Record) &&
            reopened.InMenu(Feature.StartTyping) && !reopened.InMenu(Feature.Simulate) &&
            reopened.Global().SequenceEqual(reduced.Global()) &&
            Features.All.All(f => reopened.Enabled(f) == reduced.Enabled(f)) &&
            reopened.PlaceOnHome(Feature.Record, true).OnHome(Feature.Record) &&
            !reopened.WithKeys(Feature.Record, [reduced.Simulate]).Valid &&
            reopened.WithRemoval(false).InMenu(Feature.Voice),
            "a reduced installation keeps dragged tools and their key reservations across restarts");
        var retainedMode = reduced.ChangePin(Feature.ImageTools, true).ChangePin(Feature.Save, true)
            .PlaceOnHome(Feature.Record, false).ChangePin(Feature.Save, false);
        Expect(retainedMode.InMenu(Feature.Record) && retainedMode.OnHome(Feature.ImageTools) &&
            !retainedMode.Enabled(Feature.Scan), "an unrelated star cannot drop the capture launcher or revive Scan");
        var orphaned = original.WithPins([Feature.ImageTools, Feature.Trick, Feature.ClearRecent]);
        var confirmed = orphaned.WithRemoval(true);
        Expect(orphaned.InMenu(Feature.Scan) && orphaned.InMenu(Feature.Avatar) && orphaned.InMenu(Feature.Recent) &&
            confirmed.OnHome(Feature.Scan) && confirmed.OnHome(Feature.Avatar) && confirmed.OnHome(Feature.Recent) &&
            !confirmed.Enabled(Feature.Record) && !confirmed.Enabled(Feature.Scroll),
            "explicit removal keeps the required parents of tools dragged out of More");
        panel.Shortcuts = legacy.WithPins([Feature.Search, Feature.Scroll, Feature.Record, Feature.Save, Feature.ImageTools]);
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        Expect(panel.WebSearch.IsVisible && !panel.FindFilesButton.IsVisible && !panel.Scan.IsVisible &&
            panel.Favorites.Children.Count == 5 && panel.Shortcuts.Hint(Feature.Scan) == "Ctrl+4",
            "explicit stars replace the old menu placement and show independent capture actions");
        panel.Shortcuts = panel.Shortcuts.ChangePin(Feature.Search, false).ChangePin(Feature.VoiceSettings, true);
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        Expect(!panel.WebSearch.IsVisible && panel.Favorites.Children.OfType<Button>()
            .Count(b => b.Tag is Feature.VoiceSettings && b.IsVisible) == 1 &&
            panel.Shortcuts.MenuFeatures().Contains(Feature.Search) && !panel.Shortcuts.InMenu(Feature.VoiceSettings),
            "changing a star updates Home and More without a second drag");
        panel.Shortcuts = legacy.WithPins([]);
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        var emptyMenu = panel.Shortcuts.MenuFeatures().ToArray();
        Expect(!panel.FindFilesButton.IsVisible && !panel.Simulate.IsVisible && panel.Favorites.Children.Count == 0 &&
            emptyMenu.Length == emptyMenu.Distinct().Count() && emptyMenu.Contains(Feature.StartTyping) &&
            !emptyMenu.Any(f => f is Feature.Simulate or Feature.More or Feature.Desk or Feature.CopyNote ||
                Features.IsCapture(f)) && emptyMenu.Contains(Feature.Translate) == Features.TranslationAvailable,
            "empty stars put standalone tools in More without confirmation, result or duplicate actions");
        panel.Shortcuts = original;
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        Expect(!panel.Favorites.Children.OfType<Button>().Any(b => b.Tag is Feature.Uninstall),
            "the default toolbar has no uninstall command");
        Expect(Features.All.All(f => FeatureIcons.For(f).Bounds is { Width: > 0, Height: > 0, Right: <= 24.1, Bottom: <= 24.1 }),
            "every command has a usable vector icon");
        panel.Shortcuts = original.WithPins(Features.All);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        var allBottom = Features.All.Except(new[]
        {
            Feature.FileSearch, Feature.Appearance, Feature.Pin, Feature.Translate, Feature.Desk,
            Feature.Simulate, Feature.StartTyping, Feature.More, Feature.PinCapture, Feature.CopyCapture,
            Feature.CopyFull, Feature.CopyNote
        }).ToArray();
        Expect(panel.Viewport.ScrollableHeight < 1 && panel.Favorites.Children.Count == allBottom.Length && panel.Favorites.Children.OfType<Button>()
            .All(b => b.ContentTemplate != null && b.ToolTip is string { Length: > 0 }), "all pinned commands use labeled icons");
        CheckHomeCorner(panel, "all favorites");
        Save(panel, "all-favorites");
        Expect(ShowsKey(panel.Customize, "Ctrl+R") && ShowsKey(panel.Mic, "Ctrl+W") && ShowsKey(panel.Scan, "Ctrl+4"),
            "default shortcuts are readable beside the home icons");
        var tools = allBottom.Except(MoreCommands).ToArray();
        panel.Shortcuts = original.WithPins(new[] { Feature.More, Feature.Search, Feature.Recent }.Union(original.Pins).ToArray())
            .WithKeys(Feature.Appearance, [])
            .WithKeys(Feature.Search, [new(Key.G, ModifierKeys.Alt), new(Key.U, ModifierKeys.Control)])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control), new(Key.NumPad3, ModifierKeys.Alt)]);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        var translationButton = panel.FindName("TranslateButton") as Button;
        Button[] header = translationButton != null
            ? [panel.FindFilesButton, panel.Customize, panel.Pin, translationButton]
            : [panel.FindFilesButton, panel.Customize, panel.Pin];
        var last = header[^1];
        var end = last.TranslatePoint(new Point(last.ActualWidth, 0), panel.Header);
        var keyboard = panel.Simulate.TranslatePoint(new Point(), panel.Header);
        Expect(panel.Header.Children.Cast<UIElement>().Skip(1).Take(header.Length).SequenceEqual(header) &&
            (translationButton != null && panel.Header.Children.Contains(translationButton)) == Features.TranslationAvailable &&
            panel.FindFilesButton.ToolTip is "找个东西  Ctrl+G" && end.X <= keyboard.X,
            $"installed tools follow the logo and precede typing ({panel.FindFilesButton.ToolTip}, {end} to {keyboard})");
        var icons = panel.Favorites.Children.OfType<Button>().ToArray();
        Expect(icons.Length == tools.Length && icons[0] == panel.WebSearch && icons[1].Tag is Feature.Recent &&
            icons.All(b => b.IsVisible && b.ContentTemplate != null) && panel.FavoriteScroll.ScrollableHeight < 1 &&
            icons.Select(System.Windows.Automation.AutomationProperties.GetHelpText)
                .Select(h => h.Split('\n')[0].Split("  ")[0]).Order().SequenceEqual(tools.Select(f => Features.Name(f, false)).Order()),
            "starred tools appear once in the selected order");
        Save(panel, "favorites-workspace");
        Expect(panel.WebSearch.ToolTip is string searchHint && searchHint == "搜它  Alt+G" &&
            AutomationProperties.GetHelpText(panel.WebSearch).Contains("必应") &&
            icons.All(b => b.ToolTip is string tip && !tip.Contains('\n')) &&
            panel.More.ToolTip is string more && !more.Contains("Ctrl+F6") && !more.Contains("NumPad3") && !ShowsKey(panel.More, "Ctrl+F6") &&
            !panel.More.Resources.Contains(FeatureIcons.ShortcutVisibility) &&
            panel.FoldButton.ToolTip as string == panel.FindResource("Text.HideHint").ToString() &&
            !ShowsKey(panel.FoldButton, panel.Shortcuts.Hint(Feature.Desk)) &&
            AutomationProperties.GetAcceleratorKey(panel.More) == "Ctrl+F6" &&
            AutomationProperties.GetAcceleratorKey(panel.FoldButton) == panel.Shortcuts.Hint(Feature.Desk) &&
            !ShowsKey(panel.More, "Alt+NumPad3") && !ShowsKey(panel.Customize, "Ctrl+R") &&
            panel.Customize.ToolTip is "皮肤" && ShowsKey(panel.WebSearch, "Alt+G") &&
            searchHint.Contains("Alt+G") && !searchHint.Contains("Ctrl+U"),
            "More and Hide have no visible shortcut labels or key tooltips, while other tools retain their hints");
        bool pinned = panel.Topmost;
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(panel.Topmost != pinned && panel.Pin.ToolTip is "钉住  Ctrl+T" &&
            AutomationProperties.GetName(panel.Pin).Contains(pinned ? "已关闭" : "已开启"),
            "pin icon follows the window state");
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#if LEFTY_LITE
        Expect(translationButton == null && !panel.HandleKey(Key.Q, ModifierKeys.Control) &&
            panel.FindName("Translation") == null, "no translation icon, preview or hotkey in the Lite workspace");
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
            !icons.Any(b => b.Tag is Feature.Uninstall) && panel.FindFilesButton.IsVisible &&
            !menu.Items.OfType<MenuItem>().Any(i => i.Tag is Feature.Uninstall or Feature.FileSearch),
            "file search stays on the home screen and the retired command is absent");
        Expect(!menu.Items.OfType<MenuItem>().Any(item => item.Tag is Feature.Simulate or Feature.StartTyping) &&
            panel.Simulate.IsVisible && !panel.HandleKey(Key.D5, ModifierKeys.Control),
            "a pinned typing request never duplicates the temporary confirmation in More");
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
            panel.Shortcuts = panel.Shortcuts.WithPins([Feature.Search, Feature.Recent]).WithRemoval(true);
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
            panel.Shortcuts = panel.Shortcuts.WithRemoval(false).WithPins(pins);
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
