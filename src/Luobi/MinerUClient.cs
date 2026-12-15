using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

// https://mineru.net/apiManage/docs — v4. Only requests to the fixed API origin
// carry credentials. Signed storage URLs are used directly, without redirects.
internal sealed class MinerUClient
{
    private const string Api = "https://mineru.net/api/v4/";
    private const int MiB = 1024 * 1024;
    private static readonly HttpClient Shared = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromMinutes(10) };
    private readonly HttpClient http;

    internal MinerUClient() : this(Shared) { }
    internal MinerUClient(HttpClient http) => this.http = http;

    internal async Task<string> ParseAsync(string source, string token, IProgress<string> progress,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMinutes(30));
        var ct = deadline.Token;
        try
        {
            token = token.Trim();
            if (token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) token = token[7..].Trim();
            if (token.Length is 0 or > 8192 || token.Any(c => c < '!' || c > '~'))
                throw new InvalidDataException("auth");
            string route;
            bool local = Path.IsPathFullyQualified(source) && source[1] == ':' && char.IsAsciiLetter(source[0]);
            if (local)
            {
                string ext = Path.GetExtension(source).ToLowerInvariant();
                if (ext is not (".pdf" or ".doc" or ".docx" or ".ppt" or ".pptx" or ".xls" or ".xlsx" or
                    ".png" or ".jpg" or ".jpeg" or ".jp2" or ".webp" or ".gif" or ".bmp" or ".html"))
                    throw new InvalidDataException("file");
                using var file = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
                if (file.Length is 0 or > 200 * MiB) throw new InvalidDataException("file");
                progress.Report("uploading");
                var batch = await Request("file-urls/batch", token, new
                {
                    files = new[] { new { name = "document" + ext } },
                    model_version = ext == ".html" ? "MinerU-HTML" : "vlm"
                }, ct).ConfigureAwait(false);
                route = "extract-results/batch/" + Id(batch, "batch_id");
                var endpoint = Storage(batch.GetProperty("file_urls")[0].GetString(), true);
                using var put = new HttpRequestMessage(HttpMethod.Put, endpoint) { Content = new StreamContent(file) };
                using var sent = await Send(put, ct).ConfigureAwait(false);
            }
            else
            {
                if (!Uri.TryCreate(source, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
                    url.UserInfo.Length != 0 || url.IsLoopback) throw new InvalidDataException("file");
                var task = await Request("extract/task", token, new
                {
                    url = source,
                    model_version = url.AbsolutePath.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                        ? "MinerU-HTML" : "vlm"
                }, ct).ConfigureAwait(false);
                route = "extract/task/" + Id(task, "task_id");
            }

            progress.Report("queued");
            while (true)
            {
                var data = await Request(route, token, null, ct).ConfigureAwait(false);
                var result = local ? data.GetProperty("extract_result")[0] : data;
                switch (result.GetProperty("state").GetString())
                {
                    case "waiting-file": case "pending": break;
                    case "running": case "converting": progress.Report("running"); break;
                    case "failed": throw new InvalidDataException("failed");
                    case "done":
                        var link = Storage(result.GetProperty("full_zip_url").GetString(), false);
                        progress.Report("downloading");
                        return await Download(link, ct).ConfigureAwait(false);
                    default: throw new InvalidDataException("result");
                }
                await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw new OperationCanceledException(cancellation); }
        catch (OperationCanceledException) { throw new InvalidDataException("timeout"); }
        catch (InvalidDataException ex) when (ex.Message is "auth" or "file" or "failed" or "timeout" or "result" or "network")
        { throw; }
        catch (HttpRequestException) { throw new InvalidDataException("network"); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or PathTooLongException)
        { throw new InvalidDataException("file"); }
        catch (Exception) { throw new InvalidDataException("result"); }
    }

    private static string Id(JsonElement data, string name)
    {
        string? id = data.GetProperty(name).GetString();
        if (string.IsNullOrEmpty(id) || id.Length > 128 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            throw new InvalidDataException("result");
        return id;
    }

    private static Uri Storage(string? address, bool upload)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            !(uri.IdnHost is "mineru.oss-cn-shanghai.aliyuncs.com" or "oss-mineru.openxlab.org.cn" ||
              (!upload && uri.IdnHost == "cdn-mineru.openxlab.org.cn")))
            throw new InvalidDataException("result");
        return uri;
    }

    private async Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken ct)
    {
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return response;
        response.Dispose();
        throw new InvalidDataException(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden when request.Headers.Authorization != null => "auth",
            HttpStatusCode.RequestEntityTooLarge => "file",
            HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => "timeout",
            _ => "network"
        });
    }

    private async Task<JsonElement> Request(string route, string token, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, Api + route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await Send(request, ct).ConfigureAwait(false);
        using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = await ReadLimited(stream, MiB, ct).ConfigureAwait(false);
        using var json = JsonDocument.Parse(buffer);
        var root = json.RootElement;
        return root.GetProperty("code").ToString() switch
        {
            "0" => root.GetProperty("data").Clone(),
            "A0202" or "A0211" or "-60013" => throw new InvalidDataException("auth"),
            "-60002" or "-60003" or "-60004" or "-60005" or "-60006" => throw new InvalidDataException("file"),
            "-60008" => throw new InvalidDataException("timeout"),
            _ => throw new InvalidDataException("failed")
        };
    }

    private async Task<string> Download(Uri url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Send(request, ct).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > 64 * MiB) throw new InvalidDataException("result");
        using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = await ReadLimited(stream, 64 * MiB, ct).ConfigureAwait(false);
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        var entry = archive.Entries.Single(e => e.Name == "full.md");
        if (entry.Length is 0 or > 4 * MiB) throw new InvalidDataException("result");
        using var content = entry.Open();
        using var markdown = await ReadLimited(content, 4 * MiB, ct).ConfigureAwait(false);
        if (markdown.Length != entry.Length) throw new InvalidDataException("result");
        string text = new UTF8Encoding(false, true).GetString(markdown.GetBuffer(), 0, (int)markdown.Length).TrimStart('\uFEFF');
        return string.IsNullOrWhiteSpace(text) ? throw new InvalidDataException("result") : text;
    }

    private static async Task<MemoryStream> ReadLimited(Stream input, int limit, CancellationToken ct)
    {
        var data = new MemoryStream();
        var bytes = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(bytes, ct).ConfigureAwait(false)) != 0)
        {
            if (data.Length + count > limit) throw new InvalidDataException("result");
            data.Write(bytes, 0, count);
        }
        data.Position = 0;
        return data;
    }
}
