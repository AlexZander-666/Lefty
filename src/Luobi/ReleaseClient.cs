using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

internal sealed record ReleaseAsset(string Version, string Name, long Size, long Id, string Digest, string? PublicTag = null,
    bool FromCatalog = false);

internal static class ReleaseClient
{
    private const string Repository = "AlexZander-666/Lefty";
    private const string Page = "https://github.com/" + Repository + "/releases";
    private const string Mirror = "https://gh-proxy.com/";
    private static readonly HttpClient Public = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
    }) { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly Version Current = typeof(ReleaseClient).Assembly.GetName().Version!;
    internal static string CurrentVersion => Current.ToString(Current.Build > 0 ? 3 : 2);

    private sealed record Release(string? TagName, bool? Draft, bool? Prerelease, Item?[]? Assets);
    private sealed record Item(string? Name, long Size, long Id, string? Digest, string? State);
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private const int MetadataLimit = 4 * 1024 * 1024;
    internal static Task<ReleaseAsset?> CheckAsync(bool lite, CancellationToken token) =>
        Task.Run(() => CheckAsync(Public, Current, lite, token), token);

    internal static async Task<ReleaseAsset?> CheckAsync(HttpClient client, Version current, bool lite, CancellationToken token)
    {
        using var json = new MemoryStream();
        bool restricted = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            if (await TryPublicAsync(client, null, json, MetadataLimit, null, timeout.Token))
                return Parse(json.ToArray(), current, lite, publicListing: true);
            restricted = true;
        }
        catch (HttpRequestException) { }
        catch (HttpIOException) { }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }

        // Never forward a signed URL, credentials or partial API response to the public catalog.
        token.ThrowIfCancellationRequested();
        json.SetLength(0);
        using var fallback = CancellationTokenSource.CreateLinkedTokenSource(token);
        fallback.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://lefty.zuo.dpdns.org/downloads.json");
            request.Headers.UserAgent.ParseAdd("Lefty/" + CurrentVersion);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, fallback.Token);
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > MetadataLimit)
                throw new InvalidDataException();
            await using var stream = await response.Content.ReadAsStreamAsync(fallback.Token);
            await ReceiveAsync(stream, json, MetadataLimit, null, fallback.Token);
            return ParseCatalog(json.ToArray(), current, lite) ?? throw new InvalidDataException();
        }
        catch (HttpRequestException) when (restricted)
        {
            json.SetLength(0);
            try { await RequestWithCliAsync(null, json, MetadataLimit, null, fallback.Token, false); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException(); }
            return Parse(json.ToArray(), current, lite);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException(); }
    }

    internal static ReleaseAsset? ParseCatalog(byte[] json, Version current, bool lite) =>
        Parse(json, current, lite, publicListing: true, catalog: true);

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    internal static bool IsCurrent(ReleaseAsset asset) => Normalize(Version.Parse(asset.Version)) == Normalize(Current);

    internal static ReleaseAsset? Parse(byte[] json, Version current, bool lite, bool publicListing = false, bool catalog = false)
    {
        Release?[] releases;
        try { releases = JsonSerializer.Deserialize<Release?[]>(json, Options) ?? throw new InvalidDataException(); }
        catch (JsonException) { throw new InvalidDataException(); }

        // Native, macOS, Full and Lite are published independently. Choose by
        // numeric version and exact file name, never by publication order.
        var installed = Normalize(current);
        Version? best = null;
        string? number = null;
        string? publicTag = null;
        Item? item = null;
        foreach (var release in releases)
        {
            if (release is not { TagName: string tag } || !catalog && (release.Draft == null || release.Prerelease == null))
                throw new InvalidDataException();
            if (release.Draft == true || release.Prerelease == true) continue;
            string value = tag.StartsWith('v') ? tag[1..] : tag;
            if (!Version.TryParse(value, out var version) || version.Revision >= 0 || version.ToString() != value)
                continue;
            version = Normalize(version);
            if (version < installed || version < best) continue;
            string name = $"Lefty-v{value}-win-x64{(lite ? "-lite" : "")}.zip";
            var matches = release.Assets?.Where(a => a?.Name == name).ToArray() ?? throw new InvalidDataException();
            if (matches.Length == 0) continue;
            // A duplicate or corrupt newest package is an error. Do not
            // silently offer a different version if verification fails.
            item = version != best && matches.Length == 1 ? matches[0] : null;
            best = version;
            number = value;
            publicTag = publicListing ? tag : null;
        }

        if (number == null) return null;
        if (item is not { Name: string file, Size: > 0 and <= 1_073_741_824, Digest: { Length: 71 } digest } ||
            (catalog ? item.State != "uploaded" : item.Id <= 0) ||
            !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(char.IsAsciiHexDigit))
            throw new InvalidDataException();
        return new ReleaseAsset(number, file, item.Size, catalog ? 0 : item.Id, digest[7..], publicTag, catalog);
    }

    internal static Task DownloadAsync(ReleaseAsset asset, string destination, IProgress<double> progress,
        CancellationToken token) => Task.Run(async () =>
    {
        if (asset.FromCatalog)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            try
            {
                await SaveAsync(asset, destination, (file, cancel) =>
                    ReadPublicAttachmentAsync(Public, asset, file, progress, cancel), timeout.Token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException(); }
        }
        else await SaveAsync(asset, destination, (file, cancel) =>
            RequestAsync(asset.Id, file, asset.Size, progress, cancel), token);
        progress.Report(1);
    }, token);

    internal static Task DownloadMirrorAsync(ReleaseAsset asset, string destination, IProgress<double> progress,
        CancellationToken token) => Task.Run(async () =>
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        try
        {
            await SaveAsync(asset, destination, (file, cancel) =>
                ReadMirrorAsync(Public, asset, file, progress, cancel), timeout.Token, mirror: true);
            progress.Report(1);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException(); }
    }, token);

    private static string PublicAttachment(ReleaseAsset asset)
    {
        if (asset.PublicTag is not string tag || !Version.TryParse(asset.Version, out var number) ||
            number.Revision >= 0 || number.ToString() != asset.Version ||
            (tag != asset.Version && tag != "v" + asset.Version) ||
            (asset.Name != $"Lefty-v{asset.Version}-win-x64.zip" &&
             asset.Name != $"Lefty-v{asset.Version}-win-x64-lite.zip")) throw new InvalidDataException();
        return $"{Page}/download/{tag}/{asset.Name}";
    }

    internal static async Task ReadPublicAttachmentAsync(HttpClient client, ReleaseAsset asset, Stream output,
        IProgress<double>? progress, CancellationToken token)
    {
        if (!await ReadGitHubAsync(client, new Uri(PublicAttachment(asset)), true, output, asset.Size, progress, token))
            throw new HttpRequestException();
    }

    internal static async Task ReadMirrorAsync(HttpClient client, ReleaseAsset asset, Stream output,
        IProgress<double>? progress, CancellationToken token)
    {
        // No signed URLs, credentials, redirects or silent source changes on the mirror.
        string url = Mirror + PublicAttachment(asset);
        for (int attempt = 0; ; attempt++)
        {
            long offset = output.Position;
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("Lefty/" + CurrentVersion);
            request.Headers.Accept.ParseAdd("application/octet-stream");
            if (offset > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, null);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            var range = response.Content.Headers.ContentRange;
            if (response.Content.Headers.ContentLength is long size && size != asset.Size - offset ||
                (offset == 0 ? response.StatusCode != HttpStatusCode.OK :
                    response.StatusCode != HttpStatusCode.PartialContent || range?.Unit != "bytes" ||
                    range.From != offset || range.To != asset.Size - 1 || range.Length != asset.Size))
                throw new InvalidDataException();
            await using var input = await response.Content.ReadAsStreamAsync(token);
            try
            {
                await ReceiveAsync(input, output, asset.Size, progress, token);
                if (output.Position == asset.Size) return;
            }
            catch (HttpIOException ex) when (ex.HttpRequestError == HttpRequestError.ResponseEnded &&
                output.Position > offset && output.Position < asset.Size) { }
            // Resume only an interrupted transfer that made progress. SaveAsync
            // still verifies the complete file against the release digest.
            if (attempt >= 2 || output.Position == offset) throw new HttpRequestException("Incomplete response.");
            await Task.Delay(300 * (attempt + 1), token);
        }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, nint token,
        [MarshalAs(UnmanagedType.LPWStr)] out string path);

    internal static string DownloadsFolder()
    {
        Guid id = new("374DE290-123F-4565-9164-39C4925E467B");
        if (SHGetKnownFolderPath(ref id, 0x4000, 0, out var path) != 0 ||
            !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            new DriveInfo(path).DriveType != DriveType.Fixed) throw new IOException();
        return Directory.CreateDirectory(path).FullName;
    }

    internal static string AvailablePath(string folder, string name)
    {
        if (Path.GetFileName(name) != name || name.Contains(':') || !name.EndsWith(".zip", StringComparison.Ordinal))
            throw new InvalidDataException();
        for (int i = 0; i < 1000; i++)
        {
            string path = Path.Combine(folder, i == 0 ? name : $"{name[..^4]} ({i}).zip");
            if (!Path.Exists(path)) return path;
        }
        throw new IOException();
    }

    internal static async Task SaveAsync(ReleaseAsset asset, string destination,
        Func<Stream, CancellationToken, Task> receive, CancellationToken token, bool mirror = false)
    {
        token.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(destination) || !destination.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(destination).Contains(':') || File.Exists(destination)) throw new IOException();
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString("N") + ".part");
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, true);
        try
        {
            await using (file)
            {
                await receive(file, token);
                token.ThrowIfCancellationRequested();
                if (file.Length != asset.Size) throw new InvalidDataException();
                file.Position = 0;
                byte[] hash = await SHA256.HashDataAsync(file, token);
                if (!Convert.ToHexString(hash).Equals(asset.Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                MarkInternetDownload(file, mirror);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, destination);
        }
        catch { File.Delete(temp); throw; }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool GetVolumeInformationByHandleW(SafeFileHandle file, nint label, uint labelSize,
        nint serial, nint maxLength, out uint flags, nint fileSystem, uint fileSystemSize);

    private static void MarkInternetDownload(FileStream file, bool mirror)
    {
        if (!OperatingSystem.IsWindows()) return;
        const uint namedStreams = 0x00040000;
        // Check the actual volume, including mount points. FAT/exFAT cannot store a zone stream.
        if (GetVolumeInformationByHandleW(file.SafeFileHandle, 0, 0, 0, 0, out uint flags, 0, 0)
            && (flags & namedStreams) == 0) return;
        File.WriteAllText(file.Name + ":Zone.Identifier", $"[ZoneTransfer]\r\nZoneId=3\r\nHostUrl={(mirror ? Mirror : Page)}\r\n");
    }

    internal static Task ReadReleaseAsync(long? id, Stream output, long limit, CancellationToken token) =>
        RequestAsync(id, output, limit, null, token, latest: true);

    // The optional looks pack still reads a single latest-release object.
    private static string Resource(long? id, bool latest) =>
        $"repos/{Repository}/releases" + (id.HasValue ? $"/assets/{id}" : latest ? "/latest" : "?per_page=50");

    // False means this response required the signed-in CLI and must stay on GitHub.
    private static async Task<bool> RequestAsync(long? id, Stream output, long limit, IProgress<double>? progress,
        CancellationToken token, bool latest = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(id.HasValue ? TimeSpan.FromMinutes(15) : TimeSpan.FromSeconds(30));
        try
        {
            if (await TryPublicAsync(Public, id, output, limit, progress, timeout.Token, latest)) return true;
            await RequestWithCliAsync(id, output, limit, progress, timeout.Token, latest);
            return false;
        }
        catch (OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }
    }

    // Only an access or quota response from the original API may use the
    // signed-in CLI. Never pass a redirected URL or credentials to a helper.
    internal static Task<bool> TryPublicAsync(HttpClient client, long? id, Stream output, long limit,
        IProgress<double>? progress, CancellationToken token, bool latest = false) =>
        ReadGitHubAsync(client, new Uri("https://api.github.com/" + Resource(id, latest)), id.HasValue,
            output, limit, progress, token);

    private static async Task<bool> ReadGitHubAsync(HttpClient client, Uri url, bool attachment, Stream output, long limit,
        IProgress<double>? progress, CancellationToken token)
    {
        for (int hop = 0; hop <= 3; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("Lefty/" + CurrentVersion);
            request.Headers.Accept.ParseAdd(attachment ? "application/octet-stream" : "application/vnd.github+json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (hop == 0 && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                or HttpStatusCode.NotFound or HttpStatusCode.TooManyRequests) return false;
            if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or
                HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (!attachment || response.Headers.Location is not { IsAbsoluteUri: true } next ||
                    next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0 ||
                    next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"
                        or "github-releases.githubusercontent.com")) throw new InvalidDataException();
                url = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > limit)
                throw new InvalidDataException();
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await ReceiveAsync(input, output, limit, progress, token);
            return true;
        }
        throw new InvalidDataException();
    }

    private static async Task ReceiveAsync(Stream input, Stream output, long limit, IProgress<double>? progress,
        CancellationToken token)
    {
        byte[] buffer = new byte[65536];
        long reported = 0;
        while (true)
        {
            int count = await input.ReadAsync(buffer, token);
            if (count == 0) break;
            if (output.Position + count > limit) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            if (output.Position - reported >= Math.Max(buffer.Length, limit / 200))
            {
                reported = output.Position;
                progress?.Report(0.99 * reported / limit);
            }
        }
    }

    private static async Task RequestWithCliAsync(long? id, Stream output, long limit, IProgress<double>? progress,
        CancellationToken token, bool latest)
    {
        // Never search the current directory or pass credentials through the application.
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI");
        string exe = Path.Combine(directory, "gh.exe");
        if (!Path.IsPathFullyQualified(exe) || !File.Exists(exe)) throw new FileNotFoundException();
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            ArgumentList = { "api", "--hostname", "github.com", Resource(id, latest) }
        };
        if (id.HasValue)
        {
            info.ArgumentList.Add("-H");
            info.ArgumentList.Add("Accept: application/octet-stream");
        }
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        info.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        info.Environment.Remove("GH_DEBUG");
        info.Environment.Remove("GH_FORCE_TTY");
        using var process = new Process { StartInfo = info };
        token.ThrowIfCancellationRequested();
        try { process.Start(); }
        catch (Win32Exception) { throw new FileNotFoundException(); }
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
        }
        // Closing gh also interrupts a blocked pipe read on Windows.
        using var stop = token.Register(Stop);
        try
        {
            process.StandardInput.Close();
            var discard = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
            await ReceiveAsync(process.StandardOutput.BaseStream, output, limit, progress, token);
            await discard;
            await process.WaitForExitAsync(token);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new HttpRequestException();
        }
        catch (Exception) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
        finally { Stop(); }
    }
}
