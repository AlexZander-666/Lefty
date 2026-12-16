using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private sealed class FfmpegTransport(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request.RequestUri!));
        }
    }

    private sealed class FfmpegProgress : IProgress<double>
    {
        internal double Value { get; private set; }
        public void Report(double value)
        {
            if (!double.IsFinite(value) || value < Value || value > 1)
                throw new InvalidOperationException("Invalid encoder progress.");
            Value = value;
        }
    }

    private static async Task CheckFfmpegPackage()
    {
        // Fake transport only. Never touch the real package directory or launch an encoder.
        var folder = Directory.CreateTempSubdirectory("Lefty-ffmpeg-test-");
        try
        {
            string root = folder.FullName;
            int calls = 0;
            using var client = new HttpClient(new FfmpegTransport(uri =>
            {
                calls++;
                return uri.Host switch
                {
                    "www.gyan.dev" => new(HttpStatusCode.Redirect)
                        { Headers = { Location = new Uri("https://github.com.example.invalid/other") } },
                    "github.com" => new(HttpStatusCode.Redirect)
                        { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/fixture") } },
                    "release-assets.githubusercontent.com" => new(HttpStatusCode.OK)
                        { Content = new ByteArrayContent([1, 2, 3]) },
                    _ => throw new InvalidOperationException("Untrusted FFmpeg redirect followed.")
                };
            }));
            var progress = new FfmpegProgress();
            Expect(await FfmpegPackage.InstallInAsync(root, client, progress, CancellationToken.None) == null &&
                calls == 3 && progress.Value < 1 && !folder.EnumerateFileSystemInfos().Any(),
                "encoder mirrors reject unsafe redirects and truncated files without leaving staging files");
            using var cancelled = new CancellationTokenSource();
            using var cancelClient = new HttpClient(new FfmpegTransport(_ =>
            {
                cancelled.Cancel();
                throw new OperationCanceledException(cancelled.Token);
            }));
            try
            {
                await FfmpegPackage.InstallInAsync(root, cancelClient, progress, cancelled.Token);
                Expect(false, "encoder download cancelled");
            }
            catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
            Expect(!folder.EnumerateFileSystemInfos().Any(), "cancellation removes the temporary encoder archive");
            string destination = Directory.CreateDirectory(Path.Combine(root, FfmpegPackage.FolderName)).FullName;
            string existing = Path.Combine(destination, "ffmpeg.exe");
            File.WriteAllText(existing, "preserve");
            Expect(FfmpegPackage.LocalIn(root) == null &&
                await FfmpegPackage.InstallInAsync(root, client, progress, CancellationToken.None) == null &&
                calls == 3 && File.ReadAllText(existing) == "preserve",
                "an unknown encoder is neither trusted nor overwritten");
        }
        finally { folder.Delete(true); }
    }
}
