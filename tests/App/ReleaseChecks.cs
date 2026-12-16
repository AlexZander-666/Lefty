using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private sealed class UpdateHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request));
        }
    }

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
            ReleaseClient.Parse(Encoding.UTF8.GetBytes("[" + input + "]"), new Version(1, 9, 0, 0), lite);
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
        Expect(Invalid("{}") && Invalid("bad") && Invalid("null") && Parse(json.Replace("false", "true")) == null &&
            Parse(json.Replace("1.10", "1.10-rc.1")) == null && Parse(json.Replace("1.10", "1.010")) == null &&
            Parse(json.Replace("1.10", "1.10.1.2")) == null, "reject invalid release tags and metadata");
        Expect(Invalid(json.Replace("sha256:", "md5:")) && Invalid(json.Replace(hash, "bad")) &&
            Parse(json.Replace("x64.zip", "x64.zip.exe")) == null && Invalid(json.Replace("-lite", "")) &&
            Invalid(json.Replace(":13,", ":0,")), "require unique exact ZIP, valid ID and SHA-256");

        string other = string.Join(',', json.Replace("1.10", "9.1").Replace("v9.1", "native-v9.1"),
            json.Replace("1.10", "9.2").Replace("win-x64", "macos-universal"),
            json.Replace("1.10", "9.3").Replace("\"draft\":false", "\"draft\":true"),
            json.Replace("1.10", "9.4").Replace("\"prerelease\":false", "\"prerelease\":true"));
        string fullOnly = json.Replace("1.10", "1.11").Replace("-lite.zip", "-other.zip");
        string mixed = string.Join(',', other, fullOnly, json, json.Replace("1.10", "1.9.2"));
        Expect(Parse(other) == null && Parse(other, true) == null && Parse(mixed)?.Version == "1.11" &&
            Parse(mixed, true)?.Version == "1.10", "independent native, macOS, Full and Lite release tracks");
        Expect(Invalid(json + "," + fullOnly.Replace(hash, "bad")) &&
            Parse(fullOnly + "," + json.Replace(hash, "bad"))?.Version == "1.11",
            "validate the highest matching release and never silently fall back from a damaged update");
        Expect(Invalid(json + "," + json.Replace("1.10", "1.10.0")),
            "ambiguous normalized versions cannot silently replace each other");

        using (var output = new MemoryStream())
        {
            int requests = 0;
            using var direct = new HttpClient(new UpdateHandler(request =>
            {
                ++requests;
                Expect(request.Headers.Authorization == null && request.RequestUri?.Scheme == "https",
                    "public downloads send no credentials");
                if (requests == 1)
                {
                    Expect(request.RequestUri!.AbsoluteUri == "https://api.github.com/repos/AlexZander-666/Lefty/releases/assets/13",
                        "asset endpoint is built from the verified id");
                    return new HttpResponseMessage(HttpStatusCode.Found)
                        { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/test") } };
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }));
            Expect(await ReleaseClient.TryPublicAsync(direct, asset.Id, output, asset.Size, null, default) &&
                requests == 2 && output.ToArray().SequenceEqual(bytes), "direct update follows the GitHub asset redirect");
            output.SetLength(0);
            using var metadata = new HttpClient(new UpdateHandler(request =>
            {
                Expect(request.RequestUri!.AbsoluteUri == "https://api.github.com/repos/AlexZander-666/Lefty/releases?per_page=50" &&
                    request.Headers.Authorization == null, "look up the release list anonymously, not the global latest");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[" + mixed + "]") };
            }));
            Expect(await ReleaseClient.TryPublicAsync(metadata, null, output, 16384, null, default) &&
                ReleaseClient.Parse(output.ToArray(), new Version(1, 9), true)?.Id == 12,
                "select Lite from the actual endpoint response shape");
            output.SetLength(0);
            using var looks = new HttpClient(new UpdateHandler(request =>
            {
                Expect(request.RequestUri!.AbsoluteUri == "https://api.github.com/repos/AlexZander-666/Lefty/releases/latest",
                    "preserve single release lookup for the optional looks pack");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
            }));
            Expect(await ReleaseClient.TryPublicAsync(looks, null, output, 16384, null, default, latest: true) &&
                Encoding.UTF8.GetString(output.ToArray()) == json, "return single release metadata for looks");
            output.SetLength(0);
            using var restricted = new HttpClient(new UpdateHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
            Expect(!await ReleaseClient.TryPublicAsync(restricted, null, output, 1024, null, default) && output.Length == 0,
                "a private release can fall back to the existing CLI session before any bytes are written");
            foreach (string url in new[] { "http://release-assets.githubusercontent.com/file", "https://example.invalid/file",
                "https://example.invalid@objects.githubusercontent.com/file", "https://objects.githubusercontent.com:8443/file" })
            {
                using var unsafeRedirect = new HttpClient(new UpdateHandler(_ => new HttpResponseMessage(HttpStatusCode.Redirect)
                    { Headers = { Location = new Uri(url) } }));
                bool rejected = false;
                try { await ReleaseClient.TryPublicAsync(unsafeRedirect, asset.Id, output, asset.Size, null, default); }
                catch (InvalidDataException) { rejected = true; }
                Expect(rejected && output.Length == 0, "untrusted redirect rejected without opening a browser");
            }
        }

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
            Expect(ReleaseClient.AvailablePath(folder.FullName, asset.Name) ==
                Path.Combine(folder.FullName, "Lefty-v1.10-win-x64 (1).zip"), "a second download gets a fresh filename");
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
