using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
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
            Expect(typeof(Checks).Assembly.GetManifestResourceStream("Luobi.pinyin.gz") == null,
                "removed built-in input dictionary");
        }
        finally { root.Delete(true); }
    }
}
