using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckTourShortcutUpdates()
    {
        var bindings = new (TourPage Page, Feature Action)[]
        {
            (TourPage.Workspace,Feature.Desk), (TourPage.Workspace,Feature.FileSearch),
            (TourPage.Arrange,Feature.More), (TourPage.QuickNote,Feature.Entry), (TourPage.QuickNote,Feature.Save),
            (TourPage.Recent,Feature.Recent), (TourPage.Recent,Feature.CopyNote),
            (TourPage.VoiceModels,Feature.VoiceSettings), (TourPage.Dictation,Feature.Voice),
            (TourPage.Capture,Feature.Scan), (TourPage.Capture,Feature.CopyCapture),
            (TourPage.Capture,Feature.PinCapture), (TourPage.Capture,Feature.CopyFull),
            (TourPage.Scroll,Feature.Scroll), (TourPage.Recording,Feature.Record),
            (TourPage.Translation,Feature.Translate), (TourPage.Typing,Feature.StartTyping),
            (TourPage.Typing,Feature.Simulate),
            (TourPage.Appearance,Feature.Appearance), (TourPage.Appearance,Feature.Shortcuts),
            (TourPage.Appearance,Feature.Favorites)
        };
        var custom = KeyMap.Default;
        var cleared = KeyMap.Default;
        var longest = KeyMap.Default;
        for (int i=0; i<bindings.Length; i++)
        {
            var feature = bindings[i].Action;
            custom = custom.WithKeys(feature,[new((Key)((int)Key.A+i),ModifierKeys.Alt | ModifierKeys.Shift)]);
            var longKey = i < 10 ? (Key)((int)Key.NumPad0 + i) : (Key)((int)Key.F13 + i - 10);
            longest = longest.WithKeys(feature,[new(longKey,ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)]);
            cleared = cleared.WithKeys(feature,[]);
        }
        Expect(custom.Valid && cleared.Valid && longest.Valid, "custom and cleared lesson mappings are valid");
        foreach (bool english in new[] { false,true })
        {
            bool registered = true;
            var tour = new Tour(Appearance.Default with { English=english },KeyMap.Default,_=>registered,motion:false);
            try
            {
                for (int i=0; i<Tour.Count; ++i)
                {
                    tour.HandleKey(i == 0 ? Key.Left : Key.Right);
                    var page = tour.Page;
                    tour.ConfigureKeys(longest);
                    var view = (FrameworkElement)tour.Content;
                    view.Measure(new Size(tour.Width,tour.Height));
                    view.Arrange(new Rect(0,0,tour.Width,tour.Height));
                    view.UpdateLayout();
                    Expect(tour.Heading.ToolTip == tour.Description && tour.Description.Parent == null &&
                        tour.Meter.Width >= 240 && tour.Meter.Height >= 6,
                        $"long shortcuts stay available without expanding the lesson {page}");
                    if (page is TourPage.Workspace or TourPage.Arrange or TourPage.Capture or TourPage.Scroll or
                        TourPage.VoiceModels or TourPage.Recording)
                    {
                        // Exercise the downscaled card without showing or resizing a desktop window.
                        var narrow = new Size(390,364);
                        view.Measure(narrow);
                        view.Arrange(new Rect(narrow));
                        view.UpdateLayout();
                        bool Fits(FrameworkElement element)
                        {
                            var bounds = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
                            return bounds.Width > 0 && bounds.Height > 0 && new Rect(narrow).Contains(bounds);
                        }
                        Expect(Fits(tour.Heading) && Fits(tour.Next) && Fits(tour.Scene) && Fits(tour.Meter) &&
                            Fits(tour.Position), $"390px card fits heading, meter and controls {page}");
                        if (snapshots != null) SaveTour(tour,$"tour-{(english ? "en" : "zh")}-390-{page}");
                    }
                    tour.ConfigureKeys(custom);
                    var actions = bindings.Where(item => item.Page == page ||
                        (page == TourPage.Arrange && item.Action == Feature.Favorites)).Select(item => item.Action).ToArray();
                    Expect(tour.Step == i && actions.All(f => tour.Description.Text.Contains(custom.Hint(f))) &&
                        AutomationProperties.GetHelpText(tour.Heading) == tour.Description.Text,
                        $"live lesson follows all configured shortcuts and accessible text ({page}, English={english})");
                    if (page == TourPage.Typing)
                    {
                        string key = custom.Hint(Feature.Simulate);
                        Expect(tour.Scene.ActionKey == key && tour.Description.Text.Contains(english
                            ? $"Press {key} to type" : $"按 {key} 进行输入") && !tour.Description.Text.Contains("Ctrl+5"),
                            "custom confirmation replaces the default in the typing prompt");
                    }
                    registered = false;
                    tour.ConfigureKeys(custom);
                    Expect(actions.All(f => tour.Description.Text.Contains(custom.Hint(f)) ==
                        (Features.Context(f) != KeyScope.Global)), "unavailable globals use fallback controls " + page);
                    registered = true;
                    tour.ConfigureKeys(cleared);
                    Expect(actions.All(f => !tour.Description.Text.Contains(custom.Hint(f))) &&
                        !tour.Description.Text.Contains("None"), "clearing shortcuts removes stale lesson labels " + page);
                    Feature? movable = page switch
                    {
                        TourPage.Workspace => Feature.FileSearch,
                        TourPage.VoiceModels => Feature.VoiceSettings,
                        TourPage.Dictation => Feature.Voice,
                        TourPage.Scroll => Feature.Scroll,
                        TourPage.Recording => Feature.Record,
                        TourPage.Translation => Feature.Translate,
                        TourPage.Typing => Feature.StartTyping,
                        TourPage.Appearance => Feature.Appearance,
                        _ => null
                    };
                    if (movable is { } tool)
                    {
                        string name = Features.Name(tool,english);
                        string menu = Features.Name(Feature.More,english) + " → " + name;
                        var unbound = KeyMap.Default.WithKeys(tool,[]);
                        tour.ConfigureKeys(unbound.PlaceOnHome(tool,false));
                        Expect(tour.Description.Text.Contains(menu) && AutomationProperties.GetHelpText(tour.Heading).Contains(menu),
                            "unbound lesson identifies the tool in More " + page);
                        tour.ConfigureKeys(unbound.PlaceOnHome(tool,true));
                        Expect(tour.Description.Text.Contains(name) && !tour.Description.Text.Contains(menu),
                            "starring the tool removes the menu path " + page);
                    }
                    if (page == TourPage.Capture)
                    {
                        var remap = custom.WithKeys(Feature.CopyCapture,[new(Key.S,ModifierKeys.Control)]);
                        tour.ConfigureKeys(remap);
                        Expect(tour.Scene.ActionKey.Length == 0 && !tour.Description.Text.Contains("Ctrl+S " + (english ? "saves" : "保存")),
                            "custom image action takes precedence over the selector's default save key");
                        tour.ConfigureKeys(custom.WithKeys(Feature.Desk,[new(Key.S,ModifierKeys.Control)]));
                        Expect(tour.Scene.ActionKey.Length == 0, "an active global chord can shadow the PNG shortcut");
                        registered = false;
                        tour.ConfigureKeys(custom.WithKeys(Feature.Desk,[new(Key.S,ModifierKeys.Control)]));
                        Expect(tour.Scene.ActionKey == "Ctrl+S", "an unregistered global does not steal PNG export");
                        registered = true;
                    }
                    if (page == TourPage.Scroll)
                    {
                        tour.ConfigureKeys(custom.WithKeys(Feature.CopyCapture,[new(Key.S,ModifierKeys.Control)]));
                        Expect(tour.Scene.ActionKey == "Ctrl+S" && tour.Description.Text.Contains("Ctrl+S"),
                            "the long shot editor keeps its own PNG command");
                        tour.ConfigureKeys(custom.WithKeys(Feature.Desk,[new(Key.S,ModifierKeys.Control)]));
                        Expect(tour.Scene.ActionKey.Length == 0 && !tour.Description.Text.Contains("Ctrl+S") && tour.Description.Text.Contains("PNG"),
                            "global conflicts use the long shot editor's PNG button");
                    }
                }
                tour.Contents.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                tour.ConfigureKeys(custom);
                Expect(tour.Topics.Visibility == Visibility.Visible && tour.Page == TourPage.Appearance &&
                    tour.Description.Text.Contains(custom.Hint(Feature.Appearance)), "applying keys preserves the open topic list");
            }
            finally { tour.Close(); }
        }
    }
}
