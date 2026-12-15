using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Luobi;

// Opt-in Windows smoke test. Uses synthetic speech, no sound card or personal settings.
if (args.Length < 1) throw new ArgumentException("Specify the directory with the pinned engine ZIP and models.");
string packs = Path.GetFullPath(args[0]);
if (args.Contains("--verify-only"))
{
    foreach (var file in VoiceStore.Models.Prepend(VoiceStore.Engine))
    {
        if (file.Id == "full" && !File.Exists(Path.Combine(packs, file.Name)))
        {
            Console.WriteLine("SKIP optional 2B model");
            continue;
        }
        await using var input = File.OpenRead(Path.Combine(packs, file.Name));
        for (int trial = 0; trial < 4; trial++)
        {
            long before = GC.GetTotalAllocatedBytes(true);
            long started = Stopwatch.GetTimestamp();
            await VoiceStore.VerifyAsync(input, file, default);
            var elapsed = Stopwatch.GetElapsedTime(started);
            long allocated = GC.GetTotalAllocatedBytes(true) - before;
            if (input.Position != 0) throw new InvalidDataException("Stream not rewound");
            if (trial != 0)
                Console.WriteLine($"PASS verify {file.Id} {elapsed.TotalMilliseconds:F1} ms {allocated} bytes allocated");
        }
    }
    return;
}
if (args.Contains("--download-full"))
{
    var full = VoiceStore.Models.Single(m => m.Id == "full");
    if (!VoiceStore.Installed(packs, full))
        await VoiceStore.InstallAsync(packs, full, null, new Progress<double>(), default);
}
var source = new VoiceOptions(packs, "qwen", "zh", false);
var zh = Speak("804", "明天下午三点开会。");
var en = Speak("409", "The weather is beautiful today.");
var watch = new Stopwatch();
foreach (var model in VoiceStore.Models)
{
    if (!VoiceStore.Installed(packs, model))
    {
        if (model.Id == "full") { Console.WriteLine("SKIP optional 2B model"); continue; }
        throw new FileNotFoundException(model.Name);
    }
    foreach (string language in new[] { "zh", "en", "auto" })
    {
        var options = source with { Model = model.Id, Language = language };
        watch.Restart();
        string text = await VoiceStore.TranscribeAsync(options, language == "zh" ? zh : en, default);
        if (!(language == "zh" ? text.Contains("明天下午") && text.Contains("开会") :
            text.Contains("weather is beautiful", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"Unexpected transcription for {model.Id} / {language}");
        Console.WriteLine($"PASS {model.Id} {language} {watch.ElapsedMilliseconds} ms including verification and launch");
    }
}

if (args.Contains("--resume"))
{
    // Explicit network check, with a disposable partial file. Never change installed packs.
    var temp = Directory.CreateTempSubdirectory("Zephyr-下载-");
    try
    {
        foreach (var file in new[] { VoiceStore.Engine, VoiceStore.Models[1] })
        {
            string part = Path.Combine(temp.FullName, file.Name + ".part");
            using (var src = File.OpenRead(Path.Combine(packs, file.Name)))
            using (var dst = File.Create(part))
            {
                src.CopyTo(dst);
                dst.SetLength(file.Size - 1048576);
            }
            await VoiceStore.InstallAsync(temp.FullName, file, null, new Progress<double>(), CancellationToken.None);
            if (!VoiceStore.Installed(temp.FullName, file) || File.Exists(part)) throw new InvalidDataException();
            Console.WriteLine("PASS HTTPS resume + SHA256 " + file.Id);
        }
    }
    finally { temp.Delete(true); }
}

static byte[] Speak(string language, string phrase)
{
    dynamic voice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true)!)!;
    dynamic audio = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpMemoryStream", true)!)!;
    audio.Format.Type = 18; // SAFT16kHz16BitMono
    voice.AudioOutputStream = audio;
    voice.Voice = voice.GetVoices("Language=" + language, "").Item(0);
    voice.Speak(phrase, 0);
    byte[] pcm = audio.GetData();
    return Microphone.Wave(MemoryMarshal.Cast<byte, short>(pcm));
}
