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
        Feature.VoiceSettings, Feature.FileSearch, Feature.Tutorial, Feature.Uninstall, Feature.Updates,
        Feature.ResetAppearance, Feature.CopyNote, Feature.ClearRecent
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
        var saveOnly = KeyMap.Default.WithPins([]).WithRemoval(true).ChangePin(Feature.Save, true);
        Expect(saveOnly.Valid && saveOnly.Pins.SequenceEqual(new[] { Feature.Save }) &&
            !saveOnly.Global().Any() && saveOnly.Local(KeyScope.Workspace)[saveOnly.Save] == Feature.Save,
            "workspace Save remains available without enabling the Quick note global shortcut");
        var quickKey = new Chord(Key.F7, ModifierKeys.Alt);
        foreach (var f in new[] { Feature.Appearance, Feature.Copy, Feature.Pin, Feature.Follow, Feature.Drag,
            Feature.Search, Feature.StartTyping, Feature.VoiceSettings, Feature.ImageTools, Feature.More,
            Feature.Tutorial, Feature.Updates, Feature.ResetAppearance, Feature.Favorites, Feature.Shortcuts,
            Feature.Translate, Feature.Uninstall, Feature.FileSearch })
        {
            var shared = KeyMap.Default.WithKeys(f, [quickKey]);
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
            .WithPins([Feature.More, Feature.Recent, Feature.Follow]);
        Expect(map.Valid && map.Voice == null && map.Save == default && map.Global().Count() == 29 &&
            map.Global().Select(k => k.Id).Distinct().Count() == 29, "multiple global aliases, unique ids and empty keys");
        Expect(!map.WithKeys(Feature.Search, [chords[20]]).Valid &&
            !map.WithKeys(Feature.Scan, [new(Key.F12, ModifierKeys.Control)]).Valid &&
            !map.WithKeys(Feature.Search, [chords[1], chords[1]]).Valid,
            "global, duplicate and reserved key conflicts");
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            Expect(AppearanceStore.Save(file, new(Appearance.Default, map)), "save extended map");
            var saved = AppearanceStore.Load(file).Shortcuts;
            Expect(saved != null && saved.Pins.SequenceEqual(map.Pins) &&
                Features.All.All(f => saved.KeysFor(f).SequenceEqual(map.KeysFor(f))), "restart retains actions and pin order");
            Expect(AppearanceStore.Save(file, new(Appearance.Default, map.WithPins([]))) &&
                AppearanceStore.Load(file).Shortcuts?.Pins.Length == 0, "empty favorites survive restart");
            var custom = map with
            {
                HomeOrder = [Feature.Recent, Feature.Entry, Feature.Follow],
                HeaderOrder = [Feature.Pin, Feature.FileSearch]
            };
            Expect(AppearanceStore.Save(file, new(Appearance.Default, custom)) &&
                AppearanceStore.Load(file).Shortcuts is { } loaded &&
                loaded.HomeOrder!.SequenceEqual(custom.HomeOrder) &&
                loaded.HeaderOrder!.SequenceEqual(custom.HeaderOrder) &&
                loaded.WithRemoval(true).WithRemoval(false).HomeOrder!.SequenceEqual(custom.HomeOrder),
                "icon positions survive restart and hiding or restoring tools");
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
        Expect(Features.All.All(f => FeatureIcons.For(f).Bounds is { Width: > 0, Height: > 0, Right: <= 24.1, Bottom: <= 24.1 }),
            "every command has a usable vector icon");
        panel.Shortcuts = original.WithPins(Features.All);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        var tools = Features.All.Except(MoreCommands).Except(new[]
        {
            Feature.Appearance, Feature.Pin, Feature.Translate, Feature.Desk, Feature.Save,
            Feature.Simulate, Feature.StartTyping, Feature.More, Feature.ImageTools, Feature.Scroll,
            Feature.Record, Feature.PinCapture, Feature.CopyCapture, Feature.CopyFull
        }).ToArray();
        Expect(panel.Viewport.ScrollableHeight < 1 && panel.Favorites.Children.Count == tools.Length && panel.Favorites.Children.OfType<Button>()
            .All(b => b.ContentTemplate != null && b.ToolTip is string { Length: > 0 }), "all pinned commands use labeled icons");
        Save(panel, "all-favorites");
        Expect(ShowsKey(panel.Customize, "Ctrl+R") && ShowsKey(panel.Mic, "Ctrl+W") && ShowsKey(panel.Scan, "Ctrl+4"),
            "default shortcuts are readable beside the home icons");
        panel.Shortcuts = original.WithPins([Feature.More, Feature.Follow, Feature.Recent])
            .WithKeys(Feature.Appearance, [])
            .WithKeys(Feature.Follow, [new(Key.G, ModifierKeys.Alt), new(Key.U, ModifierKeys.Control)])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control), new(Key.NumPad3, ModifierKeys.Alt)]);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        Expect(panel.Header.Children.Cast<UIElement>().Skip(1).Take(4).SequenceEqual(
            new[] { panel.FindFilesButton, panel.Customize, panel.Pin, panel.TranslateButton }) &&
            panel.FindFilesButton.ToolTip is "查找文件" &&
            panel.TranslateButton.TranslatePoint(new Point(panel.TranslateButton.ActualWidth, 0), panel.Header).X <=
                panel.Simulate.TranslatePoint(new Point(), panel.Header).X, "file search, language, pin and translation follow the logo");
        var icons = panel.Favorites.Children.OfType<Button>().ToArray();
        Expect(icons.Length == tools.Length && icons[0] == panel.Follow && icons[1].Tag is Feature.Recent &&
            icons.All(b => b.IsVisible && b.ContentTemplate != null) && panel.FavoriteScroll.ScrollableHeight < 1 &&
            icons.Select(System.Windows.Automation.AutomationProperties.GetHelpText)
                .Select(h => h.Split('\n')[0].Split("  ")[0]).Order().SequenceEqual(tools.Select(f => Features.Name(f, false)).Order()),
            "all home icons appear once, favorites first");
        Save(panel, "favorites-workspace");
        Expect(panel.WebSearch.ToolTip is string searchHint && searchHint.Contains("必应") && searchHint.Contains("整份草稿") &&
            panel.More.ToolTip is string more && more.Contains("Ctrl+F6 / Alt+NumPad3") && ShowsKey(panel.More, "Ctrl+F6") &&
            !ShowsKey(panel.More, "Alt+NumPad3") && !ShowsKey(panel.Customize, "Ctrl+R") &&
            panel.Customize.ToolTip is "语言与主题" && ShowsKey(panel.Follow, "Alt+G"),
            "rebinding updates primary labels and full tooltips, clearing a key removes the label");
        bool pinned = panel.Topmost;
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(panel.Topmost != pinned && panel.Pin.ToolTip is "置顶" &&
            AutomationProperties.GetName(panel.Pin).Contains(pinned ? "已关闭" : "已开启"),
            "pin icon follows the window state");
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (bool enabled in new[] { true, false })
        {
            panel.FollowClick(null, null);
            Expect(!panel.Status.IsVisible && panel.Follow.ToolTip is string follow && follow.Contains("双光标") &&
                follow.Contains("Alt+G / Ctrl+U") &&
                AutomationProperties.GetName(panel.Follow).Contains(enabled ? "已开启" : "已关闭"),
                "dual cursor changes state without adding an instruction row");
        }
        if (panel.Topmost != pinned) panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (bool enabled in new[] { true, false })
        {
            panel.ConfigureTranslation(enabled, false);
            Expect(panel.TranslateButton.Content is "中英互译" && panel.TranslateButton.ToolTip is "中英互译" &&
                AutomationProperties.GetName(panel.TranslateButton).Contains(enabled ? "已开启" : "已关闭") &&
                !panel.Status.IsVisible, "translation state stays on the icon and in its accessible name");
        }
        Expect(!panel.HandleKey(Key.E, ModifierKeys.Control) && !panel.HandleKey(Key.F6, ModifierKeys.Control, true) &&
            panel.HandleKey(Key.NumPad3, ModifierKeys.Alt) && panel.More.ContextMenu is { IsOpen: true } &&
            !panel.Drawer.IsVisible, "custom alias and IME safety");
        var menu = panel.More.ContextMenu!;
        Expect(menu.Items.OfType<MenuItem>().Select(item => (Feature)item.Tag).SequenceEqual(MoreCommands),
            "the keyboard shortcut opens the same menu without capture commands");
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
        CheckHomeOrder(panel);
        panel.Shortcuts = original.WithPins([]).WithRemoval(true);
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        Expect(!panel.Pick.IsVisible && panel.Favorites.Children.Count == 0 && !panel.More.IsVisible &&
            !panel.FindFilesButton.IsVisible, "empty toolbar hides the empty menu and disabled file search");
        panel.Shortcuts = original;
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
    }

    private static void CheckHomeOrder(Desk panel)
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
            panel.UpdateLayout();
            panel.PressHomeIcon(panel.Favorites, Center(panel.Follow));
            Expect(!panel.ReleaseHomeIcon(Center(panel.Follow)), "short press still reaches the regular button");
            panel.PressHomeIcon(panel.Favorites, Center(panel.DragText));
            Expect(!panel.MoveHomeIcon(Center(panel.Follow)) && !panel.ReleaseHomeIcon(Center(panel.Follow)),
                "dragging text before the hold threshold remains available");
            panel.PressHomeIcon(panel.Favorites, Center(panel.Follow));
            panel.BeginHomeReorder();
            Expect(panel.HandleKey(Key.Escape, ModifierKeys.None) && panel.IsVisible && edits == 0,
                "Escape cancels the hold without closing the desk");
            panel.PressHomeIcon(panel.Favorites, Center(panel.Follow));
            panel.BeginHomeReorder();
            Expect(panel.ReleaseHomeIcon(Center(panel.Pin)) && edits == 0, "dropping outside the toolbar cancels");
            panel.PressHomeIcon(panel.Favorites, Center(panel.Follow));
            panel.BeginHomeReorder();
            Expect(Center(original[^1]).Y > Center(panel.Follow).Y &&
                panel.MoveHomeIcon(Center(original[^1])) && panel.ReleaseHomeIcon(Center(original[^1])) && edits == 1 &&
                panel.Favorites.Children.OfType<Button>().Last() == panel.Follow, "move an icon across wrapped rows");
            panel.Favorites.ClearValue(FrameworkElement.MaxWidthProperty);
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
            Expect(panel.Favorites.Children.Count == 2 && panel.Favorites.Children[1] == panel.Follow &&
                !panel.FindFilesButton.IsVisible, "saved order only renders enabled features");
            var hidden = panel.Shortcuts.HomeOrder![1..^1];
            panel.PressHomeIcon(panel.Favorites, Center(panel.Follow));
            panel.BeginHomeReorder();
            Expect(panel.ReleaseHomeIcon(Center((Button)panel.Favorites.Children[0])) && edits == 3 &&
                panel.Shortcuts.HomeOrder![1..^1].SequenceEqual(hidden),
                "moving visible icons keeps the slots of hidden tools");
            panel.Shortcuts = panel.Shortcuts.WithRemoval(false);
            panel.UpdateShortcutHints();
            panel.UpdateLayout();
            Expect(panel.Header.Children[1] == panel.Pin && panel.Favorites.Children[0] == panel.Follow &&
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
