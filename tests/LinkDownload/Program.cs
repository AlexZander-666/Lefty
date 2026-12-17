using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Luobi;

static void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
}
foreach (var bad in new[] { "", "--exec", "file:///C:/a", "https://a:b@example.org", "http://localhost",
    "http://127.1", "http://[::1]", "http://192.168.1.2", "https://example.org/\n--exec", "https://a.org https://b.org" })
    Check(!LinkDownload.Valid(bad), "bad URL");
const string url = "https://example.org/视频?v=2&x=%20";
Check(LinkDownload.Valid(url), "public URL");
foreach (string warning in new[] { "Sign in to confirm you're not a bot", "Fresh cookies (not necessarily logged in) are needed",
    "Subtitles are only available when logged in." })
    Check(LinkDownload.Diagnostic(warning, LinkKind.Subtitles, true)?.Contains("verification") == true, "platform restriction");
Check(LinkDownload.Diagnostic("Subtitles are only available when logged in.", LinkKind.Video, true) == null,
    "subtitle restriction does not block video");
Check(LinkDownload.Diagnostic("HTTP Error 412: Precondition Failed", LinkKind.Audio, false)?.Contains("拒绝") == true, "platform denial");
foreach (var kind in Enum.GetValues<LinkKind>())
{
    var a = LinkDownload.Arguments(url, kind);
    Check(a[^2] == "--" && a[^1] == url && a.Contains("--ignore-config") &&
        a.Contains("--no-plugin-dirs") && a.Contains("--no-playlist") && !a.Contains("--cookies-from-browser"), "arguments");
    Check(a.Contains("--skip-download") == (kind == LinkKind.Subtitles), "subtitles");
    Check(a.Contains("--extract-audio") == (kind is LinkKind.Audio or LinkKind.All), "audio");
    Check(a.Contains("--keep-video") == (kind == LinkKind.All), "merged video");
    Check(a.SequenceEqual(LinkDownload.Arguments(url, kind, 0)), "uncapped by default");
    foreach (int height in new[] { 2160, 1440, 1080, 720, 480 })
    {
        var limited = LinkDownload.Arguments(url, kind, height);
        if (kind is LinkKind.Video or LinkKind.All)
        {
            var selector = limited[limited.IndexOf("-f") + 1];
            Check(selector.Split('/').All(option => option.Contains($"[height<={height}]")), "limit every video fallback");
            foreach (bool english in new[] { false, true })
                Check(LinkDownload.Diagnostic("Requested format is not available", kind, english, height)?.Contains($"{height}p") == true,
                    "localized quality mismatch");
        }
        else Check(limited.SequenceEqual(a), "audio and subtitles ignore height");
    }
}
Check(LinkDownload.Diagnostic("caused by KeyError('bvid')", LinkKind.Video, true) != null, "Bilibili error");
Check(LinkDownload.Diagnostic("Requested format is not available", LinkKind.Video, false) == "无可用视频。", "missing video");
Check(LinkDownload.Diagnostic("unable to obtain file audio codec", LinkKind.Audio, false) == "无可用音频。", "missing audio");
if (args is ["--public" or "--all" or "--audio" or "--subtitles", var link, var destination])
{
    foreach (var kind in Enum.GetValues<LinkKind>())
    {
        if (args[0] == "--public" ? kind == LinkKind.All : args[0] != "--" + kind.ToString().ToLowerInvariant()) continue;
        var folder = Directory.CreateDirectory(Path.Combine(destination, kind.ToString()));
        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            int count = await LinkDownload.RunAsync(link, kind, folder.FullName, timeout.Token, true);
            Console.WriteLine($"{kind} saved {count} files");
        }
        catch (InvalidOperationException e) { Console.WriteLine($"{kind} {e.Message}"); Environment.ExitCode = 1; }
        catch (OperationCanceledException) { Console.WriteLine($"{kind} timeout"); Environment.ExitCode = 1; }
    }
    return;
}
var root = Directory.CreateTempSubdirectory();
try
{
    var config = Path.Combine(root.FullName, "settings", "link-download.json");
    var defaults = new LinkDownloadSettings();
    Check(LinkDownloadSettings.Load(config) == defaults, "missing preferences");
    var chosen = new LinkDownloadSettings(720, root.CreateSubdirectory("示例").FullName);
    Check(defaults == LinkDownloadSettings.Load() && chosen.Save() && LinkDownloadSettings.Load() == chosen &&
        defaults.Save() && !File.Exists(config), "test-only settings stay in memory");
    foreach (int limit in new[] { 2160, 1440, 1080, 720, 480, 0 })
    {
        var preference = new LinkDownloadSettings(limit);
        Check(preference.Save(config) && LinkDownloadSettings.Load(config) == preference,
            "saving quality alone does not persist a default folder");
    }
    Check(chosen.Save(config) && LinkDownloadSettings.Load(config) == chosen, "preferences round trip");
    using (var stored = JsonDocument.Parse(File.ReadAllBytes(config)))
        Check(stored.RootElement.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "Folder", "MaxHeight" }),
            "only folder and quality are stored");
    Check(!new LinkDownloadSettings(777).Save(config) && !new LinkDownloadSettings(720, url).Save(config) &&
        !new LinkDownloadSettings(0, "..").Save(config) && LinkDownloadSettings.Load(config) == chosen, "reject invalid preferences");
    using (var reader = File.Open(config, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
    {
        Check(defaults.Save(config), "replace settings during read");
        Check(LinkDownloadSettings.Load(config) == defaults, "new readers see current settings");
        Check(JsonSerializer.Deserialize<LinkDownloadSettings>(reader) == chosen, "open readers retain previous settings");
    }
    foreach (var bad in new[] { "null", "{", "{\"MaxHeight\":-1}", "{\"Folder\":\"https://example.org\"}", new string('x', 300000) })
    {
        File.WriteAllText(config, bad);
        Check(LinkDownloadSettings.Load(config) == defaults, "corrupt settings");
    }
    Check(!chosen.Save(root.CreateSubdirectory("collision").FullName) && root.GetFiles("*.tmp").Length == 0,
        "write failure leaves no temporary settings");
    var temp = root.CreateSubdirectory("stage");
    File.WriteAllText(Path.Combine(root.FullName, "song.mp3"), "original");
    foreach (var name in new[] { "song.mp3", "bad.exe", "song.mp3.part", "other.mp4", "empty.mp3" })
        File.WriteAllText(Path.Combine(temp.FullName, name), name.StartsWith("empty") ? "" : "sample");
    Check(LinkDownload.Save(temp.FullName, root.FullName, LinkKind.Audio) == 1, "filter");
    Check(File.ReadAllText(Path.Combine(root.FullName, "song.mp3")) == "original" &&
        root.GetFiles("*.mp3").Length == 2, "no overwrite");
    var mixed = root.CreateSubdirectory("mixed");
    foreach (string name in new[] { "title.f137.mp4", "title.f251.webm", "title.mp3", "title.mkv", "title.en.srt" })
        File.WriteAllText(Path.Combine(mixed.FullName, name), "fixture");
    Check(LinkDownload.Save(mixed.FullName, root.FullName, LinkKind.All) == 3 &&
        mixed.GetFiles().All(f => f.Name.Contains(".f")) && root.GetFiles("*.mkv").Length == 1, "discard separate tracks");
    if (args is ["--fixture", var port] && ushort.TryParse(port, out var number))
    {
        string origin = $"http://127.0.0.1:{number}";
        foreach (var kind in Enum.GetValues<LinkKind>())
        {
            var target = root.CreateSubdirectory(kind.ToString());
            int count = await LinkDownload.DownloadAsync(origin + "/index.html", kind, target.FullName, default, true);
            if (kind == LinkKind.All)
            {
                Check(count == 3 && target.GetFiles().Select(f => f.Extension).Order().SequenceEqual(new[] { ".mp3", ".mp4", ".vtt" }),
                    "three files from one request");
                continue;
            }
            var result = target.GetFiles().Single();
            Check(count == 1 && result.Extension == (kind == LinkKind.Video ? ".mp4" :
                kind == LinkKind.Audio ? ".mp3" : ".vtt") && result.Length > 10, "media");
            Console.WriteLine($"{kind} {result.Length} bytes");
        }
        foreach (var (kind, limit, expected) in new[] {
            (LinkKind.Video, 0, 720), (LinkKind.All, 480, 360), (LinkKind.Video, 720, 720), (LinkKind.Video, 480, 360) })
        {
            var target = root.CreateSubdirectory($"{kind}-{limit}");
            int count = await LinkDownload.DownloadAsync(origin + "/master.m3u8", kind, target.FullName, default, true, limit);
            Check(count == (kind == LinkKind.All ? 2 : 1), "HLS media count");
            var video = target.GetFiles().Single(f => f.Extension != ".mp3");
            using var probe = Process.Start(new ProcessStartInfo("ffprobe")
            {
                ArgumentList = { "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=height", "-of", "csv=p=0", video.FullName },
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            })!;
            string height = (await probe.StandardOutput.ReadToEndAsync()).Trim();
            await probe.WaitForExitAsync();
            Check(probe.ExitCode == 0 && height == expected.ToString(), $"height limit {limit}, actual {height}");
            Console.WriteLine($"{kind} max {limit} -> {height}p");
        }
        var unmatched = root.CreateSubdirectory("unmatched");
        try
        {
            await LinkDownload.DownloadAsync(origin + "/high-only.m3u8", LinkKind.Video, unmatched.FullName, default, false, 480);
            throw new Exception("quality limit bypassed");
        }
        catch (InvalidOperationException e)
        {
            Check(e.Message.Contains("480p") && !unmatched.EnumerateFileSystemInfos().Any(), "no match and cleanup");
        }
        using var cancel = new System.Threading.CancellationTokenSource(1200);
        try
        {
            await LinkDownload.DownloadAsync(origin + "/slow", LinkKind.Video, root.FullName, cancel.Token, false);
            throw new Exception("cancel failed");
        }
        catch (OperationCanceledException) { Check(root.GetDirectories(".lefty-*").Length == 0, "cleanup"); }
    }
}
finally { root.Delete(true); }
Console.WriteLine("Link download checks passed.");
