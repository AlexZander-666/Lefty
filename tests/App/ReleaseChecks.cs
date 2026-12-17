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
        var publicAsset = ReleaseClient.Parse(Encoding.UTF8.GetBytes("[" + json + "]"), new Version(1, 9), true, true)!;
        Expect(asset.PublicTag == null && publicAsset.PublicTag == "v1.10", "only anonymous metadata can enable a mirror");
        using (var mirrorOutput = new MemoryStream())
        {
            int calls = 0;
            using var mirror = new HttpClient(new UpdateHandler(request =>
            {
                calls++;
                Expect(request.Headers.Authorization == null && !request.Headers.Contains("Cookie") &&
                    request.RequestUri?.AbsoluteUri ==
                    "https://gh-proxy.com/https://github.com/AlexZander-666/Lefty/releases/download/v1.10/Lefty-v1.10-win-x64-lite.zip",
                    "fixed public mirror serves the selected release and edition without credentials");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }));
            foreach (var unavailable in new[] { asset, publicAsset with { Name = "../renamed.zip" },
                publicAsset with { PublicTag = "v1.11" }, publicAsset with { Name = "Lefty-native-v0.3.0-win-x64.zip" } })
            {
                bool rejected = false;
                try { await ReleaseClient.ReadMirrorAsync(mirror, unavailable, mirrorOutput, null, default); }
                catch (InvalidDataException) { rejected = true; }
                Expect(rejected && calls == 0, "unverified and incompatible assets never reach a mirror");
            }
            await ReleaseClient.ReadMirrorAsync(mirror, publicAsset, mirrorOutput, null, default);
            Expect(calls == 1 && mirrorOutput.ToArray().SequenceEqual(bytes), "mirror directly returns the expected bytes");
            foreach (bool validRange in new[] { false, true })
            {
                mirrorOutput.SetLength(0);
                int part = 0;
                using var resumable = new HttpClient(new UpdateHandler(request =>
                {
                    Expect(request.RequestUri?.Host == "gh-proxy.com", "resume never changes the user's source");
                    if (++part == 1)
                    {
                        var first = new ByteArrayContent(bytes[..3]);
                        first.Headers.ContentLength = bytes.Length;
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = first };
                    }
                    Expect(request.Headers.Range?.Ranges.Single().From == 3, "resume from the first unsaved byte");
                    var tail = new ByteArrayContent(bytes[3..]);
                    tail.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(
                        validRange ? 3 : 2, bytes.Length - 1, bytes.Length);
                    return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = tail };
                }));
                bool refused = false;
                try { await ReleaseClient.ReadMirrorAsync(resumable, publicAsset, mirrorOutput, null, default); }
                catch (InvalidDataException) { refused = true; }
                Expect(part == 2 && (validRange ? !refused && mirrorOutput.ToArray().SequenceEqual(bytes) :
                    refused && mirrorOutput.Length == 3), "resume verifies the byte range before appending");
            }
            mirrorOutput.SetLength(0);
            foreach (var status in new[] { HttpStatusCode.Redirect, HttpStatusCode.Forbidden, HttpStatusCode.PartialContent })
            {
                calls = 0;
                using var failure = new HttpClient(new UpdateHandler(_ =>
                {
                    calls++;
                    return new HttpResponseMessage(status)
                        { Headers = { Location = new Uri("https://example.invalid/download") } };
                }));
                bool failed = false;
                try { await ReleaseClient.ReadMirrorAsync(failure, publicAsset, mirrorOutput, null, default); }
                catch (Exception ex) when (ex is InvalidDataException or HttpRequestException) { failed = true; }
                Expect(failed && calls == 1 && mirrorOutput.Length == 0, "mirror refuses redirects, failed and partial responses");
            }
        }
        Expect(asset is { Version: "1.10", Id: 13, Name: "Lefty-v1.10-win-x64.zip" } &&
            Parse(json, true)?.Id == 12, "match newer standard and Lite updates numerically");
        Expect(Parse(json.Replace("v1.10", "v1.9"))?.Version == "1.9" &&
            Parse(json.Replace("v1.10", "v1.9.0"))?.Version == "1.9.0" &&
            Parse(json.Replace("v1.10", "v1.8.99")) == null, "allow same-version downloads but never downgrade");
        string catalog = $$"""
            [{"tag_name":"v1.10","published_at":"2026-12-17T09:04:53Z","assets":[
              {"name":"Lefty-v1.10-win-x64.zip","state":"uploaded","size":{{bytes.Length}},"digest":"sha256:{{hash}}",
               "browser_download_url":"https://example.invalid/ignore"}]}]
            """;
        var same = new Version(1, 10, 0, 0);
        ReleaseAsset? FromSite(string data) => ReleaseClient.ParseCatalog(Encoding.UTF8.GetBytes(data), same, false);
        Expect(FromSite(catalog) is { FromCatalog: true, PublicTag: "v1.10", Id: 0 } &&
            FromSite(catalog.Replace("v1.10", "v1.9")) == null &&
            FromSite(catalog.Replace("win-x64.zip", "win-x64-lite.zip")) == null,
            "site fallback keeps the requested edition and never offers older versions");
        foreach (var invalid in new[] { catalog.Replace(hash, "bad"), catalog.Replace("uploaded", "invalid") })
        {
            bool refused = false;
            try { refused = FromSite(invalid) == null; } catch (InvalidDataException) { refused = true; }
            Expect(refused, "unverified website metadata cannot produce a download");
        }
        using (var simulated = new HttpClient(new UpdateHandler(request =>
        {
            if (request.RequestUri!.Host == "api.github.com") throw new HttpRequestException();
            Expect(request.RequestUri.AbsoluteUri == "https://lefty.zuo.dpdns.org/downloads.json" &&
                request.Headers.Authorization == null, "catalog request uses the official site without credentials");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(catalog) };
        })))
        {
            var item = await ReleaseClient.CheckAsync(simulated, same, false, default);
            Expect(item == FromSite(catalog), "an unreachable GitHub API still offers the catalog copy");
            using var output = new MemoryStream();
            using var attachment = new HttpClient(new UpdateHandler(request =>
            {
                Expect(request.RequestUri?.AbsoluteUri == "https://github.com/AlexZander-666/Lefty/releases/download/v1.10/Lefty-v1.10-win-x64.zip",
                    "website metadata cannot override the official GitHub origin");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }));
            await ReleaseClient.ReadPublicAttachmentAsync(attachment, item!, output, null, default);
            Expect(output.ToArray().SequenceEqual(bytes), "GitHub browser attachment works without the API");
        }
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
            var publicFull = ReleaseClient.Parse(Encoding.UTF8.GetBytes("[" + json.Replace("\"v1.10\"", "\"1.10\"") + "]"),
                new Version(1, 9), false, true)!;
            using (var source = new HttpClient(new UpdateHandler(request =>
            {
                Expect(request.RequestUri?.AbsoluteUri ==
                    "https://gh-proxy.com/https://github.com/AlexZander-666/Lefty/releases/download/1.10/Lefty-v1.10-win-x64.zip",
                    "full mirror keeps an exact release tag without a v prefix");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            })))
            {
                Task ViaMirror(ReleaseAsset candidate) => ReleaseClient.SaveAsync(candidate, path, (output, cancel) =>
                    ReleaseClient.ReadMirrorAsync(source, candidate, output, null, cancel), default, mirror: true);
                foreach (var bad in new[] { publicFull with { Size = bytes.Length - 1 }, publicFull with { Digest = new string('0', 64) } })
                {
                    bool rejected = false;
                    try { await ViaMirror(bad); }
                    catch (InvalidDataException) { rejected = true; }
                    Expect(rejected && folder.GetFiles().Length == 0, "mirror enforces GitHub size and hash, then removes failed files");
                }
                await ViaMirror(publicFull);
                Expect(File.ReadAllBytes(path).SequenceEqual(bytes), "save verified full update from selected mirror");
                if (OperatingSystem.IsWindows() && new DriveInfo(path).DriveFormat == "NTFS")
                    Expect(File.ReadAllText(path + ":Zone.Identifier").Contains("ZoneId=3\r\nHostUrl=https://gh-proxy.com/"),
                        "mirrored archives retain the Internet zone and mirror origin");
                File.Delete(path);
            }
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
