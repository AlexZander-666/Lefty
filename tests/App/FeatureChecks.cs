using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static readonly Feature[] MoreCommands =
    [
        Feature.Favorites, Feature.Shortcuts, Feature.Desk, Feature.Save, Feature.VoiceSettings,
        Feature.FileSearch, Feature.Tutorial, Feature.Uninstall, Feature.Updates, Feature.ResetAppearance, Feature.CopyNote, Feature.ClearRecent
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
        }
        finally { File.Delete(file); }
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
        var tools = Features.All.Except(MoreCommands.Skip(2)).Except(new[]
        {
            Feature.Appearance, Feature.Pin, Feature.Translate,
            Feature.Simulate, Feature.StartTyping, Feature.More, Feature.ImageTools, Feature.Scroll,
            Feature.Record, Feature.PinCapture, Feature.CopyCapture, Feature.CopyFull
        }).ToArray();
        Expect(panel.Viewport.ScrollableHeight < 1 && panel.Favorites.Children.Count == tools.Length && panel.Favorites.Children.OfType<Button>()
            .All(b => b.ContentTemplate != null && b.ToolTip is string { Length: > 0 }), "all pinned commands use labeled icons");
        Save(panel, "all-favorites");
        panel.Shortcuts = original.WithPins([Feature.More, Feature.Follow, Feature.Recent])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control), new(Key.NumPad3, ModifierKeys.Alt)]);
        panel.UpdateShortcutHints();
        await panel.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        panel.UpdateLayout();
        Expect(panel.Header.Children.Cast<UIElement>().Skip(1).Take(3).SequenceEqual(
            new[] { panel.Customize, panel.Pin, panel.TranslateButton }) &&
            panel.TranslateButton.TranslatePoint(new Point(panel.TranslateButton.ActualWidth, 0), panel.Header).X <=
                panel.Simulate.TranslatePoint(new Point(), panel.Header).X, "language, pin and translation follow the logo");
        var icons = panel.Favorites.Children.OfType<Button>().ToArray();
        Expect(icons.Length == tools.Length && icons[0] == panel.Follow && icons[1].Tag is Feature.Recent &&
            icons.All(b => b.IsVisible && b.ContentTemplate != null) && panel.FavoriteScroll.ScrollableHeight < 1 &&
            icons.Select(System.Windows.Automation.AutomationProperties.GetHelpText)
                .Select(h => h.Split('\n')[0].Split("  ")[0]).Order().SequenceEqual(tools.Select(f => Features.Name(f, false)).Order()),
            "all home icons appear once, favorites first");
        Save(panel, "favorites-workspace");
        Expect(panel.WebSearch.ToolTip is string searchHint && searchHint.Contains("必应") && searchHint.Contains("整份草稿") &&
            panel.More.ToolTip is "更多" && icons.All(b => b.ToolTip is string text && !text.Contains("Ctrl+")),
            "keep search scope and omit keyboard hints, including remapped shortcuts");
        bool pinned = panel.Topmost;
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(panel.Topmost != pinned && panel.Pin.ToolTip is "置顶" &&
            AutomationProperties.GetName(panel.Pin).Contains(pinned ? "已关闭" : "已开启"),
            "pin icon follows the window state");
        panel.Pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach (bool enabled in new[] { true, false })
        {
            panel.FollowClick(null, null);
            Expect(!panel.Status.IsVisible && panel.Follow.ToolTip is "双光标" &&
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
        panel.Shortcuts = original.WithPins([]).WithRemoval(true);
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
        Expect(!panel.Pick.IsVisible && panel.Favorites.Children.Count == 0 && panel.More.IsVisible,
            "empty toolbar still has a recovery route");
        panel.Shortcuts = original;
        panel.UpdateShortcutHints();
        panel.UpdateLayout();
    }
}
