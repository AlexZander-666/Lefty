using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task ClayChecks(Desk panel)
    {
        var map = panel.Shortcuts;
        var style = Appearance.Default with
        {
            Clay = true, Outline = ClayLayout.DefaultOutline(), Aspect = 1.75,
            Places = new() { [Feature.Desk] = new(.35, .5, .91) }
        };
        var filled = map.WithPins([Feature.Voice, Feature.Mold, Feature.Scan, Feature.Edit, Feature.OpenDesk,
            Feature.Appearance, Feature.Translate, Feature.Pick, Feature.Deliver, Feature.Help])
            .WithKeys(Feature.Mold, [new(System.Windows.Input.Key.F10, System.Windows.Input.ModifierKeys.Control)]);
        static void Snapshot(Window window, string name)
        {
            if (snapshots == null) return;
            var view = (FrameworkElement)window.Content;
            view.UpdateLayout();
            var image = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(window is Desk ? window : view);
            var output = new PngBitmapEncoder();
            output.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(snapshots, name + ".png"));
            output.Save(file);
        }
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            Expect(AppearanceStore.Save(file, new(style, filled)), "legacy layout can still be stored");
            var saved = AppearanceStore.Load(file);
            Expect(saved.Current.Clay && saved.Current.Places?[Feature.Desk].Scale == .91 &&
                saved.Shortcuts?.Favorites?.Contains(Feature.Mold) == true &&
                saved.Shortcuts.KeysFor(Feature.Mold).Length == 1, "dormant layout preferences survive round-trip");
            var changed = saved.Shortcuts!.ChangePin(Feature.Translate, false);
            Expect(!Features.All.Contains(Feature.Mold) && !Features.CanPin(Feature.Mold) &&
                !changed.Enabled(Feature.Mold) && !changed.Pins.Contains(Feature.Mold) &&
                changed.Favorites?[1] == Feature.Mold && !changed.Local(KeyScope.Workspace).ContainsValue(Feature.Mold),
                "Mold stays dormant when editing other favorites and registering keys");
            var colors = Appearance.Default with { Dark = true, English = true, Accent = "#99DD00" };
            var recolored = Desk.MergePalette(saved.Current, colors);
            Expect(recolored is { Dark: true, English: true, Clay: true } && recolored.Accent == colors.Accent &&
                recolored.Outline.SequenceEqual(style.Outline) && recolored.Aspect == style.Aspect &&
                recolored.Places?[Feature.Desk].Scale == .91 && Desk.MergePalette(recolored, Appearance.Default) == saved.Current,
                "changing and resetting colors retains parked layout data");
        }
        finally { File.Delete(file); }
        var settings = new ShortcutEditor(style, filled.WithRemoval(true), _ => null, true);
        try
        {
            settings.RestoreFeature(Feature.Recent);
            Expect(settings.Value.Enabled(Feature.Recent) && !settings.Value.Enabled(Feature.Scroll),
                "restore one feature without enabling other removed tools");
        }
        finally { settings.Close(); }

        Point[] wing = [new(0,.04), new(.3,0), new(.64,.02), new(.83,.1), new(.97,.3), new(1,.5), new(.95,.78),
            new(.85,.89), new(.68,.87), new(.59,.8), new(.45,.8), new(.44,.97), new(.07,1), new(.18,.54),
            new(.57,.52), new(.57,.47), new(.52,.41), new(.28,.26), new(0,.12)];
        panel.Activate();
        panel.Shortcuts = filled;
        foreach (var sample in new[] { style, style with { Dark = true, English = true },
            style with { Ivory = true, Outline = wing, Aspect = 1.6 } })
        {
            panel.ApplyAppearance(sample);
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
            Expect(panel.ClaySurface.Children.Count == 0 && panel.Editor.IsVisible && !panel.Mold.IsVisible &&
                panel.DefaultBar.IsVisible && panel.Edges.IsVisible && panel.Shell.Clip == null,
                "legacy shapes use the standard rectangular workspace");
            Expect(panel.Header.Children.OfType<Button>().Where(b => b.IsVisible).Single() == panel.Mic &&
                panel.Favorites.Children.OfType<Button>().Take(2).SequenceEqual(new[] { panel.Scan, panel.Customize }) &&
                (panel.FindName("TranslateButton") is Button { IsVisible: true }) == Features.TranslationAvailable && panel.Customize.IsVisible,
                "active favorites lead the toolbar and legacy pins cannot enable absent tools");
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            Expect(panel.Favorites.Children.Contains(panel.Customize) && panel.Customize.IsVisible &&
                panel.Customize.Content is string name && name == Features.Name(Feature.Appearance, sample.English),
                "an explicitly pinned appearance command uses its localized label on the lower bar");
            Expect(panel.More.ContextMenu is { IsOpen: true } menu &&
                menu.Items.OfType<MenuItem>().All(item => item.Tag is not Feature.Appearance),
                "pinned appearance appears only on the lower bar");
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            if (sample.English) EnglishSurface(panel, "legacy-shape");
            Snapshot(panel, sample.Ivory ? "legacy-wing" : sample.Dark ? "legacy-dark" : "legacy-shape");
        }
        panel.Shortcuts = map;
        panel.ApplyAppearance(Appearance.Default);
        panel.Editor.Focus();
        await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
    }
}
