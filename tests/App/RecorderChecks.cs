using System;
using System.Drawing;
using System.Linq;
using NAudio.Wave;

namespace Luobi;

internal static class RecorderChecks
{
    internal static void Run()
    {
        static void Check(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Recorder isolation or export failure");
        }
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
                Check(args[args.IndexOf("-threads:v") + 1] == Math.Min(Environment.ProcessorCount, 4).ToString());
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
        var left = new BufferedWaveProvider(new WaveFormat(48000, 16, 2));
        var right = new BufferedWaveProvider(left.WaveFormat);
        byte[] data = { 20, 0, 236, 255 };
        left.AddSamples(data, 0, data.Length);
        right.AddSamples(data, 0, data.Length);
        var mixed = new byte[4];
        RegionRecorderAudio.Mix(left, right, mixed, new byte[4]);
        Check(mixed.SequenceEqual(data));
        RegionRecorderAudio.Mix(left, right, mixed, new byte[4]);
        Check(mixed.All(x => x == 0));
        Console.WriteLine("PASS recorder formats, output boundaries and silent audio padding");
    }
}
