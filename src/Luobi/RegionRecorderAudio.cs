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
    private CancellationTokenRegistration stopCapture;
    internal string Name { get; } = "Lefty-" + Guid.NewGuid().ToString("N");

    internal RegionRecorderAudio()
    {
        pipe = new NamedPipeServerStream(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    internal void Start(bool system, bool mic, CancellationToken stop)
    {
        if (!system && !mic) throw new InvalidOperationException();
        stop.ThrowIfCancellationRequested();
        first = system ? new WasapiLoopbackCapture() : new WasapiCapture();
        primary = Listen(first, stop);
        if (system && mic)
        {
            stop.ThrowIfCancellationRequested();
            second = new WasapiCapture();
            secondary = Listen(second, stop);
        }
        // Stop the devices on the user's signal. The pipe has a separate
        // lifetime so FFmpeg can drain queued sound and finalize the MP4.
        stopCapture = stop.Register(() =>
        {
            Stop(first);
            Stop(second);
        });
    }

    private static void Stop(WasapiCapture? source)
    {
        try { source?.StopRecording(); }
        catch (Exception) { /* The sample gate is already closed. Dispose still releases the endpoint. */ }
    }

    internal static void Enqueue(BufferedWaveProvider buffer, byte[] samples, int count, CancellationToken stop)
    {
        if (!stop.IsCancellationRequested) buffer.AddSamples(samples, 0, count);
    }

    private BufferedWaveProvider Listen(WasapiCapture source, CancellationToken stop)
    {
        source.WaveFormat = new WaveFormat(48000, 16, 2);
        var buffer = new BufferedWaveProvider(source.WaveFormat, TimeSpan.FromSeconds(2)) { ReadFully = true };
        source.DataAvailable += (_, e) =>
        {
            try { Enqueue(buffer, e.Buffer, e.BytesRecorded, stop); }
            catch (InvalidOperationException) { failed = true; }
        };
        source.RecordingStopped += (_, e) => { if (!stop.IsCancellationRequested && e.Exception != null) failed = true; };
        stop.ThrowIfCancellationRequested();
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
        stopCapture.Dispose();
        pipe.Dispose();
        try { first?.Dispose(); }
        finally { second?.Dispose(); }
    }
}
