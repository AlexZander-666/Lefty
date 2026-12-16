using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static class VoiceEngine
{
    internal static async Task<string> RecognizeAsync(VoiceOptions options, byte[] wav, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] prepared = VoiceSignal.Prepare(wav);
        if (prepared.Length == 0) return "";
        try { return await RunAsync(options, prepared, token); }
        finally { if (!ReferenceEquals(prepared, wav)) Array.Clear(prepared); }
    }

    private static async Task<string> RunAsync(VoiceOptions options, byte[] wav, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(3));
        var stop = deadline.Token;
        var model = VoiceStore.Selected(options);
        var engine = VoiceStore.Engine;
        // Keep both verified files open without write/delete sharing until the child exits.
        await using var weights = File.OpenRead(Path.Combine(options.Directory, model.Name));
        await using var archive = File.OpenRead(Path.Combine(options.Directory, engine.Name));
        await VoiceStore.VerifyInstalledAsync(archive, engine, stop);
        var stage = Directory.CreateTempSubdirectory("Lefty-ASR-");
        try
        {
            // Only the verified engine can be unpacked. Join both workers even on error
            // before starting the child or releasing the staging directory and handles.
            void Unpack()
            {
                using var zip = new ZipArchive(archive, ZipArchiveMode.Read, true);
                string folder = Path.GetFileNameWithoutExtension(engine.Name);
                void Extract(string name)
                {
                    stop.ThrowIfCancellationRequested();
                    var item = zip.GetEntry(folder + "/" + name) ?? throw new InvalidDataException();
                    item.ExtractToFile(Path.Combine(stage.FullName, name));
                }
                Extract("crispasr.exe");
                if (engine.Id == "win") Extract("openblas.dll");
            }
            await Task.WhenAll(VoiceStore.VerifyInstalledAsync(weights, model, stop), Task.Run(Unpack, stop));
            var start = new ProcessStartInfo(Path.Combine(stage.FullName, "crispasr.exe"))
            {
                WorkingDirectory = stage.FullName, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false, true),
                ArgumentList = { "-m", weights.Name, "-l", options.Language, "-np", "-nt", "-f", "-" }
            };
            stop.ThrowIfCancellationRequested();
            using var helper = Process.Start(start) ?? throw new InvalidOperationException();
            void Terminate()
            {
                try { if (!helper.HasExited) helper.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            using var registration = stop.Register(Terminate);
            try
            {
                var transcript = helper.StandardOutput.ReadToEndAsync(stop);
                var drain = helper.StandardError.BaseStream.CopyToAsync(Stream.Null, stop);
                await using (var pipe = helper.StandardInput.BaseStream)
                    await pipe.WriteAsync(wav, stop);
                await helper.WaitForExitAsync(stop);
                await drain;
                string result = (await transcript).Trim();
                if (helper.ExitCode != 0) throw new InvalidDataException();
                return result;
            }
            finally
            {
                Terminate();
                helper.WaitForExit(3000);
            }
        }
        finally
        {
            try { stage.Delete(true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
