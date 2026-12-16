using System;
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
    private sealed class VoiceDownloadFixture(byte[] content) : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ++Calls;
            var range = request.Headers.Range!.Ranges.Single();
            int start = (int)range.From!.Value;
            var data = new ByteArrayContent(content, start, content.Length - start);
            data.Headers.ContentRange = new(start, content.Length - 1, content.Length);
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
            Expect(transport.Calls == 1 && File.ReadAllBytes(installed).SequenceEqual(bytes) && !File.Exists(installed + ".part"),
                "in-app voice download resumes, verifies and publishes without launching a browser");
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
