using System;
using System.IO;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    internal static void ConcurrentSettingsChecks()
    {
        var folder = Directory.CreateTempSubdirectory("Lefty-concurrent-");
        string profile = Path.Combine(folder.FullName, "appearance.json");
        string daily = Path.Combine(folder.FullName, "daily.json");
        var date = new DateOnly(2031, 1, 1);
        DailyKeyStats Open() => new(daily, () => date, TimeSpan.FromHours(1));
        try
        {
            var initial = AppearanceProfile.Default;
            var keys = initial with { Shortcuts = KeyMap.Default with { Favorites = [Feature.Save] } };
            var theme = initial with { Current = initial.Current with { Dark = true } };
            bool savedKeys = false, savedTheme = false;
            Parallel.Invoke(
                () => savedKeys = AppearanceStore.SaveChanges(profile, initial, keys),
                () => savedTheme = AppearanceStore.SaveChanges(profile, initial, theme));
            var merged = AppearanceStore.Load(profile);
            Expect(savedKeys && savedTheme && merged.Current.Dark && merged.Shortcuts?.Favorites is [Feature.Save],
                "parallel first saves preserve both the shortcut layout and the theme");
            var avatar = theme with { Avatar = theme.Avatar with { Tint = 3 } };
            var translation = keys with { AutoTranslate = false };
            Expect(AppearanceStore.SaveChanges(profile, theme, avatar) &&
                AppearanceStore.SaveChanges(profile, keys, translation) &&
                AppearanceStore.SaveChanges(profile, avatar, avatar with { Current = Appearance.Default }),
                "two stale sessions can edit independent settings and explicitly reset the theme");
            merged = AppearanceStore.Load(profile);
            Expect(!merged.Current.Dark && merged.Avatar.Tint == 3 && !merged.AutoTranslate &&
                merged.Shortcuts?.Favorites is [Feature.Save], "stale saves never replace unrelated profile fields");
            var prior = File.ReadAllText(profile);
            using (File.Open(profile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Expect(!AppearanceStore.SaveChanges(profile, keys, initial), "unreadable settings reject a stale save");
            Expect(!AppearanceStore.SaveChanges(profile, initial, initial with { Current = new(false, "?", [], 2) }) &&
                File.ReadAllText(profile) == prior, "invalid settings edits preserve the saved profile");

            using (var first = Open())
            using (var second = Open())
            {
                first.Record(false);
                second.Record(false);
                Expect(first.SetEnabled(true) && second.SetEnabled(true) && second.Today == 2,
                    "two checkpoints add only each session's new events");
                first.Record(false);
                Expect(first.SetEnabled(true) && first.Today == 3 && first.SetEnabled(true) && first.Today == 3,
                    "repeated checkpoints do not add a previous total again");
                Expect(second.SetEnabled(false) && second.Today == 3, "pausing preserves the other session's count");
                first.Record(false);
            }
            using (var reopened = Open())
                Expect(!reopened.Enabled && reopened.Today == 3, "a stale shutdown cannot overwrite or count past a pause");
            File.Delete(daily);
            using (var active = Open())
            {
                active.Record(false);
                File.WriteAllText(daily, "{");
            }
            Expect(File.ReadAllText(daily) == "{", "a stale counter cannot repair an unreadable preference by resuming");
        }
        finally { folder.Delete(true); }
    }
}
