using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private sealed class BrokenVoiceStream(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Position == 0 ? base.ReadAsync(buffer[..32], cancellationToken) :
                ValueTask.FromException<int>(new IOException("connection lost"));
    }

    private sealed class VoiceDownloadFixture(byte[] content, Func<Uri, byte[]>? respond = null, bool interrupt = false) : HttpMessageHandler
    {
        internal List<(Uri Source, long Start)> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int start = (int)(request.Headers.Range?.Ranges.Single().From ?? 0);
            var source = request.RequestUri!;
            Requests.Add((source, start));
            byte[] bytes = respond?.Invoke(source) ?? content;
            HttpContent data = interrupt && Requests.Count == 1 ? new StreamContent(new BrokenVoiceStream(bytes)) :
                new ByteArrayContent(bytes, start, bytes.Length - start);
            data.Headers.ContentRange = new(start, bytes.Length - 1, bytes.Length);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = data });
        }
    }

    private static async Task VoiceStoreChecks()
    {
        var root = Directory.CreateTempSubdirectory("Lefty-voice-test-");
        try
        {
            var directory = Path.Combine(root.FullName, "Lefty Voice");
            var legacy = Path.Combine(root.FullName, "Zephyr Voice");
            Expect(VoiceStore.ResolveDirectory(root.FullName) == directory &&
                VoiceStore.ResolveDirectory(directory) == directory, "new voice folders use Lefty once");
            Directory.CreateDirectory(legacy);
            Expect(VoiceStore.ResolveDirectory(root.FullName) == legacy &&
                VoiceStore.ResolveDirectory(legacy) == legacy, "reuse existing voice packs after rename");
            Directory.CreateDirectory(directory);
            Expect(VoiceStore.ResolveDirectory(root.FullName) == directory &&
                VoiceStore.ResolveDirectory(legacy) == legacy, "prefer Lefty unless legacy folder selected explicitly");
            Directory.Delete(directory);
            var options = new VoiceOptions(directory, "nano8", "auto", false);
            foreach (string retired in new[] { "nano5", "full" })
                Expect(VoiceStore.Migrate(options with { Model = retired }) == options, "retain legacy voice settings");
            foreach (string language in new[] { "en", "zh", "auto" })
            foreach (bool dual in new[] { false, true })
            {
                var saved = options with { Language = language, Dual = dual, InputId = "fixture", Seconds = 120 };
                var automatic = VoiceStore.Migrate(saved);
                Expect(automatic == (saved with { Language = "auto" }) &&
                    VoiceStore.Selected(automatic, _ => true).Id == (dual ? "qwen" : "nano8"),
                    "saved dictation language becomes automatic without losing model, mode, microphone or limit");
                Expect(VoiceStore.Selected(automatic, model => model.Id == "nano8").Id == "nano8" &&
                    VoiceStore.Selected(automatic, model => model.Id == "qwen").Id == (dual ? "qwen" : "nano8"),
                    "automatic dual mode uses the available model and single mode never switches models");
            }
            Expect(!VoiceStore.Ready(options) && !Directory.Exists(directory), "no implicit voice download");
            var defaults = VoiceStore.Defaults(directory);
            Expect(VoiceStore.Missing(defaults).Select(f => f.Id).SequenceEqual([VoiceStore.Engine.Id, "qwen"]) &&
                VoiceStore.Missing(options).Select(f => f.Id).SequenceEqual([VoiceStore.Engine.Id, "nano8"]) &&
                !Directory.Exists(directory), "one download includes the engine and only the active model");
            Expect(VoiceStore.Models.Select(m => m.Id).SequenceEqual(new[] { "qwen", "nano8" }) &&
                VoiceStore.Models.Append(VoiceStore.Engine).All(m => m.Url.StartsWith("https://", StringComparison.Ordinal)
                    && Convert.FromHexString(m.Sha256).Length == 32 && m.Size > 0), "pinned voice catalog");
            Expect(VoiceStore.Selected(options).Id == "nano8" &&
                VoiceStore.Selected(options with { Dual = true }).Id == "qwen" &&
                VoiceStore.Selected(options with { Language = "zh", Dual = true }).Id == "qwen" &&
                VoiceStore.Selected(options with { Language = "en", Dual = true }).Id == "nano8", "explicit language routing");
            string source = Path.Combine(root.FullName, "fixture.bin");
            byte[] bytes = new byte[2 * 64 * 1024 + 17];
            bytes[0] = 1;
            bytes[^1] = 2;
            var file = new VoiceFile("test", "test.gguf", "https://example.invalid", bytes.Length,
                Convert.ToHexString(SHA256.HashData(bytes)));
            var progress = new Progress<double>();
            File.WriteAllBytes(source, bytes);
            await VoiceStore.InstallAsync(directory, file, source, progress, default);
            string installed = Path.Combine(directory, file.Name);
            Expect(VoiceStore.Installed(directory, file) && File.ReadAllBytes(installed).SequenceEqual(bytes),
                "verified offline voice import");
            using (var stream = File.OpenRead(installed))
            {
                File.WriteAllBytes(installed + ".part", bytes[..8]);
                await VoiceStore.InstallAsync(directory, file, installed, progress, default);
                Expect(!File.Exists(installed + ".part") && stream.ReadByte() == 1,
                    "importing the installed file verifies in place even while another reader holds it");
                stream.Position = 1;
                await VoiceStore.VerifyAsync(stream, file, default);
                Expect(stream.Position == 0, "verify whole pack and rewind the same handle");
                bool stopped = false;
                try { await VoiceStore.VerifyAsync(stream, file, new CancellationToken(true)); }
                catch (OperationCanceledException) { stopped = true; }
                Expect(stopped, "cancel pack hash before reading");
            }
            var damaged = (byte[])bytes.Clone();
            damaged[^1] ^= 1;
            File.WriteAllBytes(source, damaged);
            bool rejected = false;
            try { await VoiceStore.InstallAsync(directory, file, source, progress, default); }
            catch (InvalidDataException) { rejected = true; }
            Expect(rejected && File.ReadAllBytes(installed).SequenceEqual(bytes), "reject same-size tampering before replacement");
            bool cancelled = false;
            try { await VoiceStore.InstallAsync(directory, file, source, progress, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Expect(cancelled && Directory.GetFiles(directory).Length == 1, "cancel import leaves no temporary files");
            VoiceStore.Delete(directory, file);
            Expect(!File.Exists(installed) && File.Exists(source), "remove managed copy only");
            using var transport = new VoiceDownloadFixture(bytes);
            File.WriteAllBytes(installed + ".part", bytes[..65536]);
            await VoiceStore.InstallAsync(directory, file, null, progress, default, transport);
            Expect(transport.Requests.Count == 1 && File.ReadAllBytes(installed).SequenceEqual(bytes) && !File.Exists(installed + ".part"),
                "in-app voice download resumes, verifies and publishes without launching a browser");
            foreach (var model in VoiceStore.Models)
            {
                var sample = model with { Size = file.Size, Sha256 = file.Sha256 };
                string path = Path.Combine(directory, model.Name);
                using var mirror = new VoiceDownloadFixture(bytes);
                await VoiceStore.InstallAsync(directory, sample, null, progress, default, mirror);
                var route = mirror.Requests.Single().Source;
                Expect(route.Scheme == "https" && route.Host == "hf-mirror.com" &&
                    route.AbsolutePath == new Uri(model.Url).AbsolutePath && File.ReadAllBytes(path).SequenceEqual(bytes),
                    "mirror first with pinned revision for " + model.Id);
                File.WriteAllBytes(path + ".part", bytes[..8]);
                using var offline = new VoiceDownloadFixture(bytes, url => url.Host == "hf-mirror.com"
                    ? throw new HttpRequestException() : bytes);
                await VoiceStore.InstallAsync(directory, sample, null, progress, default, offline);
                Expect(offline.Requests.Select(r => (r.Source.Host, r.Start)).SequenceEqual(
                    [("hf-mirror.com", 8L), ("huggingface.co", 8L)]), "fallback keeps resumable data");
                using var interrupted = new VoiceDownloadFixture(bytes, interrupt: true);
                await VoiceStore.InstallAsync(directory, sample, null, progress, default, interrupted);
                Expect(interrupted.Requests.Select(r => (r.Source.Host, r.Start)).SequenceEqual(
                    [("hf-mirror.com", 0L), ("huggingface.co", 32L)]), "resume a dropped response stream at the origin");
                File.WriteAllBytes(path + ".part", bytes[..8]);
                using var wrongSize = new VoiceDownloadFixture(bytes, url => url.Host == "hf-mirror.com" ? bytes[..20] : bytes);
                await VoiceStore.InstallAsync(directory, sample, null, progress, default, wrongSize);
                Expect(wrongSize.Requests.Select(r => (r.Source.Host, r.Start)).SequenceEqual(
                    [("hf-mirror.com", 8L), ("huggingface.co", 8L)]), "reject bad range metadata before changing the partial file");
                using var mismatch = new VoiceDownloadFixture(bytes, url => url.Host == "hf-mirror.com" ? damaged : bytes);
                await VoiceStore.InstallAsync(directory, sample, null, progress, default, mismatch);
                Expect(mismatch.Requests.Select(r => (r.Source.Host, r.Start)).SequenceEqual(
                    [("hf-mirror.com", 0L), ("huggingface.co", 0L)]) && File.ReadAllBytes(path).SequenceEqual(bytes),
                    "mirror SHA-256 mismatch triggers a clean origin download");
                using var stop = new CancellationTokenSource();
                using var paused = new VoiceDownloadFixture(bytes, _ => { stop.Cancel(); throw new HttpRequestException(); });
                cancelled = false;
                try { await VoiceStore.InstallAsync(directory, sample, null, progress, stop.Token, paused); }
                catch (OperationCanceledException) { cancelled = true; }
                Expect(cancelled && paused.Requests.Count == 1 && File.ReadAllBytes(path).SequenceEqual(bytes),
                    "cancel never starts an origin request or replaces installed data");
            }
            var engine = VoiceStore.Engine with { Size = file.Size, Sha256 = file.Sha256 };
            foreach (var asset in VoiceStore.Models.Append(VoiceStore.Engine))
            foreach (var choice in new[] { VoiceDownloadRoute.Domestic, VoiceDownloadRoute.International })
            {
                var sample = asset with { Size = file.Size, Sha256 = file.Sha256 };
                string target = Path.Combine(directory, asset.Name);
                string url = choice == VoiceDownloadRoute.International ? asset.Url :
                    asset == VoiceStore.Engine ? "https://gh-proxy.com/" + asset.Url :
                    asset.Url.Replace("https://huggingface.co/", "https://hf-mirror.com/", StringComparison.Ordinal);
                if (asset != VoiceStore.Engine) url += "?download=true&part=8";
                VoiceStore.Delete(directory, sample);
                File.WriteAllBytes(target + ".part", bytes[..8]);
                using var chosen = new VoiceDownloadFixture(bytes);
                await VoiceStore.InstallAsync(directory, sample, null, progress, default, chosen, route: choice);
                Expect(chosen.Requests.Count == 1 && chosen.Requests[0].Source.AbsoluteUri == url &&
                    chosen.Requests[0].Start == 8 && VoiceStore.Installed(directory, sample) &&
                    !File.Exists(target + ".part") && File.ReadAllBytes(target).SequenceEqual(bytes),
                    $"{choice} resumes {asset.Id} only from the selected source and installs the verified file");
                using var mismatch = new VoiceDownloadFixture(damaged);
                rejected = false;
                try { await VoiceStore.InstallAsync(directory, sample, null, progress, default, mismatch, route: choice); }
                catch (InvalidDataException) { rejected = true; }
                Expect(rejected && mismatch.Requests.Single().Source.Host == new Uri(url).Host &&
                    !File.Exists(target + ".part") && File.ReadAllBytes(target).SequenceEqual(bytes),
                    $"{choice} does not substitute a different source or replace {asset.Id} on hash failure");
            }
            using var denied = new VoiceDownloadFixture(bytes, uri => uri.Host == "gh-proxy.com"
                ? throw new HttpRequestException() : bytes);
            rejected = false;
            try { await VoiceStore.InstallAsync(directory, engine, null, progress, default, denied, route: VoiceDownloadRoute.Domestic); }
            catch (HttpRequestException) { rejected = true; }
            Expect(rejected && denied.Requests.Single().Source.Host == "gh-proxy.com",
                "a failed explicit domestic download never falls back to the original host");
            VoiceStore.DiscardPartial(directory, engine);
            using var accelerated = new VoiceDownloadFixture(bytes, url => url.Host == "gh-proxy.com" ? damaged : bytes);
            await VoiceStore.InstallAsync(directory, engine, null, progress, default, accelerated);
            Expect(accelerated.Requests.Select(r => r.Source.AbsoluteUri).SequenceEqual(
                ["https://gh-proxy.com/" + engine.Url, engine.Url]) &&
                File.ReadAllBytes(Path.Combine(directory, engine.Name)).SequenceEqual(bytes),
                "engine retries its pinned GitHub URL after invalid accelerator data");
            using var corrupt = new VoiceDownloadFixture(damaged);
            rejected = false;
            try { await VoiceStore.InstallAsync(directory, file, null, progress, default, corrupt); }
            catch (InvalidDataException) { rejected = true; }
            Expect(rejected && !File.Exists(installed + ".part") && VoiceStore.Installed(directory, file) &&
                File.ReadAllBytes(installed).SequenceEqual(bytes),
                "failed in-app verification preserves the installed pack");
            File.WriteAllBytes(installed, damaged);
            Expect(VoiceStore.Installed(directory, file), "opening settings uses a lightweight size check");
            rejected = false;
            using (var stream = File.OpenRead(installed))
            {
                try { await VoiceStore.VerifyInstalledAsync(stream, file, default); }
                catch (InvalidDataException) { rejected = true; }
            }
            Expect(rejected && VoiceStore.Damaged(directory, file) && !VoiceStore.Installed(directory, file) &&
                !VoiceStore.Damaged(legacy, file), "same-size damage makes only that installed pack repairable");
            try { await VoiceStore.InstallAsync(directory, file, source, progress, default); }
            catch (InvalidDataException) { }
            Expect(VoiceStore.Damaged(directory, file), "a failed repair does not hide the warning");
            rejected = false;
            try { await VoiceStore.InstallAsync(directory, file, installed, progress, default); }
            catch (InvalidDataException) { rejected = true; }
            Expect(rejected && VoiceStore.Damaged(directory, file) && File.ReadAllBytes(installed).SequenceEqual(damaged),
                "in-place import rejects same-size damage and preserves the file");
            await VoiceStore.InstallAsync(directory, file, null, progress, default, transport);
            Expect(VoiceStore.Installed(directory, file) && !VoiceStore.Damaged(directory, file) &&
                File.ReadAllBytes(installed).SequenceEqual(bytes), "verified redownload replaces damage and clears its marker");
            Expect(typeof(Checks).Assembly.GetManifestResourceStream("Luobi.pinyin.gz") == null,
                "removed built-in input dictionary");
        }
        finally { root.Delete(true); }
    }
}
