#if LEFTY_LITE
using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void LiteTranslationChecks()
    {
        const Feature translate = Feature.Translate;
        Expect(FeatureIcons.For(translate).IsEmpty() &&
            typeof(Desk).Assembly.GetType("Luobi.TranslationPreview") == null &&
            typeof(Desk).Assembly.GetType("Luobi.LocalTranslation") == null &&
            typeof(DesktopSession).GetMethod("RefreshTranslation", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance) == null,
            "Lite has no translation glyph, preview type, refresh handler or model controller");
        var defaults = KeyMap.Default;
        var usual = new Chord(Key.Q, ModifierKeys.Control);
        var custom = new Chord(Key.F7, ModifierKeys.Alt);
        Expect(!Features.TranslationAvailable && !Features.Available(translate) &&
            !Features.All.Contains(translate) && !Features.CanPin(translate) &&
            !defaults.Enabled(translate) && !defaults.Pins.Contains(translate) && defaults.Hint(translate) == "",
            "Lite omits translation from its commands and default favorites");
        Expect(defaults.KeysFor(translate).Length == 0 && defaults.WithKeys(Feature.Search,[usual]).Valid &&
            !defaults.Local(KeyScope.Workspace).ContainsKey(usual) &&
            !defaults.Local(KeyScope.Quick).ContainsKey(usual) &&
            !defaults.Registrations().Any(k => k.Action == translate || k.Hotkey == usual),
            "Lite installs no Ctrl+Q handler in either editor or the shell");

        // Simulate opening a Full profile on the same machine, with no access to the real profile.
        var map = defaults.WithKeys(translate, [custom]) with
        {
            Favorites = [Feature.Voice, translate, Feature.Scan],
            HeaderOrder = [Feature.Appearance, translate, Feature.Pin],
            InMore = [translate],
            ShortcutOrder = [Feature.Save, translate, Feature.Entry],
            FavoriteOrder = [translate, Feature.Scan, Feature.Voice]
        };
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            foreach (bool enabled in new[] { true, false })
            {
                var full = new AppearanceProfile(Appearance.Default, map) { AutoTranslate = enabled };
                Expect(AppearanceStore.Save(path, full), "store the synthetic Full profile");
                var loaded = AppearanceStore.Load(path);
                var parked = loaded.Shortcuts!;
                Expect(loaded.AutoTranslate == enabled && parked.Valid && !parked.Enabled(translate) &&
                    !parked.Pins.Contains(translate) && !parked.Local(KeyScope.Workspace).ContainsKey(custom) &&
                    !parked.Local(KeyScope.Quick).ContainsKey(custom) && parked.Hint(translate) == "",
                    "the old translation preference and shortcut stay dormant in Lite");
                var editor = new ShortcutEditor(loaded.Current, parked, _ => null, favorites: enabled);
                try
                {
                    Expect(!editor.Rows.Children.OfType<DockPanel>().Any(row => row.Tag is Feature.Translate),
                        "neither Lite settings page exposes a parked translation command");
                }
                finally { editor.Close(); }
                var edited = parked.ChangePin(Feature.Search, true).WithKeys(Feature.Search, [usual]);
                Expect(edited.Valid && !parked.WithKeys(Feature.Search, [custom]).Valid &&
                    parked.WithKeys(translate, []).WithKeys(Feature.Search, [custom]).Valid,
                    "Lite preserves a custom Full binding and allows reuse of a released key");
                Expect(AppearanceStore.Save(path, loaded with { Shortcuts = edited }), "persist a Lite edit");
                var reread = AppearanceStore.Load(path);
                Expect(reread.AutoTranslate == enabled && reread.Shortcuts is { } restored &&
                    restored.KeysFor(translate).SequenceEqual([custom]) && restored.KeysFor(Feature.Search).SequenceEqual([usual]) &&
                    restored.Favorites!.SequenceEqual([Feature.Voice, translate, Feature.Scan, Feature.Search]) &&
                    restored.HeaderOrder!.SequenceEqual(map.HeaderOrder!) && restored.InMore!.SequenceEqual(map.InMore!) &&
                    restored.ShortcutOrder!.SequenceEqual(map.ShortcutOrder!) && restored.FavoriteOrder!.SequenceEqual(map.FavoriteOrder!),
                    "changing other Lite favorites and keys preserves Full translation bindings, placement and preference");
            }
        }
        finally { File.Delete(path); }
    }

    private static void CheckLiteDependencies()
    {
        static bool TranslationDependency(string? name) => name is
            "Translation" or "Luobi.Translation" or "Microsoft.ML.OnnxRuntime" or "Microsoft.ML.Tokenizers";
        Expect(!typeof(Desk).Assembly.GetReferencedAssemblies().Any(a => TranslationDependency(a.Name)) &&
            !AppDomain.CurrentDomain.GetAssemblies().Any(a => TranslationDependency(a.GetName().Name)),
            "Lite neither references nor loads the translation assembly, ONNX Runtime or tokenizers");
    }
}
#endif
