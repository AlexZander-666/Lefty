using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Luobi;

internal static partial class Checks
{
    // The customized toolbar in CheckFavorites also pins Recent, Appearance and Search.
    // These commands remain in More for both editions on a fresh profile.
    private static readonly Feature[] StockMoreItems =
    [
        Feature.VoiceSettings, Feature.Scroll, Feature.Record, Feature.Save,
        Feature.Trick, Feature.Tutorial, Feature.Updates, Feature.ResetAppearance, Feature.ClearRecent,
        Feature.Recent, Feature.Appearance, Feature.Search
    ];

    internal static void MoreOrderChecks()
    {
        var original = KeyMap.Default;
        var menu = original.MenuFeatures().ToArray();
        Expect(original.MoreOrder == null && menu.SequenceEqual(StockMoreItems) &&
            !menu.Intersect(original.Pins).Any() && !menu.Contains(Feature.ImageTools),
            "the default menu skips pinned and retired commands while preserving the visible order");
        Feature[] moving = [menu[4], menu[1]];
        var rest = menu.Except(moving).ToArray();
        var down = original.ReorderMore(moving, menu.Length);
        Expect(down.MenuFeatures().SequenceEqual(rest.Append(menu[1]).Append(menu[4])) &&
            original.MoreOrder == null && (down with { MoreOrder = null }) == original,
            "a disjoint selection moves to the last More slot in display order without changing the original map");
        var up = down.ReorderMore(moving, 0);
        Expect(up.MenuFeatures().SequenceEqual(new[] { menu[1], menu[4] }.Concat(rest)),
            "moving a group up uses the current menu order instead of the click order");
        var middle = original.ReorderMore(moving, 3);
        Expect(middle.MenuFeatures().SequenceEqual(new[] { menu[0], menu[2], menu[1], menu[4], menu[3] }.Concat(menu.Skip(5))),
            "insertion is measured before removing selected rows on both sides of a slot");
        Expect(ReferenceEquals(middle.ReorderMore(moving, 3), middle) &&
            ReferenceEquals(middle.ReorderMore([], 0), middle) &&
            ReferenceEquals(middle.ReorderMore([Feature.CopyNote, Feature.Simulate, Feature.More], 0), middle),
            "dropping inside an adjacent group or moving no menu item keeps the original settings");

        var partial = original with
        {
            MoreOrder = [Feature.Updates, Feature.Translate, Feature.Record, Feature.Scan, Feature.Save]
        };
        var moved = partial.ReorderMore([Feature.Save, Feature.Record], 0);
        Expect(moved.MoreOrder!.Take(5).SequenceEqual(new[]
            { Feature.Record, Feature.Translate, Feature.Save, Feature.Scan, Feature.Updates }) &&
            moved.MenuFeatures().SequenceEqual(new[] { Feature.Record, Feature.Save, Feature.Updates }
                .Union(menu)) && !moved.InMenu(Feature.Translate),
            "hidden Home and Full-only slots survive a partial More order and new menu entries appear once");
        var restored = JsonSerializer.Deserialize<KeyMap>(JsonSerializer.Serialize(moved))!.UpgradeDefaults();
        Expect(restored.Valid && restored.MenuFeatures().SequenceEqual(moved.MenuFeatures()) &&
            restored.MoreOrder!.SequenceEqual(moved.MoreOrder!) &&
            restored.ChangePin(Feature.Scan, false).MenuFeatures().Take(4)
                .SequenceEqual(new[] { Feature.Record, Feature.Save, Feature.Scan, Feature.Updates }),
            "More order survives restart and unstarred tools return to their saved slot");
        var onHome = restored.PlaceOnHome(Feature.Record, true).PlaceOnHome(Feature.Save, true);
        Expect(!onHome.InMenu(Feature.Record) && !onHome.InMenu(Feature.Save) &&
            onHome.PlaceOnHome(Feature.Save, false).PlaceOnHome(Feature.Record, false).MenuFeatures()
                .SequenceEqual(restored.MenuFeatures()) && onHome.Global().SequenceEqual(restored.Global()),
            "round-tripping a group through Home preserves its More order and global keys");
        var editor = new ShortcutEditor(Appearance.Default, restored.WithKeys(Feature.Save, []), _ => null);
        try
        {
            editor.Reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(editor.Value.KeysFor(Feature.Save).SequenceEqual(original.KeysFor(Feature.Save)) &&
                editor.Value.MoreOrder!.SequenceEqual(restored.MoreOrder!),
                "resetting hotkeys preserves the independent More layout");
        }
        finally { editor.Close(); }
        var reset = restored.ResetLayout();
        Expect(reset.MoreOrder == null && reset.MenuFeatures().SequenceEqual(menu) &&
            reset.Pins.SequenceEqual(restored.Pins), "resetting icon layout clears More order without changing stars");
    }
}
