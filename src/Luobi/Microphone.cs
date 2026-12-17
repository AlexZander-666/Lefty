using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal interface IVoiceRecording : IDisposable
{
    double Level { get; }
    byte[] Stop();
}

// Queue the selected duration before starting. A busy dispatcher cannot
// extend the recording, and no file is used to buffer the audio.
internal sealed class Microphone : IVoiceRecording
{
    private const int Rate = 16000;
    private const int Block = Rate / 10;
    private const uint Done = 1; // WHDR_DONE
    private static readonly int HeaderSize = Marshal.SizeOf<Header>();
    private readonly Header[] headers;
    private readonly short[] samples;
    private GCHandle audioPin, headerPin;
    private nint device;
    private int prepared, completed;
    private bool reset;

    private Microphone(int seconds)
    {
        if (!VoiceOptions.Limits.Contains(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        samples = new short[seconds * Rate];
        headers = new Header[samples.Length / Block];
    }

    // Preparing up to 3,000 WinMM buffers runs off the UI thread. The caller
    // must recheck the original window and selection before starting capture.
    internal static Microphone Prepare(VoiceInput selected, int seconds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var capture = new Microphone(seconds);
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
            for (int i = 0; i < capture.headers.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                capture.headers[i].Data = capture.audioPin.AddrOfPinnedObject() + i * Block * 2;
                capture.headers[i].Length = Block * 2;
                Check(waveInPrepareHeader(input, capture.Pointer(i), HeaderSize));
                capture.prepared++;
                Check(waveInAddBuffer(input, capture.Pointer(i), HeaderSize));
            }
            return capture;
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    internal void Start() => Check(waveInStart(device));

    private nint Pointer(int index) => headerPin.AddrOfPinnedObject() + index * HeaderSize;

    public double Level
    {
        get
        {
            if (device == 0) return 0;
            while (completed < headers.Length && (Volatile.Read(ref headers[completed].Flags) & Done) != 0)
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

    public byte[] Stop()
    {
        ObjectDisposedException.ThrowIf(device == 0, this);
        // Reset returns even a partially filled last block to the application.
        Check(waveInReset(device));
        reset = true;
        int count = 0;
        for (int i = 0; i < headers.Length; i++)
        {
            int length = Math.Min(Block, (int)(headers[i].Recorded / 2));
            if (length == 0) break;
            if (count != i * Block) Array.Copy(samples, i * Block, samples, count, length);
            count += length;
        }
        return Wave(samples.AsSpan(0, count));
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
        var input = Interlocked.Exchange(ref device, 0);
        if (input == 0) return;
        // Stop acquisition before returning to the UI. A long recording has
        // up to 3,000 headers to unprepare, all owned by this instance.
        if (!reset) waveInReset(input);
        if (Thread.CurrentThread.IsThreadPoolThread) ReleaseBuffers(input);
        else _ = Task.Run(() => ReleaseBuffers(input));
    }

    private void ReleaseBuffers(nint input)
    {
        bool released = true;
        for (int i = 0; i < prepared; i++)
            released &= waveInUnprepareHeader(input, Pointer(i), HeaderSize) == 0;
        // Never unpin memory while a failing driver may still own a buffer.
        if (waveInClose(input) != 0 && !released) return;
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
