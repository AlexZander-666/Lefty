using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

internal sealed record ReleaseAsset(string Version, string Name, long Size, long Id, string Digest);

internal static class ReleaseClient
{
    private const string Repository = "AlexZander-666/Lefty";
    internal const string Page = "https://github.com/" + Repository + "/releases/latest";
    private static readonly Version Current = typeof(ReleaseClient).Assembly.GetName().Version!;
    internal static string CurrentVersion => Current.ToString(Current.Build > 0 ? 3 : 2);

    private sealed record Release(string? TagName, bool? Draft, bool? Prerelease, Item?[]? Assets);
    private sealed record Item(string? Name, long Size, long Id, string? Digest);
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    internal static Task<ReleaseAsset?> CheckAsync(bool lite, CancellationToken token) => Task.Run(async () =>
    {
        using var json = new MemoryStream();
        await RequestAsync(null, json, 4 * 1024 * 1024, null, token);
        return Parse(json.ToArray(), Current, lite);
    }, token);

    internal static ReleaseAsset? Parse(byte[] json, Version current, bool lite)
    {
        Release? release;
        try { release = JsonSerializer.Deserialize<Release>(json, Options); }
        catch (JsonException) { throw new InvalidDataException(); }
        if (release is not { Draft: false, Prerelease: false, TagName: string tag })
            throw new InvalidDataException();
        string number = tag.StartsWith('v') ? tag[1..] : tag;
        if (!Version.TryParse(number, out var version) || version.Revision >= 0 || version.ToString() != number)
            throw new InvalidDataException();
        static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
        if (Normalize(version) <= Normalize(current))
            return null;

        string name = $"Lefty-v{number}-win-x64{(lite ? "-lite" : "")}.zip";
        var matches = release.Assets?.Where(a => a?.Name == name).ToArray();
        if (matches is not [{ Id: > 0, Size: > 0 and <= 1_073_741_824, Digest: { Length: 71 } digest } item] ||
            !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(char.IsAsciiHexDigit))
            throw new InvalidDataException();
        return new ReleaseAsset(number, name, item.Size, item.Id, digest[7..]);
    }

    internal static Task DownloadAsync(ReleaseAsset asset, string destination, IProgress<double> progress,
        CancellationToken token) => Task.Run(async () =>
    {
        await SaveAsync(asset, destination, (file, cancel) =>
            RequestAsync(asset.Id, file, asset.Size, progress, cancel), token);
        progress.Report(1);
    }, token);

    internal static async Task SaveAsync(ReleaseAsset asset, string destination,
        Func<Stream, CancellationToken, Task> receive, CancellationToken token)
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
                MarkInternetDownload(file);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, destination);
        }
        catch { File.Delete(temp); throw; }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool GetVolumeInformationByHandleW(SafeFileHandle file, nint label, uint labelSize,
        nint serial, nint maxLength, out uint flags, nint fileSystem, uint fileSystemSize);

    private static void MarkInternetDownload(FileStream file)
    {
        if (!OperatingSystem.IsWindows()) return;
        const uint namedStreams = 0x00040000;
        // Check the actual volume, including mount points. FAT/exFAT cannot store a zone stream.
        if (GetVolumeInformationByHandleW(file.SafeFileHandle, 0, 0, 0, 0, out uint flags, 0, 0)
            && (flags & namedStreams) == 0) return;
        File.WriteAllText(file.Name + ":Zone.Identifier", $"[ZoneTransfer]\r\nZoneId=3\r\nHostUrl={Page}\r\n");
    }

    private static async Task RequestAsync(long? id, Stream output, long limit, IProgress<double>? progress,
        CancellationToken token)
    {
        // Never search the current directory or pass credentials through the application.
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI");
        string exe = Path.Combine(directory, "gh.exe");
        if (!Path.IsPathFullyQualified(exe) || !File.Exists(exe)) throw new FileNotFoundException();
        string resource = id.HasValue ? $"assets/{id}" : "latest";
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            ArgumentList = { "api", "--hostname", "github.com", $"repos/{Repository}/releases/{resource}" }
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
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(id.HasValue ? TimeSpan.FromMinutes(15) : TimeSpan.FromSeconds(30));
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
        using var stop = timeout.Token.Register(Stop);
        try
        {
            process.StandardInput.Close();
            var discard = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
            byte[] buffer = new byte[65536];
            long reported = 0;
            while (true)
            {
                int count = await process.StandardOutput.BaseStream.ReadAsync(buffer, timeout.Token);
                if (count == 0) break;
                if (output.Position + count > limit) throw new InvalidDataException();
                await output.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
                if (output.Position - reported >= Math.Max(buffer.Length, limit / 200))
                {
                    reported = output.Position;
                    progress?.Report(0.99 * reported / limit);
                }
            }
            await discard;
            await process.WaitForExitAsync(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new HttpRequestException();
        }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }
        finally { Stop(); }
    }
}
