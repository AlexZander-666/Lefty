using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static readonly Point[] Ticket = {
        new(0,0), new(1,0), new(1,.4), new(.93,.5), new(1,.6),
        new(1,1), new(0,1), new(0,.6), new(.07,.5), new(0,.4)
    };

    private static void PreferenceChecks()
    {
        var host = new Window();
        Palette.Apply(host, Appearance.Default);
        CheckThemePalette(host, Appearance.Default);
        var paper = (SolidColorBrush)host.Resources["Paper"];
        Palette.Apply(host, Appearance.Default with { English = true });
        Expect(paper.IsFrozen && ReferenceEquals(paper, host.Resources["Paper"]) &&
            host.Resources["English"] is true, "language switches reuse unchanged palette resources");
        var dark = Appearance.Default with { Dark = true };
        Palette.Apply(host, dark);
        CheckThemePalette(host, dark);
        Expect(((SolidColorBrush)host.Resources["Paper"]).Color != paper.Color, "changed palette replaces brush");
        foreach (bool english in new[] { false, true })
        {
            var ivory = Appearance.Default with { Ivory = true, English = english, Accent = "#2E619A" };
            Palette.Apply(host, ivory);
            CheckThemePalette(host, ivory);
            Expect((string)host.Resources["Text.Ivory"] == (english ? "Ivory" : "米白"),
                "the existing third-theme setting now names ivory in both languages");
        }
        host.Close();
        var directory = Directory.CreateTempSubdirectory("Luobi-appearance-");
        string file = Path.Combine(directory.FullName, "appearance.json");
        try
        {
            Expect(AppearanceStore.Load(file) == AppearanceProfile.Default, "fresh preferences");
            var style = new Appearance(true, "#BAE0EA", Ticket, 1.8);
            Expect(AppearanceStore.Save(file, new(style)), "save custom silhouette");
            var loaded = AppearanceStore.Load(file).Current;
            Expect(loaded.Dark && loaded.Accent == style.Accent && loaded.Aspect == style.Aspect &&
                loaded.Outline.SequenceEqual(Ticket), "restart restores vertices and colors");
            Expect(!AppearanceStore.Save(file, new(style with { Accent = "#AABBZZ" })) &&
                AppearanceStore.Load(file).Current.Dark, "invalid edit leaves saved profile intact");
            var shortcuts = KeyMap.Default with { Recent = new(System.Windows.Input.Key.R, System.Windows.Input.ModifierKeys.Alt) };
            var current = Appearance.Default with { Ivory = true, English = true };
            void Legacy(Appearance selected, bool preview, Appearance? saved) =>
                File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(new
                    { Current = selected, ProPreview = preview, SavedPro = saved, Shortcuts = shortcuts }));
            Legacy(current, false, style);
            var restored = AppearanceStore.Load(file);
            Expect(restored.Current is { Ivory: true, Dark: false, English: true } && restored.Shortcuts == shortcuts &&
                restored.Current.Accent == style.Accent && restored.Current.Outline.SequenceEqual(Ticket) &&
                restored.Current.Aspect == style.Aspect, "legacy hidden design respects the active theme, language and shortcuts");
            Expect(AppearanceStore.Save(file, restored) && !File.ReadAllText(file).Contains("Pro") &&
                AppearanceStore.Load(file).Current.Outline.SequenceEqual(Ticket), "resaving removes legacy plan data");
            Legacy(current, false, null);
            Expect(AppearanceStore.Load(file).Current is { Ivory: true, English: true, Outline.Length: 0 },
                "legacy basic preferences without a parked design stay intact");
            Legacy(style, true, null);
            Expect(AppearanceStore.Load(file).Current is { Dark: true } active && active.Outline.SequenceEqual(Ticket) &&
                active.Accent == style.Accent, "legacy active custom design stays intact");
            File.WriteAllText(file, "{");
            Expect(AppearanceStore.Load(file) == AppearanceProfile.Default, "damaged preferences recover");
            File.WriteAllText(file, new string(' ', 270_000));
            Expect(AppearanceStore.Load(file) == AppearanceProfile.Default, "oversize preferences recover");
            Expect(AppearanceStore.Save(file, AppearanceProfile.Default) &&
                AppearanceStore.Load(file).Current.Outline.Length == 0, "reset persists");
            Expect(Palette.OnAccent(Colors.Yellow) == Colors.Black && Palette.OnAccent(Colors.Navy) == Colors.White,
                "accent contrast on light and dark colors");
        }
        finally { File.Delete(file); directory.Delete(); }
    }

    private static void CheckThemePalette(Window window, Appearance style)
    {
        // These are the original ivory tokens, independent of any legacy custom tint.
        void Check(string key, byte light, byte dark, Color ivory)
        {
            byte tone = style.Dark ? dark : light;
            var expected = style.Ivory ? ivory : Color.FromRgb(tone, tone, tone);
            Expect(window.Resources[key] is SolidColorBrush { Color: var actual } && actual == expected,
                $"{window.GetType().Name} {key} matches {expected} after changing the theme");
        }
        Check("Paper", 255, 35, Color.FromRgb(247, 243, 232));
        Check("Layer", 241, 54, Color.FromRgb(236, 230, 215));
        Check("Ink", 32, 244, Color.FromRgb(48, 45, 38));
        Check("Secondary", 99, 189, Color.FromRgb(102, 95, 82));
        Check("Edge", 224, 70, Color.FromRgb(213, 205, 187));
        Check("Stage", 238, 18, Color.FromRgb(231, 225, 209));
        Check("Accent", 32, 241, Color.FromRgb(48, 45, 38));
        Check("OnAccent", 255, 0, Colors.White);
        Expect(window.Resources["TipRed"] is SolidColorBrush { Color: var heart } &&
            heart == Color.FromRgb(242, 56, 79), "theme switches keep the original red tip heart");
    }

    private static async Task AppearanceChecks(Desk panel)
    {
        async Task Render()
        {
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
        }
        // Recorder fixtures can finish with no active WPF window. A popup
        // on an inactive owner closes before its first layout pass.
        panel.Reveal();
        await Render();
        Expect(panel.IsActive && panel.Editor.IsVisible && panel.Mic.IsVisible && panel.Scan.IsVisible &&
            (panel.FindName("TranslateButton") is Button { IsVisible: true }) == Features.TranslationAvailable &&
            !panel.Shortcuts.Enabled(Feature.Pick) && !panel.Shortcuts.Enabled(Feature.Deliver) &&
            panel.FindFilesButton.IsVisible && !panel.WebSearch.IsVisible && !panel.Status.IsVisible,
            "Home keeps local file search and moves web search into More without target controls");
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Render();
        var menu = panel.More.ContextMenu ?? throw new InvalidOperationException(
            $"Workspace menu closed before layout (active={panel.IsActive}).");
        var items = menu.Items.OfType<MenuItem>().ToArray();
        Expect(menu.IsOpen && panel.Header.Children.Contains(panel.Mic) && panel.Header.Children.Contains(panel.FindFilesButton) &&
            panel.Favorites.Children.Contains(panel.Scan) && panel.Favorites.Children.Contains(panel.Simulate) &&
            items.Single(item => item.Tag is Feature.Search).Header is "搜它" && items.Select(item => item.Header)
                .SequenceEqual(StockMoreItems.Select(f => Features.Name(f, false))),
            "More presents the Chinese commands and leaves primary tools on the toolbar");
        Expect(!panel.Customize.IsVisible && items.Single(item => item.Tag is Feature.Appearance).Header is "皮肤" &&
            !panel.Shortcuts.Enabled(Feature.Help),
            "appearance and language remain available without retired tools");
        bool requested = false;
        void Request() => requested = true;
        panel.UpdatesRequested += Request;
        items.Single(item => item.Tag is Feature.Updates).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        panel.UpdatesRequested -= Request;
        Expect(requested && !menu.IsOpen, "update command dispatches and closes More");
        Save(panel, "more");
        panel.Editor.Text = "保留草稿与选区";
        panel.Editor.Select(2, 2);
        var style = new Appearance(true, "#E9D4AD", Ticket, 1.8);
        panel.ApplyAppearance(style);
        await Render();
        Save(panel, "custom");
        Expect(panel.Editor.SelectedText == "草稿" && panel.FindFilesButton.IsVisible && panel.Shortcuts.InMenu(Feature.Search),
            "customizations preserve selection, local search and the web search menu entry");
        Expect(panel.Shell.Clip == null && panel.OutlineEdge.Data == null && panel.Edges.IsVisible &&
            panel.Surface.CornerRadius == new CornerRadius(18) && panel.Surface.Effect == null,
            "the rounded workspace avoids a blur pass and old outlines cannot clip its contents");
        Expect(panel.Editor.IsVisible && panel.Editor.ActualWidth > 250 && panel.Viewport.ScrollableHeight < 1,
            "custom window fits core controls");
        Expect(!panel.HandleKey(Key.E, ModifierKeys.Control) && !panel.Drawer.IsVisible,
            "Ctrl+E cannot open revision tools");
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Render();
        Save(panel, "custom-more");
        Expect(!panel.Drawer.IsVisible && panel.Shell.Clip == null && panel.Editor.SelectedText == "草稿" &&
            panel.More.ContextMenu is { IsOpen: true } && !panel.Status.IsVisible, "More keeps the rectangular draft and selection intact");
        Expect(panel.Shortcuts.Hint(Feature.Translate) == (Features.TranslationAvailable ? "Ctrl+Q" : "") &&
            panel.HandleKey(Key.Q, ModifierKeys.Control, repeat: true) == Features.TranslationAvailable &&
            !panel.HandleKey(Key.D, ModifierKeys.Control) && !panel.BindingRow.IsVisible && !panel.Drawer.IsVisible,
            "Ctrl+Q only runs with translation installed and Ctrl+D stays in history without binding a target");
        panel.Fold();
        panel.Reveal();
        panel.ApplyAppearance(Appearance.Default);
        await Render();
        Expect(panel.Shell.Clip == null && panel.Editor.Text == "保留草稿与选区",
            $"restore rectangular window without losing draft (unclipped={panel.Shell.Clip == null}, length={panel.Editor.Text.Length})");
        Expect(panel.Editor.IsKeyboardFocused, "restore draft keyboard focus, active=" + panel.IsActive);
        Expect(!panel.HandleKey(Key.D, ModifierKeys.Control) &&
            !panel.HandleKey(Key.Enter, ModifierKeys.Control) && !panel.HandleKey(Key.Enter, ModifierKeys.None) &&
            !panel.HandleKey(Key.OemComma, ModifierKeys.Control) &&
            panel.HandleKey(Key.D1, ModifierKeys.Control | ModifierKeys.Shift, repeat: true) &&
            !panel.HandleKey(Key.D1, ModifierKeys.Control | ModifierKeys.Shift, imeActive: true) &&
            !panel.HandleKey(Key.Q, ModifierKeys.Control, imeActive: true) &&
            !panel.HandleKey(Key.ImeProcessed, ModifierKeys.Control) &&
            !panel.HandleKey(Key.C, ModifierKeys.Control) && !panel.Drawer.IsVisible,
            "the tutorial shortcut respects composition and native editing keys are left alone");
        Expect(panel.HandleKey(Key.R, ModifierKeys.Control) && panel.IsEnabled && panel.IsVisible && !panel.IsModal,
            "Ctrl+R opens appearance without disabling Home");
        var studio = Application.Current.Windows.OfType<Studio>().Single(w => w.IsVisible);
        panel.RunFeature(Feature.Appearance);
        Expect(Application.Current.Windows.OfType<Studio>().Single(w => w.IsVisible) == studio,
            "reopening appearance reuses the editor");
        studio.Close();
        panel.Editor.Select(2,2);
        panel.ApplyAppearance(Appearance.Default with { Ivory = true, English = true });
        await Render();
        Expect(panel.Title == "Lefty" && panel.Editor.SelectedText == "草稿" &&
            ((SolidColorBrush)panel.Surface.Background).Color == Color.FromRgb(247,243,232), "live language and ivory paper");
        panel.Editor.Text = "Bring the blue notebook.";
        panel.Editor.CaretIndex = panel.Editor.Text.Length;
        async Task CheckEnglish(string state)
        {
            await Render();
            Save(panel, state);
            EnglishSurface(panel, state);
        }
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckEnglish("more-en");
        Expect(panel.More.ContextMenu is { IsOpen: true } englishMenu && englishMenu.Items.OfType<MenuItem>()
            .Select(item => item.Header).SequenceEqual(StockMoreItems.Select(f => Features.Name(f, true))),
            "More presents each English command including voice settings and updates");
        Expect(!panel.Customize.IsVisible && panel.More.ContextMenu!.Items.OfType<MenuItem>()
            .Single(item => item.Tag is Feature.Appearance).Header is "Make It Mine",
            "English appearance command appears once in More");
        Expect(!panel.HandleKey(Key.E, ModifierKeys.Control) && panel.Editor.Text == "Bring the blue notebook.",
            "the retired revision key leaves the draft untouched in the English drawer");
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckEnglish("english");
        Expect(panel.Editor.IsKeyboardFocused && InputMethod.GetIsInputMethodEnabled(panel.Editor) &&
            panel.Mic.IsVisible,
            "English workspace keeps native input focus and offers dictation");
        panel.Fold();
        panel.Reveal();
        await panel.ReadPng(Sample());
        Expect(panel.FindOcr.IsVisible && panel.Results.Children.OfType<OcrTiles>().Any(), "English OCR returns selectable text");
        await CheckEnglish("capture-en");
        panel.Fold();
        panel.Reveal();
        panel.ApplyAppearance(Appearance.Default);
        await Render();
        panel.Editor.Clear();
        panel.Editor.IsUndoEnabled = false;
        panel.Editor.IsUndoEnabled = true;
        await InputChecks(panel);
    }
}
