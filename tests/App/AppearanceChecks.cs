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
            File.WriteAllText(file, new string(' ', 100_000));
            Expect(AppearanceStore.Load(file) == AppearanceProfile.Default, "oversize preferences recover");
            Expect(AppearanceStore.Save(file, AppearanceProfile.Default) &&
                AppearanceStore.Load(file).Current.Outline.Length == 0, "reset persists");
            Expect(Palette.OnAccent(Colors.Yellow) == Colors.Black && Palette.OnAccent(Colors.Navy) == Colors.White,
                "accent contrast on light and dark colors");
        }
        finally { File.Delete(file); directory.Delete(); }
    }

    private static async Task AppearanceChecks(Desk panel)
    {
        async Task Render()
        {
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
        }
        Expect(panel.Editor.IsVisible && panel.Pick.IsVisible && !panel.Write.IsVisible &&
            !panel.Follow.IsVisible && !panel.Status.IsVisible, "minimal unbound surface");
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Render();
        Expect(panel.Follow.IsVisible && panel.Customize.IsVisible && panel.DragText.IsVisible, "more reveals tools");
        Save(panel, "more");
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        panel.Editor.Text = "保留草稿与选区";
        panel.Editor.Select(2, 2);
        var style = new Appearance(true, "#E9D4AD", Ticket, 1.8);
        panel.ApplyAppearance(style);
        await Render();
        Save(panel, "custom");
        Expect(panel.Editor.SelectedText == "草稿" && !panel.Follow.IsVisible, "customizations preserve selection");
        Expect(panel.Shell.Clip != null && panel.Shell.InputHitTest(new Point(3, panel.Shell.ActualHeight / 2)) == null,
            "notch excludes input outside silhouette");
        Expect(panel.Editor.IsVisible && panel.Editor.ActualWidth > 250 && panel.Viewport.ScrollableHeight < 1,
            "custom window fits core controls");
        Expect(panel.HandleKey(Key.E, ModifierKeys.Control), "Ctrl+E opens revision tools");
        await Render();
        Save(panel, "custom-tools");
        Expect(panel.New.IsKeyboardFocused, "custom tools retain input focus");
        Expect(!panel.HandleKey(Key.D, ModifierKeys.Control), "Ctrl+D never writes from a tool field");
        panel.Fold();
        panel.Reveal();
        panel.ApplyAppearance(Appearance.Default);
        await Render();
        Expect(panel.Shell.Clip == null && panel.Editor.Text == "保留草稿与选区" && panel.Editor.IsKeyboardFocused,
            "restore rectangular window without losing draft");
        Expect(!panel.HandleKey(Key.D, ModifierKeys.Control) &&
            !panel.HandleKey(Key.Enter, ModifierKeys.Control) && !panel.HandleKey(Key.Enter, ModifierKeys.None) &&
            !panel.HandleKey(Key.OemComma, ModifierKeys.Control) &&
            !panel.HandleKey(Key.D1, ModifierKeys.Control | ModifierKeys.Shift) &&
            !panel.HandleKey(Key.Q, ModifierKeys.Control, imeActive: true) &&
            !panel.HandleKey(Key.ImeProcessed, ModifierKeys.Control) &&
            !panel.HandleKey(Key.C, ModifierKeys.Control) && !panel.Drawer.IsVisible,
            "unbound insert, old shortcuts, IME and native editing keys are left alone");
        bool sawStudio = false;
        _ = panel.Dispatcher.InvokeAsync(() =>
        {
            var studio = panel.OwnedWindows.OfType<Studio>().FirstOrDefault();
            sawStudio = studio?.IsVisible == true;
            studio?.Close();
        }, DispatcherPriority.ApplicationIdle);
        Expect(panel.HandleKey(Key.B, ModifierKeys.Control) && sawStudio, "Ctrl+B opens appearance");
        panel.Editor.Select(2,2);
        panel.ApplyAppearance(Appearance.Default with { Ivory = true, English = true });
        await Render();
        Expect(panel.Title == "Zephyr" && panel.Pick.Content is "Pick target" && panel.Editor.SelectedText == "草稿" &&
            ((SolidColorBrush)panel.Surface.Background).Color == Color.FromRgb(247,243,232), "live language and full ivory palette");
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
        panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        panel.InputMenu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckEnglish("english");
        Expect(panel.LatinPad.IsVisible && panel.LatinPad.IsKeyboardFocusWithin, "English UI opens English input first");
        Expect(panel.HandleKey(Key.W, ModifierKeys.Control) && panel.InkPad.IsVisible, "Ctrl+W opens ink");
        await CheckEnglish("ink-en");
        Expect(panel.HandleKey(Key.R, ModifierKeys.Control) && panel.Symbols.IsVisible, "Ctrl+R opens symbols");
        await CheckEnglish("symbols-en");
        Expect(((Button)panel.Characters.Children[0]).Content is ",", "English punctuation palette");
        Expect(panel.HandleKey(Key.F, ModifierKeys.Control) && panel.LatinPad.IsVisible, "Ctrl+F opens English");
        Expect(panel.HandleKey(Key.Q, ModifierKeys.Control) && panel.PinyinPad.IsVisible, "Ctrl+Q opens Pinyin");
        await CheckEnglish("pinyin-en");
        var map = panel.Shortcuts;
        panel.Shortcuts = KeyMap.Default with
        {
            Entry = new(System.Windows.Input.Key.K, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt)
        };
        panel.ShowHelp();
        var notes = panel.Results.Children.OfType<TextBlock>().Select(item => item.Text).ToArray();
        Expect(notes[0].Contains("Ctrl+Alt+K") && notes[0].Contains("50") &&
            notes.Any(text => text.Contains("Simulate typing") && text.Contains("Ctrl+G")) &&
            notes.Any(text => text.Contains("Ctrl+5") && text.Contains("Ctrl+D")) &&
            notes.All(text => !text.Contains("Pro") && !text.Contains("Ctrl+Enter")),
            "help uses configured shortcuts without obsolete keys or tier labels");
        panel.Shortcuts = map;
        panel.ShowHelp();
        await CheckEnglish("help-en");
        panel.ShowTools();
        panel.Old.Text = "blue";
        panel.New.Text = "green";
        await CheckEnglish("edit-en");
        panel.Fold();
        panel.Reveal();
        await panel.ReadPng(Sample());
        Expect(panel.Query.IsVisible && panel.Results.Children.Count > 0, "English OCR returns selectable text");
        await CheckEnglish("capture-en");
        panel.Fold();
        panel.Reveal();
        panel.InputMenu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(panel.PinyinPad.IsVisible, "explicit input mode selection takes priority until language changes");
        panel.InputMenu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        panel.ApplyAppearance(Appearance.Default);
        await Render();
        panel.Editor.Clear();
        panel.Editor.IsUndoEnabled = false;
        panel.Editor.IsUndoEnabled = true;
        await InputChecks(panel);
    }
}
