using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static class FfmpegPackage
{
    internal const string FolderName = "ffmpeg-9.1-essentials";
    private const string Build = FolderName + "_build";
    private const int ArchiveSize = 119467219;
    private const string ArchiveHash = "B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD";
    private static readonly Uri[] Mirrors =
    [
        new($"https://www.gyan.dev/ffmpeg/builds/packages/{Build}.zip"),
        new($"https://github.com/GyanD/codexffmpeg/releases/download/9.1/{Build}.zip")
    ];
    private sealed record Part(string Entry, int Size, string Hash);
    private static readonly Part[] Parts =
    [
        new($"{Build}/bin/ffmpeg.exe", 110590976, "ED8F66CB877087A96F5BBB40A2944F0E764F2AD8870D5CB647360D912E62BC07"),
        new($"{Build}/LICENSE", 35147, "8CEB4B9EE5ADEDDE47B31E975C1D90C73AD27B6B165A1DCD80C7C545EB65B903")
    ];
    private static readonly Lazy<HttpClient> Client = new(() => new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(20)
    }));
    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Luobi");
    private static bool LocalRoot(string root) => Path.IsPathFullyQualified(root) && Path.GetPathRoot(root)?.Length == 3 &&
        new DriveInfo(root).DriveType == DriveType.Fixed;
    private static bool Link(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    internal static string? Local() => LocalIn(Root);

    internal static string? LocalIn(string root)
    {
        try
        {
            string folder = Path.Combine(root, FolderName);
            if (!LocalRoot(root) || !Directory.Exists(folder) || Link(root) || Link(folder) ||
                Directory.EnumerateFileSystemEntries(folder).Take(Parts.Length + 1).Count() != Parts.Length) return null;
            foreach (var part in Parts)
            {
                string path = Path.Combine(folder, Path.GetFileName(part.Entry));
                if (Link(path)) return null;
                using var file = File.OpenRead(path);
                if (file.Length != part.Size || Convert.ToHexString(SHA256.HashData(file)) != part.Hash) return null;
            }
            return Path.Combine(folder, "ffmpeg.exe");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    internal static Task<string?> InstallAsync(IProgress<double> progress, CancellationToken token) =>
        Program.Testing ? Task.FromResult<string?>(null) : InstallInAsync(Root, Client.Value, progress, token);

    internal static async Task<string?> InstallInAsync(string root, HttpClient client, IProgress<double> progress,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string target = Path.Combine(root, FolderName);
        string stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var created = new List<string>();
        bool staging = false;
        try
        {
            if (!LocalRoot(root) || Link(Directory.CreateDirectory(root).FullName)) return null;
            if (Directory.Exists(target) || File.Exists(target))
            {
                var existing = LocalIn(root);
                if (existing != null) progress.Report(1);
                return existing;
            }
            Directory.CreateDirectory(stage);
            if (Link(stage)) return null;
            staging = true;
            double reported = 0;
            int total = ArchiveSize + Parts.Sum(p => p.Size);
            void Report(int bytes)
            {
                // A failed mirror may have sent more data than its replacement.
                double fraction = (double)bytes / total;
                if (fraction < reported + .002 || fraction >= 1) return;
                progress.Report(reported = fraction);
            }
            await using (var zip = new FileStream(Path.Combine(stage, "download.zip"), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose))
            {
                if (!await Download(client, zip, Report, token).ConfigureAwait(false)) return null;
                zip.Position = 0;
                using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
                int completed = ArchiveSize;
                foreach (var part in Parts)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = archive.GetEntry(part.Entry);
                    if (entry == null || entry.Length != part.Size) return null;
                    // Derive the output only from our fixed allowlist, never from the ZIP.
                    string path = Path.Combine(stage, Path.GetFileName(part.Entry));
                    await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
                    created.Add(path);
                    using var input = entry.Open();
                    await CopyVerified(input, output, part.Size, part.Hash, n => Report(completed + n), token).ConfigureAwait(false);
                    completed += part.Size;
                }
            }
            token.ThrowIfCancellationRequested();
            Directory.Move(stage, target); // Same-volume publication, never replace an existing directory.
            staging = false;
            progress.Report(1);
            return Path.Combine(target, "ffmpeg.exe");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
        finally
        {
            if (staging)
            {
                try
                {
                    if (!Link(stage))
                    {
                        foreach (string file in created) File.Delete(file);
                        Directory.Delete(stage);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static async Task<bool> Download(HttpClient client, FileStream zip, Action<int> report, CancellationToken token)
    {
        foreach (var mirror in Mirrors)
        {
            token.ThrowIfCancellationRequested();
            zip.SetLength(0);
            zip.Position = 0;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            try
            {
                var uri = mirror;
                for (int hop = 0; hop <= 4; hop++)
                {
                    if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                        uri.IdnHost is not ("www.gyan.dev" or "gyan.dev" or "github.com" or
                            "release-assets.githubusercontent.com" or "objects.githubusercontent.com")) break;
                    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                    request.Headers.UserAgent.ParseAdd("Lefty/" + ReleaseClient.CurrentVersion);
                    using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                        timeout.Token).ConfigureAwait(false);
                    if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
                        HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                    {
                        if (response.Headers.Location is not { } location) break;
                        uri = new Uri(uri, location);
                        continue;
                    }
                    if (response.StatusCode != HttpStatusCode.OK ||
                        response.Content.Headers.ContentLength is long size && size != ArchiveSize) break;
                    await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                    await CopyVerified(input, zip, ArchiveSize, ArchiveHash, report, timeout.Token).ConfigureAwait(false);
                    return true;
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UriFormatException) { }
        }
        token.ThrowIfCancellationRequested();
        return false;
    }

    private static async Task CopyVerified(Stream input, Stream output, int size, string hash, Action<int> report,
        CancellationToken token)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        int written = 0;
        while (await input.ReadAsync(buffer, token).ConfigureAwait(false) is int n && n > 0)
        {
            if (n > size - written) throw new InvalidDataException();
            digest.AppendData(buffer, 0, n);
            await output.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
            report(written += n);
        }
        if (written != size || Convert.ToHexString(digest.GetHashAndReset()) != hash) throw new InvalidDataException();
    }
}
