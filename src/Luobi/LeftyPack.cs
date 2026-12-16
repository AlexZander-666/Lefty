using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal sealed record LeftyClip(string Id, string Zh, string En, int Fps, string[][] Frames);

// A complete, versioned set of pixel art. No URLs, scripts, fonts or paths
// from this document are ever passed to an external loader.
internal sealed record LeftyPack(int Version, LeftyClip[] Outfits, LeftyClip[] Actions)
{
    internal const string AssetName = "Lefty-looks-v1.json";
    private const int MaxBytes = 512 * 1024, MaxFrames = 256;
    private static readonly object SaveLock = new();

    internal static LeftyPack? Load(string path)
    {
        try { return ReadCache(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or NotSupportedException) { return null; }
    }

    private static LeftyPack? ReadCache(string path)
    {
        try
        {
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length is < 1 or > MaxBytes) return null;
            var data = new byte[(int)file.Length];
            file.ReadExactly(data);
            return Decode(data);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or InvalidDataException)
        {
            return null;
        }
    }

    internal static Task<LeftyPack?> UpdateAsync(string path, CancellationToken token) =>
        Task.Run(() => UpdateAsync(path, token, ReleaseClient.ReadReleaseAsync), token);

    // Tests inject a bounded transfer. Production uses the same repository,
    // endpoint builder, redirect restrictions and cancellation as app updates.
    internal static async Task<LeftyPack?> UpdateAsync(string path, CancellationToken token,
        Func<long?, Stream, long, CancellationToken, Task> receive)
    {
        token.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(path) || Path.GetFileName(path).Contains(':') ||
            !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException(nameof(path));
        const int metadataLimit = 4 * 1024 * 1024;
        using var metadata = new MemoryStream();
        await receive(null, metadata, metadataLimit, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (metadata.Length > metadataLimit) throw new InvalidDataException();
        var asset = FindAsset(metadata.ToArray());
        if (asset == null) return null;
        using var output = new MemoryStream(asset.Value.Size);
        await receive(asset.Value.Id, output, asset.Value.Size, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (output.Length != asset.Value.Size) throw new InvalidDataException();
        var data = output.ToArray();
        if (!Convert.ToHexString(SHA256.HashData(data)).Equals(asset.Value.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var next = Decode(data);
        lock (SaveLock)
        {
            // Check again at commit time: a concurrent, newer request can
            // finish first. Never truncate the working cache in place.
            token.ThrowIfCancellationRequested();
            if (ReadCache(path)?.Version >= next.Version) return null;
            var folder = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = Path.Combine(folder.FullName, Guid.NewGuid().ToString("N") + ".part");
            var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (file)
                {
                    file.Write(data);
                    file.Flush(true);
                }
                token.ThrowIfCancellationRequested();
                File.Move(temp, path, overwrite: true);
            }
            catch { File.Delete(temp); throw; }
        }
        return next;
    }

    private static (long Id, int Size, string Sha256)? FindAsset(byte[] data)
    {
        try
        {
            using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 32 });
            var release = doc.RootElement;
            if (Field(release, "draft").ValueKind != JsonValueKind.False ||
                Field(release, "prerelease").ValueKind != JsonValueKind.False ||
                string.IsNullOrWhiteSpace(Field(release, "tag_name").GetString())) throw new InvalidDataException();
            (long Id, int Size, string Sha256)? result = null;
            foreach (var asset in Field(release, "assets").EnumerateArray())
            {
                if (Field(asset, "name").GetString() != AssetName) continue;
                if (result.HasValue || !Field(asset, "id").TryGetInt64(out long id) || id <= 0 ||
                    !Field(asset, "size").TryGetInt32(out int size) || size is < 1 or > MaxBytes ||
                    Field(asset, "digest").GetString() is not { Length: 71 } digest ||
                    !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(char.IsAsciiHexDigit))
                    throw new InvalidDataException();
                result = (id, size, digest[7..]);
            }
            return result;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new InvalidDataException(); }
    }

    private static JsonElement Field(JsonElement obj, string name)
    {
        JsonElement found = default;
        foreach (var property in obj.EnumerateObject())
        {
            if (!property.NameEquals(name)) continue;
            if (found.ValueKind != JsonValueKind.Undefined) throw new InvalidDataException();
            found = property.Value;
        }
        return found.ValueKind == JsonValueKind.Undefined ? throw new InvalidDataException() : found;
    }

    private static LeftyPack Decode(byte[] data)
    {
        try
        {
            using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 6 });
            var root = doc.RootElement;
            if (root.EnumerateObject().Count() != 3 || !Field(root, "version").TryGetInt32(out int version) ||
                version <= 0) throw new InvalidDataException();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int remaining = MaxFrames;
            var outfits = Clips(Field(root, "outfits"));
            var actions = Clips(Field(root, "actions"));
            if (outfits.Length + actions.Length == 0) throw new InvalidDataException();
            return new(version, outfits, actions);

            LeftyClip[] Clips(JsonElement list)
            {
                if (list.GetArrayLength() > 24) throw new InvalidDataException();
                var clips = new List<LeftyClip>();
                foreach (var item in list.EnumerateArray())
                {
                    if (item.EnumerateObject().Count() != 5 ||
                        Field(item, "id").GetString() is not { Length: > 0 and <= 32 } id ||
                        !char.IsAsciiLetterLower(id[0]) || !id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') ||
                        !ids.Add(id) || !Field(item, "fps").TryGetInt32(out int fps) || fps is < 1 or > 12)
                        throw new InvalidDataException();
                    string zh = Label(Field(item, "zh"), true), en = Label(Field(item, "en"), false);
                    var frames = Field(item, "frames");
                    int count = frames.GetArrayLength();
                    if (count < 1 || count > 4 * fps || (remaining -= count) < 0) throw new InvalidDataException();
                    clips.Add(new(id, zh, en, fps, frames.EnumerateArray().Select(Frame).ToArray()));
                }
                return clips.ToArray();
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new InvalidDataException(); }
    }

    private static string Label(JsonElement element, bool chinese)
    {
        string? value = element.GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > (chinese ? 16 : 32) || value.Trim() != value ||
            !value.Any(char.IsLetterOrDigit) ||
            !value.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' ||
                (chinese && c is >= '\u3400' and <= '\u4dbf' or >= '\u4e00' and <= '\u9fff')))
            throw new InvalidDataException();
        return value;
    }

    private static string[] Frame(JsonElement frame)
    {
        if (frame.GetArrayLength() != 30) throw new InvalidDataException();
        var rows = new string[30];
        int y = 0;
        bool visible = false;
        foreach (var element in frame.EnumerateArray())
        {
            if (element.GetString() is not { Length: 36 } row || !row.All(".#WsmBrg".Contains))
                throw new InvalidDataException();
            visible |= row.Any(c => c != '.');
            rows[y++] = row;
        }
        return visible ? rows : throw new InvalidDataException();
    }
}
