using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal sealed record VoiceOptions(string Directory, string Model, string Language, bool Dual, string? InputId = null)
{
    internal const int MaxSeconds = 300;
    internal static ReadOnlySpan<int> Limits => [30, 60, 120, MaxSeconds];
    public int Seconds { get; init; } = 60;
}
internal sealed record VoiceFile(string Id, string Name, string Url, long Size, string Sha256);
internal enum VoiceDownloadRoute { Automatic, Domestic, International }

internal static class VoiceStore
{
    private static readonly VoiceFile[] Catalog = ReadCatalog();
    internal static readonly VoiceFile[] Models = Catalog.Where(f => f.Name.EndsWith(".gguf", StringComparison.Ordinal)).ToArray();
    internal static readonly VoiceFile Engine = Catalog.Single(f => f.Id == (Avx2.IsSupported && Fma.IsSupported ? "win" : "legacy"));
    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Luobi");
    private static string Preferences => Path.Combine(Root, "voice.json");
    private const string FolderName = "Lefty Voice";
    private const string LegacyFolderName = "Zephyr Voice";
    internal static string DefaultDirectory => ResolveDirectory(Root);

    private static bool IsVoiceFolder(string path)
    {
        string name = Path.GetFileName(path);
        return name.Equals(FolderName, StringComparison.OrdinalIgnoreCase) ||
            name.Equals(LegacyFolderName, StringComparison.OrdinalIgnoreCase);
    }

    internal static string ResolveDirectory(string path)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        if (IsVoiceFolder(path)) return path;
        string current = Path.Combine(path, FolderName);
        string legacy = Path.Combine(path, LegacyFolderName);
        return !Directory.Exists(current) && Directory.Exists(legacy) ? legacy : current;
    }

    private static VoiceFile[] ReadCatalog()
    {
        using var stream = typeof(VoiceStore).Assembly.GetManifestResourceStream("Luobi.voice.json")!;
        return JsonSerializer.Deserialize<VoiceFile[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    internal static VoiceFile Selected(VoiceOptions options, Func<VoiceFile,bool>? installed = null)
    {
        if (!options.Dual) return Models.Single(m => m.Id == options.Model);
        var qwen = Models.Single(m => m.Id == "qwen");
        var nano = Models.Single(m => m.Id == "nano8");
        // Explicit languages are only used by the engine test harness.
        // Automatic mode prefers Qwen and can still use an installed Nano
        // when a dual-model update or repair is incomplete.
        if (options.Language != "auto") return options.Language == "en" ? nano : qwen;
        installed ??= file => Installed(options.Directory, file);
        return !installed(qwen) && installed(nano) ? nano : qwen;
    }

    private static bool Valid(VoiceOptions value) =>
        VoiceOptions.Limits.Contains(value.Seconds) &&
        value.Language is "auto" or "zh" or "en" && Models.Any(m => m.Id == value.Model) &&
        !string.IsNullOrWhiteSpace(value.Directory) && Path.IsPathFullyQualified(value.Directory) &&
        IsVoiceFolder(value.Directory);

    internal static VoiceOptions Migrate(VoiceOptions item)
    {
        item = item with { Language = "auto" };
        if (!VoiceOptions.Limits.Contains(item.Seconds)) item = item with { Seconds = 60 };
        return item.Model is "nano5" or "full" ? item with { Model = "nano8" } : item;
    }

    internal static VoiceOptions Defaults(string directory) => new(directory, "qwen", "auto", false);

    internal static VoiceOptions Load()
    {
        try
        {
            using var file = File.OpenRead(Preferences);
            if (file.Length < 16 * 1024 && JsonSerializer.Deserialize<VoiceOptions>(file) is { } item)
            {
                item = Migrate(item);
                if (Valid(item)) return item;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
        return Defaults(DefaultDirectory);
    }

    internal static void Save(VoiceOptions options)
    {
        options = options with { Language = "auto" };
        if (!Valid(options)) throw new InvalidDataException();
        Directory.CreateDirectory(Root);
        string temp = Preferences + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(options));
            File.Move(temp, Preferences, true);
        }
        finally { File.Delete(temp); }
    }

    internal static bool Ready(VoiceOptions options) => Valid(options) &&
        Installed(options.Directory, Engine) && Installed(options.Directory, Selected(options));

    internal static VoiceFile[] Missing(VoiceOptions options)
    {
        VoiceFile[] selected = options.Dual ? Models : [Selected(options)];
        return selected.Prepend(Engine).Where(file => !Installed(options.Directory, file)).ToArray();
    }

    private static string Part(string directory, VoiceFile file) => Path.Combine(directory, file.Name + ".part");
    private static long Length(string path)
    {
        var item = new FileInfo(path);
        return item.Exists && !item.Attributes.HasFlag(FileAttributes.ReparsePoint) ? item.Length : 0;
    }
    // Only failures on an installed pack count. A damaged import or partial download
    // must not mark the existing pack, and opening settings must not hash the models.
    private static readonly ConcurrentDictionary<string, byte> invalid = new(StringComparer.OrdinalIgnoreCase);
    internal static bool Damaged(string directory, VoiceFile file) =>
        invalid.ContainsKey(Path.GetFullPath(Path.Combine(directory, file.Name)));
    internal static bool Installed(string directory, VoiceFile file) =>
        !Damaged(directory, file) && Length(Path.Combine(directory, file.Name)) == file.Size;
    internal static long Partial(string directory, VoiceFile file) => Math.Min(file.Size, Length(Part(directory, file)));
    internal static void DiscardPartial(string directory, VoiceFile file) => File.Delete(Part(directory, file));
    internal static void Delete(string directory, VoiceFile file)
    {
        DiscardPartial(directory, file);
        string path = Path.Combine(directory, file.Name);
        File.Delete(path);
        invalid.TryRemove(Path.GetFullPath(path), out _);
    }

    // Only archives and weights enter this folder. Recordings never have a file path.
    internal static async Task InstallAsync(string directory, VoiceFile file, string? importPath,
        IProgress<double> progress, CancellationToken token, HttpMessageHandler? transport = null,
        IProgress<string>? source = null, VoiceDownloadRoute route = VoiceDownloadRoute.Automatic)
    {
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, file.Name);
        // Re-check a repaired file selected in its own installation directory.
        // Never stage or replace a second copy while the model is in use.
        if (importPath != null && Path.GetFullPath(importPath).Equals(Path.GetFullPath(target), StringComparison.Ordinal))
        {
            if (File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            using var current = File.OpenRead(target);
            await VerifyInstalledAsync(current, file, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            DiscardPartial(directory, file);
            progress.Report(1);
            return;
        }
        string temp = importPath == null ? Part(directory, file) : target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (importPath == null)
                await DownloadVerifiedAsync(file, temp, progress, token, transport, source, route).ConfigureAwait(false);
            else
            {
                await using var input = new FileStream(importPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                    1, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (input.Length != file.Size) throw new InvalidDataException();
                await using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, true);
                await TransferAsync(input, output, file.Size, progress, token).ConfigureAwait(false);
                await VerifyAsync(output, file, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, target, true);
            invalid.TryRemove(Path.GetFullPath(target), out _);
            if (importPath != null) DiscardPartial(directory, file);
            progress.Report(1);
        }
        catch (InvalidDataException) { File.Delete(temp); throw; }
        finally { if (importPath != null) File.Delete(temp); }
    }

    internal static async Task VerifyInstalledAsync(FileStream input, VoiceFile file, CancellationToken token)
    {
        try { await VerifyAsync(input, file, token).ConfigureAwait(false); }
        catch (InvalidDataException)
        {
            invalid[input.Name] = 0;
            throw;
        }
        invalid.TryRemove(input.Name, out _);
    }

    // Keep the full SHA-256 pass on one worker rather than dispatching an
    // async read for each small hash block.
    internal static Task VerifyAsync(FileStream input, VoiceFile file, CancellationToken token) => Task.Run(() =>
    {
        if (input.Length != file.Size) throw new InvalidDataException();
        input.Position = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int count = input.Read(buffer);
                if (count == 0) break;
                hash.AppendData(buffer, 0, count);
            }
            if (input.Position != file.Size ||
                !Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            input.Position = 0;
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }, token);

    private static async Task TransferAsync(Stream input, FileStream output, long size, IProgress<double> progress,
        CancellationToken token)
    {
        long reported = output.Position;
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Larger sequential transfers for offline GGUF files. Retain small network reads.
        var buffer = ArrayPool<byte>.Shared.Rent(input is FileStream ? 256 * 1024 : 64 * 1024);
        try
        {
            while (true)
            {
                stall.CancelAfter(TimeSpan.FromSeconds(45));
                int count;
                try { count = await input.ReadAsync(buffer, stall.Token).ConfigureAwait(false); }
                catch (IOException e) when (input is not FileStream)
                {
                    // Network reads may fail after the HTTP headers have arrived.
                    // Keep local read/write failures out of the retry path.
                    throw new HttpRequestException("Voice transfer interrupted.", e);
                }
                if (count == 0) return;
                if (output.Position + count > size) throw new InvalidDataException();
                await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                if (output.Position - reported >= Math.Min(size / 200, 1024 * 1024))
                {
                    reported = output.Position;
                    progress.Report((double)reported / size);
                }
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    private static string? Mirror(VoiceFile file)
    {
        const string origin = "https://huggingface.co/";
        if (file.Url.StartsWith(origin, StringComparison.Ordinal) && Models.Any(m => m.Url == file.Url))
            return "https://hf-mirror.com/" + file.Url[origin.Length..];
        return file.Url == Engine.Url ? "https://gh-proxy.com/" + file.Url : null;
    }

    private static async Task DownloadVerifiedAsync(VoiceFile file, string temp, IProgress<double> progress,
        CancellationToken token, HttpMessageHandler? transport, IProgress<string>? source, VoiceDownloadRoute route)
    {
        var mirrorUrl = Mirror(file);
        if (route != VoiceDownloadRoute.Automatic && (mirrorUrl == null ||
            route is not (VoiceDownloadRoute.Domestic or VoiceDownloadRoute.International)))
            throw new InvalidOperationException("Unknown voice package or source.");
        if (File.Exists(temp) && File.GetAttributes(temp).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        await using var output = new FileStream(temp, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 65536, true);
        if (output.Length > file.Size) output.SetLength(0);
        async Task Fetch(string url, bool mirror)
        {
            token.ThrowIfCancellationRequested();
            output.Position = output.Length;
            source?.Report(new Uri(url).Host);
            progress.Report((double)output.Position / file.Size);
            using var client = transport == null ? new HttpClient(new HttpClientHandler { UseCookies = false })
                : new HttpClient(transport, disposeHandler: false);
            client.Timeout = TimeSpan.FromSeconds(mirror ? 18 : 45);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Lefty/" + typeof(VoiceStore).Assembly.GetName().Version!.ToString(3));
            await DownloadAsync(client, file with { Url = url }, output, progress, token, mirror).ConfigureAwait(false);
            await VerifyAsync(output, file, token).ConfigureAwait(false);
        }

        // Manual choices are exclusive. Only the automatic path may change
        // origins on transport failures, rejected ranges or bad digests.
        if (route == VoiceDownloadRoute.Domestic)
        {
            await Fetch(mirrorUrl!, true).ConfigureAwait(false);
            return;
        }
        if (route == VoiceDownloadRoute.Automatic && mirrorUrl != null)
        {
            long previous = output.Length;
            try { await Fetch(mirrorUrl, true).ConfigureAwait(false); return; }
            catch (InvalidDataException)
            {
                // A rejected range header did not touch our earlier progress.
                // A completed file with a bad digest must start from zero.
                if (output.Length != previous || output.Length == file.Size) output.SetLength(0);
            }
            catch (Exception ex) when (ex is HttpRequestException or HttpIOException or OperationCanceledException)
            {
                // Keep partial bytes on transport errors. Never fall back after a user pause.
                token.ThrowIfCancellationRequested();
            }
        }
        await Fetch(file.Url, false).ConfigureAwait(false);
    }

    private static async Task DownloadAsync(HttpClient client, VoiceFile file, FileStream output,
        IProgress<double> progress, CancellationToken token, bool mirror)
    {
        int failures = 0;
        while (output.Position < file.Size)
        {
            token.ThrowIfCancellationRequested();
            long start = output.Position;
            try
            {
                bool segmented = file.Name.EndsWith(".gguf", StringComparison.Ordinal);
                // A new signed redirect per range avoids reusing an expired CDN URL.
                string url = segmented ? file.Url + "?download=true&part=" + start : file.Url;
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (segmented) request.Headers.Range = new RangeHeaderValue(start, Math.Min(start + 32 * 1024 * 1024 - 1, file.Size - 1));
                else if (start > 0) request.Headers.Range = new RangeHeaderValue(start, null);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    var range = response.Content.Headers.ContentRange;
                    if (range?.Unit != "bytes" || range.From != start || range.Length != file.Size ||
                        range.To == null || range.To >= file.Size ||
                        response.Content.Headers.ContentLength is long count && count != range.To - start + 1)
                        throw new InvalidDataException();
                }
                else if (response.StatusCode == HttpStatusCode.OK)
                {
                    if (response.Content.Headers.ContentLength is long count && count != file.Size)
                        throw new InvalidDataException();
                    output.SetLength(0);
                    output.Position = 0;
                }
                else throw new InvalidDataException();
                await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                await TransferAsync(stream, output, file.Size, progress, token).ConfigureAwait(false);
                if (output.Position <= start) throw new HttpRequestException();
                failures = 0;
            }
            catch (Exception ex) when (ex is HttpRequestException or HttpIOException or OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
                if (mirror || ++failures > 3) throw;
                await Task.Delay(500 * failures, token).ConfigureAwait(false);
            }
        }
    }

    internal static Task<string> TranscribeAsync(VoiceOptions options, byte[] wav, CancellationToken token) =>
        Task.Run(() => VoiceEngine.RecognizeAsync(options, wav, token), token);
}
