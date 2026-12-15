using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Luobi;

// Owned by the recording window on its dispatcher thread. Queue one bounded
// minute up front so a slow UI cannot drop blocks or extend a recording.
internal sealed class Microphone : IDisposable
{
    private const int Rate = 16000;
    private const int Block = Rate / 10;
    private const int Blocks = Rate * 60 / Block;
    private const uint Done = 1; // WHDR_DONE
    private static readonly int HeaderSize = Marshal.SizeOf<Header>();
    private readonly Header[] headers = new Header[Blocks];
    private readonly short[] samples = new short[Blocks * Block];
    private GCHandle audioPin, headerPin;
    private nint device;
    private int prepared, completed;

    private Microphone() { }

    internal static Microphone Start(VoiceInput selected)
    {
        var capture = new Microphone();
        try
        {
            var format = new WaveFormat
            {
                Tag = 1, Channels = 1, Rate = Rate, ByteRate = Rate * 2, Alignment = 2, Bits = 16
            };
            Check(waveInOpen(out var input, selected.DeviceId, ref format, 0, 0, 0));
            capture.device = input;
            if (selected.Id.Length != 0 && !VoiceInputs.Matches(input, selected.Id))
                throw new VoiceInputUnavailableException();
            capture.audioPin = GCHandle.Alloc(capture.samples, GCHandleType.Pinned);
            capture.headerPin = GCHandle.Alloc(capture.headers, GCHandleType.Pinned);
            for (int i = 0; i < Blocks; i++)
            {
                capture.headers[i].Data = capture.audioPin.AddrOfPinnedObject() + i * Block * 2;
                capture.headers[i].Length = Block * 2;
                Check(waveInPrepareHeader(input, capture.Pointer(i), HeaderSize));
                capture.prepared++;
                Check(waveInAddBuffer(input, capture.Pointer(i), HeaderSize));
            }
            Check(waveInStart(input));
            return capture;
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    private nint Pointer(int index) => headerPin.AddrOfPinnedObject() + index * HeaderSize;

    internal double Level
    {
        get
        {
            if (device == 0) return 0;
            while (completed < Blocks && (Volatile.Read(ref headers[completed].Flags) & Done) != 0)
                completed++;
            return completed == 0 ? 0 : VoiceSignal.Level(samples.AsSpan((completed - 1) * Block, Block));
        }
    }

    internal static double Peak(ReadOnlySpan<short> block)
    {
        int peak = 0;
        foreach (short value in block) peak = Math.Max(peak, Math.Abs((int)value));
        return peak / 32768d;
    }

    internal byte[] Stop()
    {
        ObjectDisposedException.ThrowIf(device == 0, this);
        try
        {
            // Reset returns even a partially filled last block to the application.
            Check(waveInReset(device));
            int count = 0;
            for (int i = 0; i < Blocks; i++)
            {
                int length = Math.Min(Block, (int)(headers[i].Recorded / 2));
                if (length == 0) break;
                if (count != i * Block) Array.Copy(samples, i * Block, samples, count, length);
                count += length;
            }
            return Wave(samples.AsSpan(0, count));
        }
        finally { Dispose(); }
    }

    internal static byte[] Wave(ReadOnlySpan<short> pcm)
    {
        if (pcm.Length < Block) return Array.Empty<byte>();
        var data = MemoryMarshal.AsBytes(pcm);
        var wave = new byte[data.Length + 44];
        using var writer = new BinaryWriter(new MemoryStream(wave));
        writer.Write("RIFF"u8);
        writer.Write(36 + data.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(data.Length);
        writer.Write(data);
        return wave;
    }

    public void Dispose()
    {
        if (device == 0) return;
        waveInReset(device);
        bool released = true;
        for (int i = 0; i < prepared; i++)
            released &= waveInUnprepareHeader(device, Pointer(i), HeaderSize) == 0;
        // Never unpin memory while a failing driver may still own a buffer.
        if (waveInClose(device) != 0 && !released) return;
        device = 0;
        Array.Clear(samples);
        if (headerPin.IsAllocated) headerPin.Free();
        if (audioPin.IsAllocated) audioPin.Free();
    }

    private static void Check(uint status)
    {
        if (status != 0) throw new InvalidOperationException("Microphone unavailable.");
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Rate, ByteRate;
        public ushort Alignment, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Length, Recorded;
        public nuint User;
        public uint Flags, Loops;
        public nint Next;
        public nuint Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInOpen(out nint input, uint id, ref WaveFormat format, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")]
    private static extern uint waveInPrepareHeader(nint input, nint header, int size);
    [DllImport("winmm.dll")]
    private static extern uint waveInAddBuffer(nint input, nint header, int size);
    [DllImport("winmm.dll")]
    private static extern uint waveInStart(nint input);
    [DllImport("winmm.dll")]
    private static extern uint waveInReset(nint input);
    [DllImport("winmm.dll")]
    private static extern uint waveInUnprepareHeader(nint input, nint header, int size);
    [DllImport("winmm.dll")]
    private static extern uint waveInClose(nint input);
}
