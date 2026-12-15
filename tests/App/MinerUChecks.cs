using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private sealed class MinerUFixture : HttpMessageHandler, IProgress<string>
    {
        internal readonly Queue<HttpResponseMessage> Replies = new();
        internal readonly List<string> Steps = new();
        internal readonly List<(string Route, string? Auth, string? Type, string Body)> Requests = new();
        public void Report(string value) => Steps.Add(value);
        internal void Reply(object data) => Replies.Enqueue(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { code = 0, data }))
        });
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(($"{request.Method} {request.RequestUri}", request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType,
                request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return Replies.Dequeue();
        }
    }

    private static async Task MinerUChecks()
    {
        const string source = "https://example.org/report.pdf";
        const string api = "https://mineru.net/api/v4/";
        const string upload = "https://mineru.oss-cn-shanghai.aliyuncs.com/api-upload/sample?sig=test";
        const string download = "https://cdn-mineru.openxlab.org.cn/pdf/fixture.zip";
        const string markdown = "# 合成测试\nhello";
        static HttpResponseMessage Archive(string text)
        {
            var bytes = new MemoryStream();
            using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, true))
            using (var file = archive.CreateEntry("full.md").Open())
                file.Write(Encoding.UTF8.GetBytes(text));
            bytes.Position = 0;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(bytes) };
        }
        var fake = new MinerUFixture();
        using var http = new HttpClient(fake);
        var client = new MinerUClient(http);
        Task<string> Parse(string path, CancellationToken ct = default) => client.ParseAsync(path, "test-only", fake, ct);
        async Task Reject(string path, string code)
        {
            try { await Parse(path); }
            catch (InvalidDataException error) when (error.Message == code) { return; }
            throw new InvalidOperationException("Unexpected MinerU response");
        }

        fake.Reply(new { task_id = "task-1" });
        fake.Reply(new { state = "done", full_zip_url = download });
        fake.Replies.Enqueue(Archive(markdown));
        Expect(await Parse(source) == markdown &&
            fake.Requests.Select(r => r.Route).SequenceEqual(new[] {
                $"POST {api}extract/task", $"GET {api}extract/task/task-1", $"GET {download}" }) &&
            fake.Requests[0].Body.Contains(source) && fake.Requests[0].Body.Contains("vlm") &&
            fake.Requests.Select(r => r.Auth).SequenceEqual(new[] { "Bearer test-only", "Bearer test-only", null }),
            "MinerU URL uses bearer authentication only at the API and reads UTF-8 Markdown in memory");

        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            File.WriteAllText(path, "%PDF-fixture");
            fake.Requests.Clear();
            fake.Steps.Clear();
            fake.Reply(new { batch_id = "batch-2", file_urls = new[] { upload } });
            fake.Replies.Enqueue(new HttpResponseMessage(HttpStatusCode.OK));
            fake.Reply(new { extract_result = new[] { new { state = "done", full_zip_url = download } } });
            fake.Replies.Enqueue(Archive(markdown));
            Expect(await Parse(path) == markdown && fake.Requests.Count == 4 &&
                fake.Requests[0].Route == $"POST {api}file-urls/batch" && !fake.Requests[0].Body.Contains(path) &&
                fake.Requests[1] == ($"PUT {upload}", null, null, "%PDF-fixture") &&
                fake.Requests[2].Route == $"GET {api}extract-results/batch/batch-2" &&
                fake.Requests[3].Auth == null && fake.Steps.SequenceEqual(new[] { "uploading", "queued", "downloading" }),
                "MinerU batch sends raw file bytes without headers or local directory information");
            fake.Reply(new { batch_id = "batch-3", file_urls = new[] { "https://other.oss-cn-shanghai.aliyuncs.com/key" } });
            await Reject(path, "result");
        }
        finally { File.Delete(path); }

        int before = fake.Requests.Count;
        await Reject("http://example.org/file.pdf", "file");
        fake.Replies.Enqueue(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("{\"code\":\"A0211\",\"msg\":\"private detail\"}") });
        await Reject(source, "auth");
        fake.Reply(new { task_id = "a" });
        fake.Reply(new { state = "done", full_zip_url = "https://cdn-mineru.openxlab.org.cn.invalid/test" });
        await Reject(source, "result");
        fake.Reply(new { task_id = "b" });
        fake.Reply(new { state = "done", full_zip_url = download });
        fake.Replies.Enqueue(Archive(new string('x', 4 * 1024 * 1024 + 1)));
        await Reject(source, "result");
        bool cancelled = false;
        try { await Parse(source, new CancellationToken(true)); }
        catch (OperationCanceledException) { cancelled = true; }
        Expect(cancelled && fake.Requests.Count == before + 6 && fake.Replies.Count == 0,
            "MinerU blocks insecure sources, untrusted endpoints, expired tokens and oversized results");
    }
}
