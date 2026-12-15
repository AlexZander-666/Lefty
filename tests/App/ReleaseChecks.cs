using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private static async Task ReleaseChecks()
    {
        byte[] bytes = "PK synthetic update"u8.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string json = $$"""
            {"tag_name":"v1.10","draft":false,"prerelease":false,"assets":[
              {"id":12,"name":"Lefty-v1.10-win-x64-lite.zip","size":{{bytes.Length}},"digest":"sha256:{{hash}}"},
              {"id":13,"name":"Lefty-v1.10-win-x64.zip","size":{{bytes.Length}},"digest":"sha256:{{hash}}",
               "browser_download_url":"https://example.invalid/ignore"}
            ]}
            """;
        ReleaseAsset? Parse(string input, bool lite = false) =>
            ReleaseClient.Parse(Encoding.UTF8.GetBytes(input), new Version(1, 9, 0, 0), lite);
        bool Invalid(string input)
        {
            try { Parse(input); return false; }
            catch (InvalidDataException) { return true; }
        }
        var asset = Parse(json)!;
        Expect(asset is { Version: "1.10", Id: 13, Name: "Lefty-v1.10-win-x64.zip" } &&
            Parse(json, true)?.Id == 12, "match newer standard and Lite updates numerically");
        Expect(Parse(json.Replace("v1.10", "v1.9")) == null &&
            Parse(json.Replace("v1.10", "v1.9.0")) == null &&
            Parse(json.Replace("v1.10", "v1.8.99")) == null, "reject same version and downgrade");
        Expect(Parse(json.Replace("1.10", "1.9.1").Replace("\"v1.9.1\"", "\"1.9.1\""))?.Id == 13,
            "accept patch update with optional v prefix");
        Expect(Invalid("{}") && Invalid("bad") && Invalid(json.Replace("false", "true")) &&
            Invalid(json.Replace("1.10", "1.10-rc.1")) && Invalid(json.Replace("1.10", "1.010")) &&
            Invalid(json.Replace("1.10", "1.10.1.2")), "reject invalid release tags and metadata");
        Expect(Invalid(json.Replace("sha256:", "md5:")) && Invalid(json.Replace(hash, "bad")) &&
            Invalid(json.Replace("x64.zip", "x64.zip.exe")) && Invalid(json.Replace("-lite", "")) &&
            Invalid(json.Replace(":13,", ":0,")), "require unique exact ZIP, valid ID and SHA-256");

        var folder = Directory.CreateTempSubdirectory("Lefty-update-test-");
        try
        {
            string path = Path.Combine(folder.FullName, asset.Name);
            Task Save(byte[] payload, CancellationToken token = default) =>
                ReleaseClient.SaveAsync(asset, path, (output, cancel) =>
                    output.WriteAsync(payload, cancel).AsTask(), token);
            foreach (var bad in new[] { bytes[..^1], new byte[bytes.Length] })
            {
                bool rejected = false;
                try { await Save(bad); }
                catch (InvalidDataException) { rejected = true; }
                Expect(rejected && folder.GetFiles().Length == 0, "reject incomplete or corrupted ZIP without leftovers");
            }
            bool cancelled = false;
            try { await Save(bytes, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Expect(cancelled && folder.GetFiles().Length == 0, "cancel update without saving");
            using var cancellation = new CancellationTokenSource();
            cancelled = false;
            try
            {
                await ReleaseClient.SaveAsync(asset, path, async (output, cancel) =>
                {
                    await output.WriteAsync(bytes.AsMemory(0, 3), cancel);
                    cancellation.Cancel();
                }, cancellation.Token);
            }
            catch (OperationCanceledException) { cancelled = true; }
            Expect(cancelled && folder.GetFiles().Length == 0, "cancel partial download and remove temporary file");
            await Save(bytes);
            Expect(File.ReadAllBytes(path).SequenceEqual(bytes), "save verified update");
            if (OperatingSystem.IsWindows() && new DriveInfo(path).DriveFormat == "NTFS")
                Expect(File.ReadAllText(path + ":Zone.Identifier").Contains("ZoneId=3", StringComparison.Ordinal),
                    "preserve Internet zone on downloaded archive");
            File.Delete(path);
            bool race = false;
            try
            {
                await ReleaseClient.SaveAsync(asset, path, async (output, cancel) =>
                {
                    await output.WriteAsync(bytes, cancel);
                    File.WriteAllText(path, "existing");
                }, default);
            }
            catch (IOException) { race = true; }
            Expect(race && File.ReadAllText(path) == "existing" && folder.GetFiles().Length == 1,
                "protect file created by another writer during download");
            bool protectedFile = false;
            try { await Save(bytes); }
            catch (IOException) { protectedFile = true; }
            Expect(protectedFile && File.ReadAllText(path) == "existing" && folder.GetFiles().Length == 1,
                "never overwrite an existing download");
        }
        finally { folder.Delete(true); }
    }
}
