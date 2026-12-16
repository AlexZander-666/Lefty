using System;

namespace Luobi;

internal static partial class Checks
{
    internal static void VoiceInputChecks()
    {
        // Synthetic endpoints only. Do not open, enumerate or sample microphones.
        VoiceInput[] original = [new("one", "Microphone", 0), new("two", "Microphone", 1)];
        VoiceInput[] reordered = [new("two", "Microphone", 0), new("one", "Microphone", 1)];
        Expect(VoiceInputs.Select(original, null, 0) == new VoiceInput("", "Microphone", uint.MaxValue) &&
            VoiceInputs.Select([], "", uint.MaxValue) == new VoiceInput("", "", uint.MaxValue),
            "system input remains the mapper even if no preferred name is available");
        Expect(VoiceInputs.Select(original, "two", 0).DeviceId == 1 &&
            VoiceInputs.Select(reordered, "two", 1).DeviceId == 0,
            "dictation follows the endpoint ID across device reordering and duplicate names");
        static bool Rejects(VoiceInput[] inputs, string id)
        {
            try { VoiceInputs.Select(inputs, id, 0); return false; }
            catch (VoiceInputUnavailableException) { return true; }
        }
        Expect(Rejects([original[0]], "two") && Rejects([], "two") && Rejects(original, " ") &&
            Rejects([original[0], original[0] with { DeviceId = 1 }], "one"),
            "missing and ambiguous inputs never switch to the system microphone");
        Expect(!VoiceInputs.Matches(0, "two") && !VoiceInputs.SameEndpoint(null, "two") &&
            !VoiceInputs.SameEndpoint("one", "two") && VoiceInputs.SameEndpoint("two", "two"),
            "dictation rejects an invalid handle or a changed endpoint before recording");
    }
}
