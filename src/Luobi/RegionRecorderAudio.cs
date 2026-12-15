using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Luobi;

// Capture only the endpoints explicitly selected in this recording session.
// The default output sends no packets while idle, so feed clocked PCM blocks
// (including silence) instead of concatenating callbacks and losing AV sync.
internal sealed class RegionRecorderAudio : IDisposable
{
    private readonly NamedPipeServerStream pipe;
    private WasapiCapture? first, second;
    private BufferedWaveProvider? primary, secondary;
    private volatile bool failed;
    internal string Name { get; } = "Zephyr-" + Guid.NewGuid().ToString("N");

    internal RegionRecorderAudio()
    {
        pipe = new NamedPipeServerStream(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    internal void Start(bool system, bool mic)
    {
        if (!system && !mic) throw new InvalidOperationException();
        first = system ? new WasapiLoopbackCapture() : new WasapiCapture();
        primary = Listen(first);
        if (system && mic)
        {
            second = new WasapiCapture();
            secondary = Listen(second);
        }
    }

    private BufferedWaveProvider Listen(WasapiCapture source)
    {
        source.WaveFormat = new WaveFormat(48000, 16, 2);
        var buffer = new BufferedWaveProvider(source.WaveFormat, TimeSpan.FromSeconds(2)) { ReadFully = true };
        source.DataAvailable += (_, e) =>
        {
            try { buffer.AddSamples(e.Buffer, 0, e.BytesRecorded); }
            catch (InvalidOperationException) { failed = true; }
        };
        source.RecordingStopped += (_, e) => failed |= e.Exception != null;
        source.StartRecording();
        return buffer;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint id);

    internal async Task FeedAsync(int processId, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(TimeSpan.FromSeconds(6));
        await pipe.WaitForConnectionAsync(wait.Token).ConfigureAwait(false);
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint client) || client != processId)
            throw new IOException();
        primary?.ClearBuffer();
        secondary?.ClearBuffer();
        var block = new byte[48000 * 4 / 50]; // 20 ms
        var temp = new byte[block.Length];
        var clock = Stopwatch.StartNew();
        for (int frame = 0; ; frame++)
        {
            int remaining = 70 + frame * 20 - (int)clock.ElapsedMilliseconds;
            if (remaining > 0) await Task.Delay(remaining, token).ConfigureAwait(false);
            if (failed || remaining < -2000) throw new IOException();
            Mix(primary, secondary, block, temp);
            await pipe.WriteAsync(block, token).ConfigureAwait(false);
        }
    }

    internal static void Mix(BufferedWaveProvider? first, BufferedWaveProvider? second, byte[] output, byte[] scratch)
    {
        first?.Read(output, 0, output.Length);
        if (second == null) return;
        second.Read(scratch, 0, scratch.Length);
        var a = MemoryMarshal.Cast<byte, short>(output);
        var b = MemoryMarshal.Cast<byte, short>(scratch);
        for (int i = 0; i < a.Length; i++) a[i] = (short)((a[i] + b[i]) / 2);
    }

    public void Dispose()
    {
        pipe.Dispose();
        try { first?.Dispose(); }
        finally { second?.Dispose(); }
    }
}
