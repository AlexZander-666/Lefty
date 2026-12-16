using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace Luobi;

internal static partial class Checks
{
    internal static void CheckDailyKeyStats()
    {
        // The clock and storage are isolated. No keyboard input or personal files.
        var folder = Directory.CreateTempSubdirectory("Lefty-daily-keys-");
        var file = Path.Combine(folder.FullName, "daily-keys.json");
        var day = new DateOnly(2030, 12, 31);
        DailyKeyStats Open() => new(file, () => day, TimeSpan.FromMinutes(1));
        try
        {
            using (var stats = Open())
            {
                Expect(stats.Enabled && stats.Today == 0, "a new daily editor count starts at zero");
                for (int i = 0; i < 500; i++)
                {
                    stats.Record(false);
                    stats.Record(true);
                }
                Expect(stats.Today == 500 && !File.Exists(file),
                    "auto-repeat does not count and a burst never writes on the input path");
                Expect(stats.SetEnabled(false), "a pause is saved immediately");
                using (var persisted = Open())
                    Expect(!persisted.Enabled && persisted.Today == 500,
                        "the pause is on disk before shutdown or the first timer tick");
                stats.Record(false);
                Expect(stats.Today == 500, "pausing keeps the total without counting new events");
            }
            using (var json = JsonDocument.Parse(File.ReadAllBytes(file)))
            {
                var saved = json.RootElement;
                Expect(saved.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "Count", "Day", "Enabled" }) &&
                    saved.GetProperty("Count").GetInt64() == 500 && !saved.GetProperty("Enabled").GetBoolean() &&
                    saved.GetProperty("Day").GetString() == "2030-12-31",
                    "shutdown flushes only the local date, aggregate total and pause preference");
            }
            using (var stats = Open())
            {
                stats.Record(false);
                Expect(!stats.Enabled && stats.Today == 500, "the paused counter survives a restart");
                day = day.AddDays(1);
                Expect(stats.Today == 0 && !stats.Enabled, "local midnight resets the count without resuming");
                Expect(stats.SetEnabled(true), "resume persists before returning");
                using (var persisted = Open())
                    Expect(persisted.Enabled && persisted.Today == 0, "resume retains only the current day's aggregate");
                stats.Record(false);
                Expect(stats.Today == 1, "the new day starts with its first non-repeated event");
                day = day.AddDays(1);
                stats.Record(false);
                Expect(stats.Today == 1, "a hidden character need not read the total to start a new day");
            }
            day = day.AddDays(1);
            using (var stats = Open())
                Expect(stats.Today == 0 && stats.Enabled, "yesterday's saved total does not carry over on restart");

            File.WriteAllText(file, "{");
            using (var stats = Open())
            {
                stats.Record(false);
                Expect(!stats.Enabled && stats.Today == 0, "an unreadable preference cannot silently resume counting");
                stats.Enabled = true;
                stats.Record(false);
            }
            using (var stats = Open())
                Expect(stats.Enabled && stats.Today == 1, "explicit resume repairs a damaged count file");
            using (var held = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var stats = Open())
            {
                stats.Record(false);
                Expect(stats.Today == 2, "a locked destination does not block in-memory counting");
                Expect(!stats.SetEnabled(false) && !stats.Enabled, "a locked file reports failure while pausing immediately");
                stats.Record(false);
                Expect(stats.Today == 2, "failure to persist a pause never resumes the in-memory counter");
            }
            using (var stats = Open())
                Expect(stats.Today == 1 && folder.GetFiles().Length == 1,
                    "a failed replacement preserves the previous file and leaves no temporary data");
            using (var stats = Open())
            {
                using (var held = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Expect(!stats.SetEnabled(false), "a pause failure is reported even without a queued key count");
                Expect(stats.SetEnabled(false), "the same pause can be saved after the lock is released");
            }
            using (var stats = Open())
                Expect(!stats.Enabled && stats.Today == 1, "retrying a failed pause keeps the preference on restart");
            File.Delete(file);
            using (var stats = new DailyKeyStats(file, () => day, TimeSpan.FromMilliseconds(25)))
            {
                stats.Record(false);
                Expect(SpinWait.SpinUntil(() => File.Exists(file), TimeSpan.FromSeconds(4)),
                    "the background writer checkpoints during a running session");
                stats.Record(false);
            }
            using (var stats = Open())
                Expect(stats.Today == 2, "a late checkpoint cannot overwrite the final total");
        }
        finally { folder.Delete(true); }
    }
}
