using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal enum LinkKind { Video, Audio, Subtitles, All }

internal static class LinkDownload
{
    internal static bool Valid(string url)
    {
        if (url.Length > 8192 || url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == '\\') ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") ||
            uri.UserInfo.Length != 0 || uri.IsLoopback || uri.Port == 0) return false;
        string host = uri.IdnHost.TrimEnd('.');
        if (!IPAddress.TryParse(host, out var ip))
            return uri.HostNameType == UriHostNameType.Dns && host.Contains('.') &&
                !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) &&
                !host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        byte[] b = ip.GetAddressBytes();
        if (b.Length == 16) return (b[0] & 0xe0) == 0x20;
        return b[0] is not (0 or 10 or 127 or >= 224) &&
            !(b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and <= 31 ||
              b[0] == 192 && b[1] == 168 || b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    internal static List<string> Arguments(string url, LinkKind kind, int maxHeight = 0)
    {
        if (!LinkDownloadSettings.Supported(maxHeight)) throw new ArgumentOutOfRangeException(nameof(maxHeight));
        // Apply the same ceiling to merged, muxed and video-only fallbacks. Unknown heights cannot prove the limit.
        string cap = maxHeight == 0 ? "" : $"[height<={maxHeight}]";
        string video = $"bv*{cap}+ba/b{cap}";
        List<string> args = ["--ignore-config", "--no-plugin-dirs", "--no-remote-components", "--no-cache-dir",
            "--no-cookies", "--no-cookies-from-browser", "--no-geo-bypass",
            "--no-playlist", "--playlist-items", "1", "--match-filters", "!playlist_index & !is_live",
            "--socket-timeout", "20", "--retries", "2", "--no-progress", "--no-overwrites",
            "--windows-filenames", "-o", "%(title).100B.%(ext)s"];
        args.AddRange(kind switch
        {
            LinkKind.Video => ["-f", $"{video}/bv{cap}"],
            LinkKind.Audio => ["-f", "ba/b", "--extract-audio", "--audio-format", "mp3"],
            LinkKind.Subtitles => ["--skip-download", "--write-auto-subs"],
            LinkKind.All => ["-f", video, "--keep-video", "--extract-audio", "--audio-format", "mp3"],
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        });
        if (kind is LinkKind.All or LinkKind.Subtitles)
            args.AddRange(["--write-subs", "--sub-langs",
                "(?i)(?:en(?:[-_](?:us|gb|orig))?|zh(?:[-_](?:hans|hant|cn|tw|hk|sg|orig))*|cmn(?:[-_](?:hans|hant))?|chs|cht|zho|chi|ai-(?:zh|en))",
                "--sub-format", "srt/vtt/best"]);
        args.Add("--");
        args.Add(url);
        return args;
    }

    private static string? Find(string name)
    {
        foreach (string item in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Prepend(AppContext.BaseDirectory))
        {
            string dir = item.Trim('"');
            if (!Path.IsPathFullyQualified(dir) || Path.GetPathRoot(dir)?.Length != 3 ||
                new DriveInfo(dir[..3]).DriveType != DriveType.Fixed) continue;
            string path = Path.Combine(dir, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static Task<int> RunAsync(string url, LinkKind kind, string folder, CancellationToken token, bool english, int maxHeight = 0)
    {
        if (!Valid(url)) throw new InvalidOperationException(english ?
            "Enter one public HTTP or HTTPS link without credentials." : "请输入一条不含账号密码的公开 HTTP 或 HTTPS 链接。");
        return Task.Run(() => DownloadAsync(url, kind, folder, token, english, maxHeight), token);
    }

    internal static string? Diagnostic(string line, LinkKind kind, bool english, int maxHeight = 0)
    {
        bool Has(string value) => line.Contains(value, StringComparison.OrdinalIgnoreCase);
        if (Has("Subtitles are only available when logged in") && kind != LinkKind.Subtitles) return null;
        if (Has("Sign in to confirm") || Has("Fresh cookies") || Has("only available when logged in") || Has("Login required"))
            return english ? "Login or verification required." : "平台要求登录或验证。";
        if (Has("unable to obtain file audio codec") || Has("no audio stream"))
            return english ? "No audio available." : "无可用音频。";
        if (Has("Requested format is not available") && maxHeight > 0 && kind is LinkKind.Video or LinkKind.All)
            return english ? $"No matching video at {maxHeight}p or below. Try a higher limit or Highest."
                : $"未找到 {maxHeight}p 或更低的匹配视频，请提高画质上限或选择最高画质。";
        if (Has("Requested format is not available") || Has("No video formats found"))
            return Missing(kind, english);
        if (Has("HTTP Error 412") || Has("HTTP Error 403") || Has("HTTP Error 429"))
            return english ? "The site refused this request. Try again later." : "平台拒绝了本次下载请求，请稍后再试。";
        if (Has("Unsupported URL") || Has("KeyError: 'bvid'") || Has("KeyError('bvid')"))
            return english ? "Unsupported link. Try the public video page." : "暂时无法解析，请尝试公开视频详情页链接。";
        return null;
    }

    private static string Missing(LinkKind kind, bool english) => kind switch
    {
        LinkKind.Subtitles => english ? "No matching subtitles." : "无可用字幕。",
        LinkKind.Audio => english ? "No audio available." : "无可用音频。",
        LinkKind.Video => english ? "No video available." : "无可用视频。",
        _ => english ? "No matching media." : "无匹配的音视频。"
    };

    private static async Task<string?> ReadDiagnostic(StreamReader reader, LinkKind kind, bool english, int maxHeight)
    {
        string? message = null;
        while (await reader.ReadLineAsync() is string line)
            message ??= Diagnostic(line, kind, english, maxHeight);
        return message;
    }

    internal static async Task<int> DownloadAsync(string url, LinkKind kind, string folder, CancellationToken token, bool english, int maxHeight = 0)
    {
        string engine = Find("yt-dlp.exe") ?? throw new InvalidOperationException(english ?
            "Place yt-dlp.exe beside Lefty.exe or in PATH." : "请将 yt-dlp.exe 放在 Lefty.exe 同目录或 PATH 中。");
        string? ffmpeg = Find("ffmpeg.exe");
#if WINDOWS
        if (kind != LinkKind.Subtitles) ffmpeg ??= FeaturePackages.LocalFfmpeg();
#endif
        if (kind != LinkKind.Subtitles && ffmpeg == null)
            throw new InvalidOperationException(english ? "Install FFmpeg for video and audio." : "视频和音频需要安装 FFmpeg。");
        token.ThrowIfCancellationRequested();
        string stage = Path.Combine(folder, ".lefty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var info = new ProcessStartInfo(engine)
            {
                WorkingDirectory = stage, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.Environment.Remove("FFREPORT");
            info.Environment.Remove("NODE_OPTIONS");
            info.Environment.Remove("NODE_PATH");
            string host = new Uri(url).IdnHost.TrimEnd('.');
            if ((host is "youtube.com" or "youtu.be" or "youtube-nocookie.com" ||
                host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase)) && Find("node.exe") is string node)
            {
                info.ArgumentList.Add("--js-runtimes");
                info.ArgumentList.Add("node:" + node);
            }
            if (ffmpeg != null)
            {
                info.ArgumentList.Add("--ffmpeg-location");
                info.ArgumentList.Add(ffmpeg);
            }
            foreach (string arg in Arguments(url, kind, maxHeight)) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new IOException();
            process.StandardInput.Close();
            var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var error = ReadDiagnostic(process.StandardError, kind, english, maxHeight);
            try { await process.WaitForExitAsync(token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                await process.WaitForExitAsync();
                throw;
            }
            await Task.WhenAll(output, error);
            token.ThrowIfCancellationRequested();
            if ((process.ExitCode != 0 || kind == LinkKind.Subtitles && !Directory.EnumerateFiles(stage).Any()) &&
                await error is string reason) throw new InvalidOperationException(reason);
            if (process.ExitCode != 0)
                throw new InvalidOperationException(english ? "Download failed. Check the public link, network and tools."
                    : "下载失败，请检查公开链接、网络和下载组件。");
            int count = Save(stage, folder, kind);
            if (count == 0) throw new InvalidOperationException(Missing(kind, english));
            return count;
        }
        finally
        {
            try { Directory.Delete(stage, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static int Save(string stage, string folder, LinkKind kind, string? stem = null)
    {
        if (kind == LinkKind.All)
        {
            // --keep-video also retains separate streams. Only the merged file shares the MP3 stem.
            var audio = new DirectoryInfo(stage).GetFiles("*.mp3").SingleOrDefault();
            if (audio == null || audio.Length == 0 || audio.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 0;
            string title = Path.GetFileNameWithoutExtension(audio.Name);
            if (Save(stage, folder, LinkKind.Video, title) != 1) return 0;
            return 1 + Save(stage, folder, LinkKind.Audio, title) + Save(stage, folder, LinkKind.Subtitles);
        }
        int saved = 0;
        foreach (var file in new DirectoryInfo(stage).GetFiles())
        {
            if (file.Length == 0 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            string ext = file.Extension.ToLowerInvariant();
            bool allowed = kind switch
            {
                LinkKind.Audio => ext == ".mp3",
                LinkKind.Video => ext is ".mp4" or ".webm" or ".mkv" or ".mov" or ".flv" or ".avi" or ".m4v" or ".ts" or ".mpeg" or ".3gp" or ".ogv",
                LinkKind.Subtitles => ext is ".vtt" or ".srt" or ".ass" or ".ttml" or ".srv1" or ".srv2" or ".srv3" or ".json3",
                _ => false
            };
            if (!allowed) continue;
            string name = Path.GetFileNameWithoutExtension(file.Name);
            if (stem != null && name != stem) continue;
            for (int i = 0; ; i++)
            {
                string target = Path.Combine(folder, i == 0 ? file.Name : $"{name} ({i}){ext}");
                try { file.MoveTo(target); break; }
                catch (IOException) when (i < 999 && (File.Exists(target) || Directory.Exists(target))) { }
            }
            saved++;
            if (kind != LinkKind.Subtitles) break;
        }
        return saved;
    }
}
