using System;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Dsp;

namespace Luobi;

// The only input here is Microphone.Wave's 16 kHz, mono, signed PCM envelope.
// The meter reports signal level, not evidence that a person spoke.
internal static class VoiceSignal
{
    private const int Rate = 16000;

    private sealed class LowCut
    {
        private readonly BiQuadFilter first = BiQuadFilter.HighPassFilter(Rate, 85, .707f);
        private readonly BiQuadFilter second = BiQuadFilter.HighPassFilter(Rate, 85, .707f);

        internal LowCut(short initial)
        {
            // A constant input must not make the meter jump at each block boundary.
            for (int i = 0; i < 512; i++) Filter(initial);
        }

        internal float Filter(short sample) => second.Transform(first.Transform(sample));
    }

    private readonly record struct Analysis(double Raw, double Energy, double Peak, int Active)
    {
        // A lone click can have a high peak. Require 10 ms of nontrivial
        // samples across the clip, without gating quiet words individually.
        internal bool Usable => Peak >= 4 && Active >= Rate / 100;
    }

    private static Analysis Analyze(ReadOnlySpan<short> samples)
    {
        if (samples.IsEmpty) return default;
        var filter = new LowCut(samples[0]);
        double raw = 0, energy = 0, peak = 0;
        int active = 0;
        foreach (short sample in samples)
        {
            double value = filter.Filter(sample);
            raw += (double)sample * sample;
            energy += value * value;
            peak = Math.Max(peak, Math.Abs(value));
            if (Math.Abs(value) >= 2) active++;
        }
        return new(raw, energy, peak, active);
    }

    internal static double Level(ReadOnlySpan<short> samples) => samples.IsEmpty ? 0 :
        Math.Min(1, Math.Sqrt(Analyze(samples).Energy / samples.Length) / 8192);

    internal static string EmptyMessage(byte[] wav, string input, bool english)
    {
        if (string.IsNullOrWhiteSpace(input)) input = english ? "Microphone" : "麦克风";
        var pcm = wav.Length > 44 ? MemoryMarshal.Cast<byte, short>(wav.AsSpan(44)) : Span<short>.Empty;
        var signal = Analyze(pcm);
        if (!signal.Usable)
            return english ? $"No usable input from {input}. Check mute and Voice settings." :
                $"「{input}」没有有效信号。请检查静音和语音输入设置。";
        if (signal.Peak < 33)
            return english ? $"{input} is very quiet. Check the input volume." :
                $"「{input}」音量过低。请检查输入音量。";
        return english ? $"Signal from {input}, but no text. Check the microphone and language in Voice settings." :
            $"「{input}」有信号，但没有转写出文字。请在语音输入设置中核对麦克风和语言。";
    }

    internal static byte[] Prepare(byte[] wav)
    {
        if (wav.Length <= 44 || wav.Length > 60 * Rate * 2 + 44 || (wav.Length & 1) != 0)
            throw new InvalidDataException();
        var samples = MemoryMarshal.Cast<byte, short>(wav.AsSpan(44));
        var signal = Analyze(samples);
        // Do not turn digital silence or a constant offset into a transcript.
        if (!signal.Usable) return [];
        // Preserve ordinary recordings byte for byte. Only condition faint
        // signals or captures whose energy is dominated by low frequencies.
        double peak = signal.Peak;
        if (peak >= 1024 && signal.Energy >= signal.Raw * .25) return wav;
        double scale = peak < 1024 ? Math.Min(32, 6000 / peak) : Math.Min(1, 32760 / peak);
        var result = new byte[wav.Length];
        wav.AsSpan(0, 44).CopyTo(result);
        var target = MemoryMarshal.Cast<byte, short>(result.AsSpan(44));
        var filter = new LowCut(samples[0]);
        for (int i = 0; i < samples.Length; i++)
            target[i] = (short)Math.Clamp(Math.Round(filter.Filter(samples[i]) * scale), short.MinValue, short.MaxValue);
        return result;
    }
}
