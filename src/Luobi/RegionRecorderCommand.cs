using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

internal sealed partial class RegionRecorder
{
    private static bool LocalPath(string path) => Path.IsPathFullyQualified(path) &&
        path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        !path.AsSpan(2).Contains(':') && new DriveInfo(path[..3]).DriveType is DriveType.Fixed or DriveType.Removable;

    internal static bool ValidOutput(string path, string format) =>
        LocalPath(path) && Path.GetExtension(path).Equals("." + format, StringComparison.OrdinalIgnoreCase)
        && !File.Exists(path) && !Directory.Exists(path);

    private static ProcessStartInfo CreateInfo(string executable)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(executable) ?? ""
        };
        info.Environment.Remove("FFREPORT");
        return info;
    }

    internal static async Task<(bool Ready, string? Encoder)> PrepareEncodingAsync(string extension, bool audio,
        Func<string?> installed, Func<CancellationToken, Task<string?>> find,
        Func<CancellationToken, Task<string?>> ensureEncoder, Func<CancellationToken, Task<bool>> ensureAudio,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (extension == "mp4" && !audio) return (true, null);
        string? encoder = installed() ?? await find(token);
        token.ThrowIfCancellationRequested();
        encoder ??= await ensureEncoder(token);
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(encoder)) return (false, null);
        if (audio && !await ensureAudio(token)) return (false, null);
        token.ThrowIfCancellationRequested();
        return (true, encoder);
    }

    // Portable installs may coexist with a minimal FFmpeg which lacks devices.
    // Do not search the working directory, the recording folder or network paths.
    internal static async Task<string?> FindAsync(CancellationToken token)
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var path = Path.Combine(dir.Trim('"'), "ffmpeg.exe");
                if (!LocalPath(path) || !File.Exists(path)) continue;
                var info = CreateInfo(path);
                info.ArgumentList.Add("-hide_banner");
                info.ArgumentList.Add("-devices");
                using var probe = Process.Start(info);
                if (probe == null) continue;
                try
                {
                    var stdout = probe.StandardOutput.ReadToEndAsync(token);
                    var stderr = probe.StandardError.ReadToEndAsync(token);
                    await probe.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
                    if (probe.ExitCode == 0 && ((await stdout) + (await stderr)).Contains("gdigrab")) return path;
                }
                finally { Kill(probe); }
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
                or TimeoutException or System.ComponentModel.Win32Exception) { }
        }
        return null;
    }

    internal static ProcessStartInfo Command(string executable, Rectangle area, string path, string format, string? audio) =>
        BuildCommand(executable, area, path, format, audio, reserved: false);

    private static ProcessStartInfo StagedCommand(string executable, Rectangle area, FileStream reservation,
        string format, string? audio) =>
        BuildCommand(executable, area, reservation.Name, format, audio, reserved: true);

    private static ProcessStartInfo BuildCommand(string executable, Rectangle area, string path, string format,
        string? audio, bool reserved)
    {
        var info = CreateInfo(executable);
        void Add(params string[] args) { foreach (string arg in args) info.ArgumentList.Add(arg); }
        bool video = format == "mp4";
        // FFmpeg otherwise sizes both the filter pool and x264 slice workers
        // from all logical CPUs, even for a small selection.
        bool large = (long)area.Width * area.Height > 1920 * 1080;
        static string Workers(int limit) => Math.Min(Environment.ProcessorCount, limit).ToString(CultureInfo.InvariantCulture);
        // Only a locked staging file created by this session may already exist.
        Add("-hide_banner", "-loglevel", "error", "-nostats", reserved ? "-y" : "-n", "-abort_on", "empty_output_stream",
            "-filter_threads", Workers(large ? 4 : 2),
            "-progress", "pipe:1", "-f", "gdigrab",
            "-framerate", video ? "24" : "12", "-offset_x", area.X.ToString(CultureInfo.InvariantCulture),
            "-offset_y", area.Y.ToString(CultureInfo.InvariantCulture),
            "-video_size", FormattableString.Invariant($"{area.Width}x{area.Height}"), "-i", "desktop");
        if (video && audio != null)
        {
            Add("-f", "s16le", "-ar", "48000", "-ac", "2", "-probesize", "32", "-analyzeduration", "1",
                "-i", @"\\.\pipe\" + audio, "-c:a", "aac", "-b:a", "160k");
        }
        else Add("-an");
        Add("-t", video ? "600" : "30");
        switch (format)
        {
            case "mp4":
                string filter = "pad=ceil(iw/2)*2:ceil(ih/2)*2";
                if (((area.Width | area.Height) & 1) != 0)
                    filter = $"format=gbrp,{filter},fillborders=right={area.Width & 1}:bottom={area.Height & 1}:mode=smear";
                Add("-vf", filter, "-c:v", "libx264", "-preset", "veryfast",
                    "-threads:v", Workers(large ? 8 : 4), "-tune", "zerolatency", "-crf", "20",
                    "-pix_fmt", "yuv420p", "-g", "48");
                break;
            case "gif":
                Add("-vf", "split[a][b];[a]palettegen=stats_mode=single[p];[b][p]paletteuse=new=1:dither=bayer",
                    "-c:v", "gif", "-loop", "0");
                break;
            case "apng": Add("-c:v", "apng", "-plays", "0"); break;
            case "webp": Add("-c:v", "libwebp_anim", "-quality", "82", "-loop", "0"); break;
            default: throw new ArgumentException(nameof(format));
        }
        Add("-f", format, path);
        return info;
    }

    // FFmpeg may leave a partial movie after an error (or no frames).
    // Reserve a private sibling before launch and deny deletion/renaming
    // until the child has exited. Never ask FFmpeg to open the final path.
    internal static async Task<bool> EncodeStagedAsync(string path, Func<FileStream, Task<bool>> encode, Func<bool> discard)
    {
        string folder = Path.GetDirectoryName(path)!;
        string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + Path.GetExtension(path));
        var reservation = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite);
        bool published = false;
        try
        {
            using (reservation)
            {
                if (!await encode(reservation).ConfigureAwait(false) || reservation.Length == 0 ||
                    !LocalRecordingFolder(folder).Equals(folder, StringComparison.OrdinalIgnoreCase) || discard()) return false;
            }
            try { File.Move(temporary, path); }
            catch (IOException) when (File.Exists(path) || Directory.Exists(path)) { return false; }
            published = true;
            return true;
        }
        finally
        {
            if (!published) File.Delete(temporary);
        }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    // The Windows x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION layout. Closing
    // the host process must stop recording even if WPF cannot run its cleanup.
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct JobLimits
    {
        [FieldOffset(16)] internal uint LimitFlags;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW")]
    private static extern SafeFileHandle CreateJobObject(nint attributes, nint name);
    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref JobLimits limits, int size);
    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    private static async Task<bool> HasErrorAsync(Stream stream)
    {
        // Some builds exit with status 0 when -n refuses an existing file.
        // Count error-level output without retaining any path or message.
        var read = await stream.ReadAsync(new byte[1]).ConfigureAwait(false);
        if (read == 0) return false;
        await stream.CopyToAsync(Stream.Null, 4096).ConfigureAwait(false);
        return true;
    }

    private static async Task<bool> HasFramesAsync(StreamReader progress, bool animatedWebP)
    {
        bool frames = false;
        while (await progress.ReadLineAsync().ConfigureAwait(false) is { } line)
            if (line.StartsWith("frame=", StringComparison.Ordinal) && int.TryParse(line.AsSpan(6), out int count))
                // libwebp_anim emits all frames in one output packet.
                frames |= count >= (animatedWebP ? 1 : 2);
        return frames;
    }

    // Keep the audio pipe alive while FFmpeg consumes its final buffered frames.
    // Closing stdin alone does not stop a live screen input on Windows.
    private static async Task<bool> EncodeAsync(ProcessStartInfo info, Func<int, CancellationToken, Task>? feedAudio,
        CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var job = CreateJobObject(0, 0);
        var limits = new JobLimits { LimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (job.IsInvalid || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<JobLimits>())) return false;
        using var encoder = Process.Start(info) ?? throw new IOException();
        using var lifetime = new CancellationTokenSource();
        Task? pump = null;
        try
        {
            if (!AssignProcessToJobObject(job, encoder.SafeHandle)) return false;
            pump = feedAudio?.Invoke(encoder.Id, lifetime.Token);
            var errors = HasErrorAsync(encoder.StandardError.BaseStream);
            var output = HasFramesAsync(encoder.StandardOutput, info.ArgumentList.Contains("libwebp_anim"));
            var exit = encoder.WaitForExitAsync();
            var requested = Task.Delay(Timeout.Infinite, stop);
            var completed = await Task.WhenAny(exit, requested, pump ?? exit).ConfigureAwait(false);
            if (completed == requested && !encoder.HasExited)
            {
                try { await encoder.StandardInput.WriteLineAsync("q").ConfigureAwait(false); }
                catch (IOException) { }
            }
            if (completed == pump && !encoder.HasExited && !exit.Wait(300)) return false;
            await Task.WhenAll(exit, errors, output).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            return encoder.ExitCode == 0 && !await errors.ConfigureAwait(false) && await output.ConfigureAwait(false);
        }
        finally
        {
            Kill(encoder);
            lifetime.Cancel();
            if (!encoder.HasExited) await encoder.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            if (pump != null)
            {
                try { await pump.ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or OperationCanceledException) { }
            }
        }
    }
}
