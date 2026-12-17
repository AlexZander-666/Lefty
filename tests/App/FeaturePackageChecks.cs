using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    private static bool HasHeadingIcon(System.Windows.Controls.TextBlock heading, Feature feature, string title) =>
        heading.Inlines.Count == 1 &&
        heading.Inlines.FirstInline is System.Windows.Documents.InlineUIContainer { Child: System.Windows.Shapes.Path icon } &&
        icon.Data == FeatureIcons.For(feature) && icon.Stroke != null && !icon.IsHitTestVisible &&
        heading.ToolTip is string tip && tip.Contains(title) &&
        System.Windows.Automation.AutomationProperties.GetName(heading) == title;

    private static bool HasActionIcon(System.Windows.Controls.Button button, string glyph)
    {
        if (button.ContentTemplate is not { } template) return false;
        template.Seal();
        string name = System.Windows.Automation.AutomationProperties.GetName(button);
        return name.Length > 0 && button.ToolTip is string tip && tip.Contains(name) &&
            template.LoadContent() is System.Windows.Shapes.Path path &&
            path.Data.ToString() == SymbolButtons.GeometryFor(glyph)?.ToString();
    }

    private static void CheckComponentPrompts()
    {
        static void Click(System.Windows.Controls.Button button) =>
            button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        int attempts = 0;
        foreach (var en in new[] { false, true })
        {
            var prompt = new ComponentPrompt(null, Appearance.Default with { English = en, Dark = en },
                en ? "Synthetic audio component" : "合成测试组件", (_, _) =>
                {
                    attempts++;
                    return Task.FromResult(true);
                });
            int before = attempts;
            Expect(prompt.Title.Length == 0 && prompt.Icon is System.Windows.Media.DrawingImage &&
                System.Windows.Automation.AutomationProperties.GetName(prompt) == (en ? "Component required" : "缺少组件"),
                "component prompt retains its accessible name and download symbol");
            Expect(HasActionIcon(prompt.Download, "↓") && HasActionIcon(prompt.Cancel, "×") &&
                prompt.Download.Content.Equals(en ? "Download" : "下载"),
                "component consent uses separate named download and cancel icons");
            prompt.Loaded += (_, _) => prompt.Dispatcher.InvokeAsync(() =>
            {
                if (en) Click(prompt.Download);
                else Click(prompt.Cancel);
            });
            Expect(prompt.Run(default) == en && attempts == before + (en ? 1 : 0),
                "the missing-component prompt only downloads after a deliberate click");
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var stopped = new ComponentPrompt(null, Appearance.Default, "fixture", (_, _) => throw new InvalidOperationException());
        Expect(!stopped.Run(cancelled.Token) && !stopped.IsVisible, "cancelled tool never opens a download dialog");
        stopped.Close();
    }

    private sealed class LocalPackageSource(byte[] archive) : HttpMessageHandler
    {
        internal byte[] Data = archive;
        internal int Requests;
        internal Action<int>? OnRequest;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Expect(request.RequestUri?.AbsoluteUri == "https://api.nuget.org/v3-flatcontainer/mock/1/mock.1.nupkg",
                "fixed package origin and version");
            Requests++;
            OnRequest?.Invoke(Requests);
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Data) });
        }
    }

    private static async Task FeaturePackageChecks()
    {
        Expect(FeaturePackages.Supported(Feature.Qr) && FeaturePackages.Supported(Feature.Record) &&
            !FeaturePackages.Supported(Feature.Entry), "only independently restorable components are uninstallable");
        var folder = Directory.CreateTempSubdirectory("Lefty-optional-");
        byte[] payload = [1, 3, 3, 7];
        using var data = new MemoryStream();
        using (var archive = new ZipArchive(data, ZipArchiveMode.Create, true))
        {
            foreach (var file in new[] { "lib/a.dll", "lib/b.dll", "extra.bin" })
            {
                using var output = archive.CreateEntry(file).Open();
                output.Write(payload);
            }
        }
        var bytes = data.ToArray();
        static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));
        var a = new FeaturePackages.Package("mock/1/mock.1.nupkg", bytes.Length, Hash(bytes),
            "lib/a.dll", payload.Length, Hash(payload));
        var b = a with { Entry = "lib/b.dll" };
        var source = new LocalPackageSource(bytes);
        using var http = new HttpClient(source);
        var bundle = new FeaturePackages.Bundle(folder.FullName, [a, b], http);
        string first = Path.Combine(folder.FullName, "a.dll"), second = Path.Combine(folder.FullName, "b.dll");
        try
        {
            Expect(!bundle.Installed() && bundle.BlockedFile() == null && bundle.Remove(), "removing an absent package is harmless");
            source.Data = [.. bytes];
            source.Data[0] ^= 1;
            Expect(!await bundle.InstallAsync(default) && folder.GetFiles().Length == 0, "reject changed package");
            source.Data = bytes;
            var broken = new FeaturePackages.Bundle(folder.FullName, [a, b with { Hash = Hash([9]) }], http);
            Expect(!await broken.InstallAsync(default) && folder.GetFiles().Length == 0,
                "reject changed assembly before committing either dependency");
            using var cancel = new CancellationTokenSource();
            int stopAt = source.Requests + 2;
            source.OnRequest = request => { if (request == stopAt) cancel.Cancel(); };
            try
            {
                await bundle.InstallAsync(cancel.Token);
                throw new InvalidOperationException("Package cancellation was ignored.");
            }
            catch (OperationCanceledException) { }
            Expect(cancel.IsCancellationRequested && folder.GetFiles().Length == 0,
                "cancelling the second download cleans up the first one");
            source.OnRequest = request => { if (request == stopAt + 2) File.WriteAllBytes(second, [9]); };
            Expect(!await bundle.InstallAsync(default) && !File.Exists(first) && File.ReadAllBytes(second)[0] == 9,
                "a file appearing during download is preserved and blocks publication");
            File.Delete(second);
            source.OnRequest = null;
            Expect(await bundle.InstallAsync(default) && bundle.Installed() && folder.GetFiles().Length == 2,
                "install only approved assets, never extract the whole archive");
            int count = source.Requests;
            Expect(await bundle.InstallAsync(default) && source.Requests == count, "installed package needs no network");
            using (File.Open(second, FileMode.Open, FileAccess.Read, FileShare.None))
                Expect(!bundle.Remove() && File.Exists(first), "locked second file preserves first dependency");
            File.SetAttributes(second, FileAttributes.ReadOnly);
            Expect(!bundle.Remove() && File.Exists(first), "read-only dependency is preserved");
            File.SetAttributes(second, FileAttributes.Normal);
            File.WriteAllBytes(second, [9, 3, 3, 7]);
            Expect(bundle.BlockedFile() == "b.dll" && !bundle.Remove() && !await bundle.InstallAsync(default) && File.Exists(first) &&
                File.ReadAllBytes(second)[0] == 9, "neither delete nor replace a foreign file");
            File.Delete(second);
            Expect(await bundle.InstallAsync(default) && source.Requests == count + 1, "repair only the missing file");
            Expect(bundle.Remove() && folder.GetFiles().Length == 0 && await bundle.InstallAsync(default) &&
                bundle.Installed() && bundle.Remove(), "verified removal and repeatable reinstall");
        }
        finally
        {
            if (File.Exists(second)) File.SetAttributes(second, FileAttributes.Normal);
            folder.Delete(true);
        }
    }
}
