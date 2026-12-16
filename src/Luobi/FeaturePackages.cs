using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

// Only unmodified, independently downloadable assemblies from the Windows
// publish. Update both hashes when changing the corresponding PackageReference.
internal static class FeaturePackages
{
    internal sealed record Package(string Source, int Size, string ArchiveHash, string Entry, int Length, string Hash)
    {
        internal string FileName => Path.GetFileName(Entry);
    }

    private static readonly Package[] Qr = [
        new("zxing.net/0.16.11/zxing.net.0.16.11.nupkg", 10442206,
            "7D39234D668E558B3D374D18116ED57021D7C0DF482801F1E1DB4F1DB9314EC3",
            "lib/net8.0/zxing.dll", 514560,
            "0AAD7A70AD42A48D74F75204A9DCF05A94BB1ED66C0824F49D6F8BD08FEFB127")
    ];
    private static readonly Package[] Recording = [
        new("naudio.core/2.4.0/naudio.core.2.4.0.nupkg", 142793,
            "63EC0488354353F035764E2CAE470B04AFB790B0E5A9706ED1987B9AF3CFE02F",
            "lib/netstandard2.0/NAudio.Core.dll", 189952,
            "732EEEB80055A946962DF3334A0574627CAF54E3BB300D214EA1BD7E7722A83A"),
        new("naudio.wasapi/2.4.0/naudio.wasapi.2.4.0.nupkg", 289531,
            "AEC112D586ADF06C467F444AEC745BDE4932D7B44D77B393634FE5EA09E20B12",
            "lib/netstandard2.0/NAudio.Wasapi.dll", 181248,
            "B3C3CF45593485FE07BE8EE120B6BC729B9FF6F9A3307880BB9189B46D3C52A4")
    ];

    private static readonly Lazy<HttpClient> Client = new(() =>
        new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }));
    private static Bundle? For(Feature feature) => feature switch
    {
        Feature.Qr => new Bundle(AppContext.BaseDirectory, Qr),
        Feature.Record => new Bundle(AppContext.BaseDirectory, Recording),
        Feature.Voice => new Bundle(AppContext.BaseDirectory, [Recording[0]]),
        _ => null
    };

    internal static bool Supported(Feature feature) => feature is Feature.Qr or Feature.Record;
    internal static bool Installed(Feature feature) => For(feature)?.Installed() == true;
    // NAudio.Core is also used to process dictation. Removing recording must
    // never break the microphone in an otherwise working installation.
    internal static bool Remove(Feature feature) => !Program.Testing && Supported(feature) &&
        (feature == Feature.Record ? new Bundle(AppContext.BaseDirectory, [Recording[1]]) : For(feature)!).Remove();

    internal static Task<bool> EnsureAsync(Window owner, Appearance style, Feature feature, CancellationToken token)
    {
        if (token.IsCancellationRequested || For(feature) is not { } bundle) return Task.FromResult(false);
        if (bundle.Installed()) return Task.FromResult(true);
        if (Program.Testing || !owner.IsVisible) return Task.FromResult(false);
        if (bundle.BlockedFile() is { } blocked)
        {
            Confirmation.Notify(owner, style, style.English
                ? $"Lefty couldn't verify {blocked}. The existing file was kept. Close Lefty and extract a fresh copy of the app into a new folder."
                : $"无法校验 {blocked}，原文件已保留。请先退出左助，将完整程序包重新解压到新目录。");
            return Task.FromResult(false);
        }
        var name = feature == Feature.Qr ? "ZXing" : feature == Feature.Voice ? "NAudio.Core" : "NAudio";
        var description = style.English
            ? $"“{Features.Name(feature, true)}” needs {name}. Download it from NuGet now?"
            : $"「{Features.Name(feature, false)}」缺少 {name} 组件。现在从 NuGet 下载吗？";
        var dialog = new ComponentPrompt(owner, style, description, (_, stop) => bundle.InstallAsync(stop));
        return Task.FromResult(dialog.Run(token));
    }

    internal static string? LocalFfmpeg() => FfmpegPackage.Local();

    internal static Task<string?> EnsureFfmpegAsync(Window owner, Appearance style, CancellationToken token)
    {
        if (Program.Testing || !owner.IsVisible || token.IsCancellationRequested) return Task.FromResult<string?>(null);
        string? encoder = null;
        var description = style.English
            ? "Audio and animated recordings need FFmpeg. Download the verified Windows build now? Silent MP4 works without it."
            : "录制声音或动图需要 FFmpeg。现在下载并校验 Windows 版吗？无声 MP4 可直接录制。";
        var dialog = new ComponentPrompt(owner, style, description, async (progress, stop) =>
        {
            encoder = await FfmpegPackage.InstallAsync(progress, stop).ConfigureAwait(false);
            return encoder != null;
        });
        return Task.FromResult(dialog.Run(token) ? encoder : null);
    }

    internal sealed class Bundle(string directory, Package[] packages, HttpClient? client = null)
    {
        private string Target(Package package) => Path.Combine(directory, package.FileName);

        private static bool Matches(Stream file, Package package) => file.Length == package.Length &&
            Convert.ToHexString(SHA256.HashData(file)) == package.Hash;

        private static bool Exists(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new IOException();
                return true;
            }
            catch (FileNotFoundException) { return false; }
        }

        internal bool Installed()
        {
            try
            {
                foreach (var package in packages)
                {
                    string path = Target(package);
                    if (!Exists(path)) return false;
                    using var file = File.OpenRead(path);
                    if (!Matches(file, package)) return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        internal string? BlockedFile()
        {
            foreach (var package in packages)
            {
                try
                {
                    string path = Target(package);
                    if (!Exists(path)) continue;
                    using var file = File.OpenRead(path);
                    if (!Matches(file, package)) return package.FileName;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return package.FileName; }
            }
            return null;
        }

        // Hash and mark the same exclusive handle for deletion. No path-based
        // delete after verification, no forced unlock, and no reboot-time jobs.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
            nint security, uint creation, uint flags, nint template);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle,
            int informationClass, ref byte disposition, uint size);

        private static bool Mark(FileStream file, byte delete) =>
            SetFileInformationByHandle(file.SafeFileHandle, 4 /* FileDispositionInfo */, ref delete, 1);

        internal bool Remove()
        {
            var files = new List<FileStream>();
            try
            {
                foreach (var package in packages)
                {
                    string path = Target(package);
                    if (!Exists(path)) continue;
                    if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly) ||
                        AppDomain.CurrentDomain.GetAssemblies().Any(a => string.Equals(a.GetName().Name,
                            Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase))) return false;
                    // GENERIC_READ | DELETE, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT.
                    var handle = CreateFileW(path, 0x80010000, 0, 0, 3, 0x00200000, 0);
                    if (handle.IsInvalid) { handle.Dispose(); return false; }
                    var file = new FileStream(handle, FileAccess.Read);
                    files.Add(file);
                    if (!Matches(file, package)) return false;
                }
                for (int i = 0; i < files.Count; ++i)
                {
                    if (Mark(files[i], 1)) continue;
                    for (int previous = 0; previous < i; ++previous) Mark(files[previous], 0);
                    return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
            finally { foreach (var file in files) file.Dispose(); }
        }

        private async Task<byte[]> Fetch(Package package, CancellationToken token)
        {
            var url = "https://api.nuget.org/v3-flatcontainer/" + package.Source;
            using var response = await (client ?? Client.Value).GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK ||
                (response.Content.Headers.ContentLength is long length && length != package.Size))
                throw new InvalidDataException();
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var data = new byte[package.Size];
            await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
            if (await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0 ||
                Convert.ToHexString(SHA256.HashData(data)) != package.ArchiveHash)
                throw new InvalidDataException();
            using var archive = new ZipArchive(new MemoryStream(data, false), ZipArchiveMode.Read);
            var entry = archive.GetEntry(package.Entry);
            if (entry?.Length != package.Length) throw new InvalidDataException();
            using var input = entry.Open();
            var assembly = new byte[package.Length];
            input.ReadExactly(assembly);
            if (Convert.ToHexString(SHA256.HashData(assembly)) != package.Hash) throw new InvalidDataException();
            return assembly;
        }

        // Never publish a partial DLL, overwrite a file that appeared during the
        // download or leave a temporary archive in the portable folder.
        private static void Publish(string path, byte[] assembly)
        {
            string temp = path + "." + Path.GetRandomFileName();
            var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output) output.Write(assembly);
                File.Move(temp, path, overwrite: false);
            }
            catch
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                throw;
            }
        }

        internal async Task<bool> InstallAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                var missing = new List<Package>();
                foreach (var package in packages)
                {
                    string path = Target(package);
                    if (!Exists(path)) { missing.Add(package); continue; }
                    using var file = File.OpenRead(path);
                    if (!Matches(file, package)) return false;
                }
                var staged = new List<(string Path, byte[] Assembly)>();
                foreach (var package in missing)
                    staged.Add((Target(package), await Fetch(package, timeout.Token).ConfigureAwait(false)));
                timeout.Token.ThrowIfCancellationRequested();
                if (staged.Any(item => Exists(item.Path))) return false;
                foreach (var (path, assembly) in staged) Publish(path, assembly);
                return Installed();
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException)
            { return false; }
        }
    }
}
