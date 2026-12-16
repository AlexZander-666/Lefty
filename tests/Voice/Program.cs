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
var source = new VoiceOptions(packs, "qwen", "zh", false);
var zh = Speak("804", "明天下午三点开会。");
var en = Speak("409", "The weather is beautiful today.");
var watch = new Stopwatch();
var automatic = source with { Dual = true, Language = "auto" };
short[] reference = MemoryMarshal.Cast<byte, short>(zh.AsSpan(44)).ToArray();
async System.Threading.Tasks.Task CheckMandarin(short[] audio, string label)
{
    var wav = Microphone.Wave(audio);
    var original = wav.ToArray();
    string value = await VoiceStore.TranscribeAsync(automatic, wav, default);
    if (!value.Contains("明天下午") || !value.Contains("开会") || !wav.SequenceEqual(original))
        throw new InvalidDataException("Expected Mandarin, unchanged input: " + label);
    Console.WriteLine("PASS dual auto Mandarin " + label);
}
await CheckMandarin(reference.Select(v => (short)Math.Round(v * .001)).ToArray(), "very low level");
await CheckMandarin(reference, "normal");
await CheckMandarin(reference.Select((v, i) => (short)Math.Round(3800 +
    15000 * Math.Sin(2 * Math.PI * 5 * i / 16000) + .002 * v)).ToArray(), "DC offset and low-frequency interference");
foreach (short level in new short[] { 0, 12000 })
{
    var silence = Microphone.Wave(Enumerable.Repeat(level, 16000).ToArray());
    if (await VoiceStore.TranscribeAsync(automatic, silence, default) != "")
        throw new InvalidDataException("Expected no text for a constant signal");
}
Console.WriteLine("PASS silence and constant offset do not insert text");
if (VoiceSignal.Level(Enumerable.Repeat((short)12000, 1600).ToArray()) > .001 ||
    VoiceSignal.Level(reference) < .01 || !ReferenceEquals(VoiceSignal.Prepare(zh), zh))
    throw new InvalidDataException("Signal meter or normal audio changed unexpectedly");
var empty = Microphone.Wave(new short[1600]);
var weak = Microphone.Wave(reference.Select(v => (short)Math.Round(v * .001)).ToArray());
foreach (bool english in new[] { false, true })
{
    var cases = new[] { empty, weak, zh }.Select(wav => VoiceSignal.EmptyMessage(wav, "Fixture", english)).ToArray();
    if (cases.Distinct().Count() != 3 || cases.Any(message => !message.Contains("Fixture")))
        throw new InvalidDataException("No signal, low level and empty transcript must be distinct");
}
Console.WriteLine("PASS AC meter, ordinary audio passthrough and distinct bilingual diagnostics");
var pulse = new short[16000];
pulse[8000] = 100;
var click = Microphone.Wave(pulse);
if (VoiceSignal.Prepare(click).Length != 0 ||
    VoiceSignal.EmptyMessage(click, "Fixture", false) != VoiceSignal.EmptyMessage(empty, "Fixture", false))
    throw new InvalidDataException("An isolated click should not be treated as a speech recording");
Console.WriteLine("PASS single transient is ignored by both the recognizer and the diagnostic");
try
{
    await VoiceStore.TranscribeAsync(automatic, zh, new CancellationToken(true));
    throw new InvalidDataException("Cancelled transcription proceeded");
}
catch (OperationCanceledException) { Console.WriteLine("PASS pre-cancelled request"); }
if (args.Contains("--signal-only")) return;
foreach (var model in VoiceStore.Models)
{
    if (!VoiceStore.Installed(packs, model))
    {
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
    var temp = Directory.CreateTempSubdirectory("Lefty-下载-");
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
