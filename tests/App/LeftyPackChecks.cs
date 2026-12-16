using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    internal static async Task CheckLeftyPack()
    {
        var folder = Directory.CreateTempSubdirectory("Lefty-looks-test-");
        try
        {
            var path = Path.Combine(folder.FullName, "looks.json");
            var row = "#" + new string('.', 35);
            var frame = Enumerable.Repeat(row, 30).ToArray();
            string Pack(int version) => JsonSerializer.Serialize(new
            {
                version,
                outfits = new[] { new { id = "bow", zh = "蝴蝶结", en = "Bow", fps = 1, frames = new[] { frame } } },
                actions = new[] { new { id = "wink", zh = "眨眼", en = "Wink", fps = 2,
                    frames = new[] { frame, Enumerable.Repeat("B" + row[1..], 30).ToArray() } } }
            });
            int calls = 0;
            Task<LeftyPack?> Fetch(string json, string error = "", CancellationToken token = default,
                Func<Task>? afterDownload = null)
            {
                var body = Encoding.UTF8.GetBytes(json);
                string digest = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
                var item = new
                {
                    id = error == "id" ? 0 : 19, name = "Lefty-looks-v1.json",
                    size = error == "size" ? 800_000 : body.Length + (error == "short" ? 1 : 0),
                    digest = (error == "digest" ? "md5:" : "sha256:") + (error == "sha" ? new string('0', 64) : digest),
                    browser_download_url = "https://example.invalid/ignored"
                };
                var release = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    tag_name = "looks-only", draft = error == "draft", prerelease = error == "preview",
                    assets = error == "missing" ? Array.Empty<object>() :
                        error == "duplicate" ? new object[] { item, item } : new object[] { item }
                });
                async Task Receive(long? id, Stream target, long limit, CancellationToken cancel)
                {
                    calls++;
                    if (id.HasValue && (id != 19 || limit != item.size)) throw new InvalidOperationException();
                    await target.WriteAsync(id.HasValue ? body : release, cancel);
                    if (id.HasValue && error == "cancel") throw new OperationCanceledException();
                    if (id.HasValue && afterDownload != null) await afterDownload();
                }
                return LeftyPack.UpdateAsync(path, token, Receive);
            }
            Expect(LeftyPack.Load(path) == null && calls == 0, "no network access when loading local looks");
            Expect(await Fetch(Pack(1), "missing") == null && calls == 1 && !File.Exists(path),
                "a release without the content asset leaves the cache empty");
            File.WriteAllText(path, "damaged");
            Expect(LeftyPack.Load(path) == null, "a damaged cache falls back to built-in looks");
            var first = await Fetch(Pack(2));
            var loaded = LeftyPack.Load(path);
            Expect(first?.Version == 2 && loaded is { Version: 2, Outfits: [{ Id: "bow", Zh: "蝴蝶结" }],
                Actions: [{ En: "Wink", Fps: 2, Frames.Length: 2 }] } && loaded.Actions[0].Frames[1][0][0] == 'B',
                "verified content persists and works offline independently of the application tag");
            var original = File.ReadAllBytes(path);
            bool Preserved() => File.ReadAllBytes(path).SequenceEqual(original) && folder.GetFiles().Length == 1;
            Expect(await Fetch(Pack(1)) == null && await Fetch(Pack(2)) == null && Preserved(),
                "older and equal look versions cannot replace local content");
            async Task Reject(string json, string error = "")
            {
                bool refused = false;
                try { await Fetch(json, error); }
                catch (InvalidDataException) { refused = true; }
                Expect(refused && Preserved(), "invalid release or pixel data leaves the previous pack untouched");
            }
            var valid = Pack(3);
            foreach (var error in new[] { "draft", "preview", "duplicate", "id", "size", "short", "sha", "digest" })
                await Reject(valid, error);
            foreach (string invalid in new[]
            {
                "{}", "[[[[[[[[[[]]]]]]]]]]", Pack(0), valid.Insert(1, "\"version\":4,"),
                valid.Insert(1, "\"url\":\"https://example.invalid/\","), valid.Replace("bow", "../bow"),
                valid.Replace("wink", "bow"), valid.Replace("Bow", "a\u202eb"), valid.Replace("Bow", new string('Z', 80)),
                valid.Replace("Bow", "---"), valid.Replace("\"en\":\"Bow\"", "\"en\":\"Bow\",\"en\":\"B\""),
                valid.Replace("\"fps\":1", "\"fps\":200"), valid.Replace(row, row[..35]), valid.Replace(row, "?" + row[1..]),
                valid.Replace("\"" + row + "\",", ""), valid.Replace(row, new string('.', 36))
            }) await Reject(invalid);
            string Many(int clips, int frames) => JsonSerializer.Serialize(new
            {
                version = 3, outfits = Enumerable.Range(0, clips).Select(i =>
                    new { id = "a" + i, zh = "衣" + i, en = "Suit " + i, fps = 12, frames = Enumerable.Repeat(frame, frames) }),
                actions = Array.Empty<object>()
            });
            await Reject(Many(25, 1));
            await Reject(Many(1, 49));
            await Reject(Many(6, 43));
            foreach (var token in new[] { new CancellationToken(true), CancellationToken.None })
            {
                int before = calls;
                bool cancelled = false;
                try { await Fetch(valid, "cancel", token); }
                catch (OperationCanceledException) { cancelled = true; }
                Expect(cancelled && Preserved() && calls - before == (token.IsCancellationRequested ? 0 : 2),
                    "cancellation before or during a manual looks update leaves no partial file");
            }
            Expect((await Fetch(valid))?.Version == 3 && LeftyPack.Load(path)?.Version == 3 &&
                folder.GetFiles().Length == 1, "a later valid update replaces the complete pack");
            if (OperatingSystem.IsWindows())
            {
                using var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                bool blocked = false;
                try { await Fetch(Pack(4)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { blocked = true; }
                Expect(blocked && LeftyPack.Load(path)?.Version == 3 && folder.GetFiles().Length == 1,
                    "a locked destination retains its old content and no partial file");
            }
            var stale = await Fetch(Pack(4), afterDownload: () => Fetch(Pack(5)));
            Expect(stale == null && LeftyPack.Load(path)?.Version == 5,
                "a slower update cannot downgrade a newer completed request");
        }
        finally { folder.Delete(true); }
    }
}
