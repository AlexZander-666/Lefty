using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void HomeDefaultsChecks()
    {
        Feature[] top = [Feature.Avatar, Feature.Voice, Feature.Pin, Feature.Entry, Feature.FileSearch];
        Feature[] bottom = [Feature.Translate, Feature.Scan, Feature.StartTyping, Feature.LinkDownload, Feature.Favorites, Feature.Shortcuts];
        bottom = bottom.Where(Features.Available).ToArray();
        void CheckBars(KeyMap map)
        {
            var placed = map.Pins.Where(map.OnHome).ToArray();
            Expect(placed.Where(map.OnHeader).SequenceEqual(top) &&
                placed.Where(f => !map.OnHeader(f)).SequenceEqual(bottom), "stock Home matches the requested two rows");
            Expect(new[] { Feature.Appearance, Feature.Search, Feature.Recent, Feature.Scroll, Feature.Record, Feature.ResetAppearance }
                .All(map.MenuFeatures().Contains), "other actions remain available in More");
        }
        CheckBars(KeyMap.Default);
        var retired = KeyMap.Default.WithKeys(Feature.ImageTools, [new(Key.B, ModifierKeys.Control | ModifierKeys.Shift)])
            .WithPins([Feature.ImageTools, Feature.Scan]).UpgradeDefaults();
        Expect(!Features.All.Contains(Feature.ImageTools) && !retired.Enabled(Feature.ImageTools) &&
            !retired.Local(KeyScope.Quick).ContainsValue(Feature.ImageTools) &&
            !retired.Local(KeyScope.Workspace).ContainsValue(Feature.ImageTools) &&
            retired.WithKeys(Feature.Search, [new(Key.B, ModifierKeys.Control | ModifierKeys.Shift)]).Valid,
            "the old launcher cannot reserve its shortcut or appear in either window");
        var edited = KeyMap.Default.WithLabel(Feature.Entry, false, "速记")
            .WithKeys(Feature.FileSearch, [new(Key.F8, ModifierKeys.Alt)])
            .PlaceOnHome(Feature.Pin, false).PlaceOnHome(Feature.Appearance, true) with
        {
            HomeOrder = [Feature.Shortcuts, Feature.Scan], HeaderOrder = [Feature.Entry, Feature.Avatar],
            InHeader = new() { [Feature.Scan] = true }, IconPositions = new() { ["Entry"] = new(.3, .4) },
            MoreOrder = [Feature.ResetAppearance], FavoriteOrder = [Feature.Search], ShortcutOrder = [Feature.Save]
        };
        var desk = new Desk();
        try
        {
            desk.Shortcuts = edited;
            desk.Editor.Text = "draft";
            KeyMap? changed = null;
            desk.HomeOrderChanged += map => changed = map;
            desk.RestoreHomeDefaults();
            var restored = desk.Shortcuts;
            CheckBars(restored);
            Expect(changed == restored && restored.HomeOrder == null && restored.HeaderOrder == null &&
                restored.InHeader == null && restored.IconPositions == null && restored.FavoriteOrder == null &&
                restored.ShortcutOrder == null && restored.MoreOrder == null && restored.InMore == null && restored.FromMore == null &&
                desk.Editor.Text == "draft" && restored.Label(Feature.Entry, false) == "速记" &&
                restored.Hint(Feature.FileSearch) == "Alt+F8", "layout reset preserves the draft, custom names and keys");
            string[] Labels(Panel bar) => bar.Children.OfType<Button>().Where(b => b != desk.Mold)
                .Select(b => b.Content?.ToString() ?? "").ToArray();
            Expect(Labels(desk.Header).SequenceEqual(top.Select(f => restored.Label(f, false))) &&
                Labels(desk.Favorites).SequenceEqual(bottom.Select(f => restored.Label(f, false))),
                "rendered Home controls follow both requested rows");
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                string profile = Path.Combine(folder.FullName, "home.json");
                Expect(AppearanceStore.Save(profile, AppearanceProfile.Default with { Shortcuts = restored }),
                    "save restored layout");
                CheckBars(AppearanceStore.Load(profile).Shortcuts!);
            }
            finally { folder.Delete(true); }
        }
        finally { desk.CleanUp(); desk.Close(); }
    }
}
