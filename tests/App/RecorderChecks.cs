using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using NAudio.Wave;
using RecordingKey = Luobi.RegionRecorder.RecordingKey;

namespace Luobi;

internal static class RecorderChecks
{
    private static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Recorder isolation or export failure");
    }

    internal static void Run()
    {
        CheckDependencies();
        CheckRecordingControls();
        Check(RegionRecorder.NativeStopDelay(TimeSpan.Zero, false) == TimeSpan.FromMinutes(10) &&
            RegionRecorder.NativeStopDelay(TimeSpan.FromMinutes(9), true) == Timeout.InfiniteTimeSpan &&
            RegionRecorder.NativeStopDelay(TimeSpan.FromMinutes(9), false) == TimeSpan.FromMinutes(1) &&
            RegionRecorder.NativeStopDelay(TimeSpan.FromMinutes(10), true) == TimeSpan.Zero &&
            RegionRecorder.NativeStopDelay(TimeSpan.FromMinutes(11), false) == TimeSpan.Zero);
        var area = new Rectangle(-101, 2, 101, 103);
        foreach (var ext in new[] { "mp4", "gif", "apng", "webp" })
        {
            string path = @"D:\test data\test & cut." + ext;
            string? pipe = ext == "mp4" ? "test" : null;
            var info = RegionRecorder.Command("ffmpeg.exe", area, path, ext, pipe);
            var args = info.ArgumentList;
            Check(!info.UseShellExecute && info.CreateNoWindow && args[^1] == path &&
                args.Contains("-n") && args.Contains("101x103") && args.Contains("-101") &&
                !info.Environment.ContainsKey("FFREPORT") && !args.Contains("-y"));
            Check(args.Contains("aac") == (pipe != null) && args.Contains("-an") == (pipe == null));
            Check(args.Contains("zerolatency") == (ext == "mp4"));
            Check(args.Contains("-filter_threads") && args[args.IndexOf("-filter_threads") + 1] ==
                Math.Min(Environment.ProcessorCount, 2).ToString());
            Check(args.Contains("-threads:v") == (ext == "mp4"));
            if (ext == "mp4")
            {
                Check(args[args.IndexOf("-threads:v") + 1] == Math.Min(Environment.ProcessorCount, 4).ToString());
                Check(args[args.IndexOf("-vf") + 1].Contains("fillborders=right=1:bottom=1"));
            }
        }
        var large = RegionRecorder.Command("ffmpeg.exe", new Rectangle(0, 0, 3840, 2160),
            @"D:\test.mp4", "mp4", null).ArgumentList;
        Check(large[large.IndexOf("-filter_threads") + 1] == Math.Min(Environment.ProcessorCount, 4).ToString());
        Check(large[large.IndexOf("-threads:v") + 1] == Math.Min(Environment.ProcessorCount, 8).ToString());
        Check(large.Contains("-an") && large.Contains("3840x2160") && large.Contains("24"));
        Check(!RegionRecorder.ValidOutput(@"\\network\share\clip.mp4", "mp4"));
        Check(!RegionRecorder.ValidOutput(@"C:\file.txt:clip.mp4", "mp4"));
        Check(!RegionRecorder.ValidOutput(@"C:\clip.webm", "mp4"));
        Check(!RegionRecorder.ValidOutput(@"file:clip.mp4", "mp4"));
        var videos = System.IO.Directory.CreateTempSubdirectory("Lefty-videos-");
        try
        {
            string leaf = new string('a', Math.Max(1, 140 - videos.FullName.Length));
            string nested = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(videos.FullName, leaf)).FullName;
            Check(RegionRecorder.LocalRecordingFolder(nested) ==
                System.IO.Path.Combine(RegionRecorder.LocalRecordingFolder(videos.FullName), leaf));
            var now = DateTime.Now;
            string first = RegionRecorder.NewRecordingPath(videos.FullName, "mp4", now);
            System.IO.File.WriteAllText(first, "fixture");
            string second = RegionRecorder.NewRecordingPath(videos.FullName, "mp4", now);
            Check(first != second && System.IO.Path.GetDirectoryName(first) == System.IO.Path.Combine(RegionRecorder.LocalRecordingFolder(videos.FullName), "Lefty") &&
                second.EndsWith(".mp4") && System.IO.File.ReadAllText(first) == "fixture");
            CheckStagedRecording(second);
        }
        finally { videos.Delete(true); }
        if (FeaturePackages.Installed(Feature.Record)) CheckMix();
        Console.WriteLine("PASS recorder formats and output boundaries");
    }

    private static void CheckRecordingControls()
    {
        foreach (var format in new[] { "MP4", "GIF", "APNG", "WebP" })
        {
            Check(RegionRecorder.PlanFor(true, format, true, true) == ("mp4", false, false, 0));
            Check(RegionRecorder.PlanFor(false, format, true, true) ==
                (format.ToLowerInvariant(), format == "MP4", format == "MP4", 3));
        }
        Check(RegionRecorder.PlanFor(false, "MP4", true, false) == ("mp4", true, false, 3) &&
            RegionRecorder.PlanFor(false, "MP4", false, true) == ("mp4", false, true, 3));
        Check(RegionRecorder.IgnoreEnter(true, false, TimeSpan.FromSeconds(10)) &&
            RegionRecorder.IgnoreEnter(false, true, TimeSpan.FromSeconds(2)) &&
            RegionRecorder.IgnoreEnter(false, false, TimeSpan.FromMilliseconds(499)) &&
            !RegionRecorder.IgnoreEnter(false, false, TimeSpan.FromMilliseconds(500)));
        Console.WriteLine("PASS direct Enter uses silent MP4 without a countdown, options retain explicit audio and Enter guard");
        Check(RegionRecorder.CommandFor(Key.Space, false, true, false) == RecordingKey.TogglePause);
        Check(RegionRecorder.CommandFor(Key.Space, true, true, false) == RecordingKey.Ignore);
        Check(RegionRecorder.CommandFor(Key.Space, false, false, false) == RecordingKey.Ignore);
        foreach (var key in new[] { Key.Enter, Key.Escape })
        {
            Check(RegionRecorder.CommandFor(key, false, true, false) == RecordingKey.Save);
            Check(RegionRecorder.CommandFor(key, true, true, false) == RecordingKey.Ignore);
            Check(RegionRecorder.CommandFor(key, false, true, true) == RecordingKey.KeepRecording);
        }
        var published = new RegionRecorder.RecordingDecision();
        Check(!published.ShouldDiscard() && !published.TryDiscard() && !published.Discarded);
        var discarded = new RegionRecorder.RecordingDecision();
        Check(discarded.TryDiscard() && discarded.ShouldDiscard() && discarded.Discarded);
        Console.WriteLine("PASS recorder controls, repeat suppression and final output decision");
    }

    private static void CheckStagedRecording(string path)
    {
        string staged = "";
        bool Run(bool success, bool conflict, RegionRecorder.RecordingDecision? decision = null) =>
            RegionRecorder.EncodeStagedAsync(path, reservation =>
            {
                string temporary = staged = reservation.Name;
                Check(File.Exists(temporary) && !File.Exists(path) && temporary != path);
                try { File.Delete(temporary); throw new InvalidOperationException("Unlocked encoder destination"); }
                catch (IOException) { }
                using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    stream.WriteByte(42);
                if (conflict) File.WriteAllText(path, "keep");
                return Task.FromResult(success);
            }, () => decision?.ShouldDiscard() == true).GetAwaiter().GetResult();

        Check(!Run(false, false) && !File.Exists(staged) && !File.Exists(path));
        var decision = new RegionRecorder.RecordingDecision();
        Check(decision.TryDiscard());
        Check(!Run(true, false, decision) && !File.Exists(staged) && !File.Exists(path));
        Check(!Run(true, true, decision) && !File.Exists(staged) && File.ReadAllText(path) == "keep");
        File.Delete(path);
        Check(!Run(true, true) && !File.Exists(staged) && File.ReadAllText(path) == "keep");
        File.Delete(path);
        Check(Run(true, false) && !File.Exists(staged) && File.ReadAllBytes(path).SequenceEqual(new byte[] { 42 }));
        Console.WriteLine("PASS recorder publishes completed files only, discards failed stages and preserves collisions");
    }

    internal static void CheckDependencies()
    {
        // All lookups and prompts are local fakes. No executable, device or download is used.
        void Verify(string ext, bool audio, string? local, string? path, string? download, bool allowAudio,
            string expected, bool ready, string? encoder)
        {
            string calls = "";
            var plan = RegionRecorder.PrepareEncodingAsync(ext, audio,
                () => { calls += "L"; return local; },
                _ => { calls += "P"; return Task.FromResult(path); },
                _ => { calls += "D"; return Task.FromResult(download); },
                _ => { calls += "A"; return Task.FromResult(allowAudio); },
                CancellationToken.None).GetAwaiter().GetResult();
            if (plan.Ready != ready || plan.Encoder != encoder || calls != expected)
                throw new InvalidOperationException($"Unexpected recording dependencies for {ext} ({calls}).");
        }

        Verify("mp4", false, null, null, null, false, "", true, null);
        Verify("gif", false, "local", null, null, false, "L", true, "local");
        Verify("apng", false, null, "path", null, false, "LP", true, "path");
        Verify("webp", false, null, null, "installed", false, "LPD", true, "installed");
        Verify("mp4", true, null, null, null, true, "LPD", false, null);
        Verify("mp4", true, "local", null, null, false, "LA", false, null);
        Verify("mp4", true, null, null, "installed", true, "LPDA", true, "installed");
        using var cancel = new CancellationTokenSource();
        try
        {
            RegionRecorder.PrepareEncodingAsync("mp4", true, () => null, _ =>
            {
                cancel.Cancel();
                return Task.FromResult<string?>(null);
            }, _ => throw new InvalidOperationException("Cancelled encoder prompt"),
                _ => throw new InvalidOperationException("Cancelled audio prompt"), cancel.Token).GetAwaiter().GetResult();
            throw new InvalidOperationException("Recorder ignored cancellation.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        Console.WriteLine("PASS native, optional encoder and audio dependency selection");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckMix()
    {
        var left = new BufferedWaveProvider(new WaveFormat(48000, 16, 2));
        var right = new BufferedWaveProvider(left.WaveFormat);
        byte[] data = { 20, 0, 236, 255 };
        using var stop = new CancellationTokenSource();
        RegionRecorderAudio.Enqueue(left, data, data.Length, stop.Token);
        RegionRecorderAudio.Enqueue(right, data, data.Length, stop.Token);
        stop.Cancel();
        // Late WASAPI callbacks must not extend recording while the encoder drains.
        RegionRecorderAudio.Enqueue(left, data, data.Length, stop.Token);
        RegionRecorderAudio.Enqueue(right, data, data.Length, stop.Token);
        var mixed = new byte[4];
        RegionRecorderAudio.Mix(left, right, mixed, new byte[4]);
        Check(mixed.SequenceEqual(data));
        RegionRecorderAudio.Mix(left, right, mixed, new byte[4]);
        Check(mixed.All(x => x == 0));
        Console.WriteLine("PASS recorder drains existing audio, rejects post-stop input and pads with silence");
    }
}
