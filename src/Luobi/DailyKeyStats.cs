using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace Luobi;

// One per desktop session. Only the two editor event handlers feed this counter.
// The key, text, sequence and individual event times never enter the counter.
internal sealed class DailyKeyStats : IDisposable
{
    private sealed record State(DateOnly Day, long Count, bool Enabled);
    private readonly object gate = new();
    private readonly object writes = new();
    private readonly string? file;
    private readonly Func<DateOnly> today;
    private readonly TimeSpan delay;
    private readonly Timer? writer;
    private DateOnly day;
    private long count;
    private State? checkpoint;
    private bool enabled = true, queued, dirty, closed, pausePending;

    // A null path is an entirely in-memory session, including all desktop self-tests.
    internal DailyKeyStats(string? path = null, Func<DateOnly>? today = null, TimeSpan? delay = null)
    {
        this.today = today ?? (() => DateOnly.FromDateTime(DateTime.Today));
        this.delay = delay ?? TimeSpan.FromSeconds(5);
        day = this.today();
        if (path == null) return;
        file = path;
        writer = new Timer(_ => WritePending(null), null, Timeout.Infinite, Timeout.Infinite);
        try
        {
            if (Read(path) is not { } state) return;
            checkpoint = state;
            enabled = state.Enabled;
            if (state.Day == day) count = state.Count;
            else QueueWrite();
        }
        catch (Exception e) when (StorageError(e) || e is JsonException or InvalidDataException)
        {
            // A corrupt or unreadable preference might represent an explicit pause.
            enabled = false;
        }
    }

    private static State? Read(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > 1024 || JsonSerializer.Deserialize<State>(stream) is not { Count: >= 0 } state ||
                state.Day == default) throw new InvalidDataException();
            return state;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    internal long Today
    {
        get { lock (gate) { if (!closed) CheckDay(); return count; } }
    }

    internal bool Enabled
    {
        get { lock (gate) return enabled; }
        set => SetEnabled(value);
    }

    internal bool SetEnabled(bool value) => WritePending(value);

    internal void Record(bool isRepeat)
    {
        if (isRepeat) return;
        lock (gate)
        {
            if (closed || !enabled) return;
            CheckDay();
            if (count == long.MaxValue) return;
            count++;
            QueueWrite();
        }
    }

    private void CheckDay()
    {
        var current = today();
        if (current == day) return;
        day = current;
        count = 0;
        QueueWrite();
    }

    private void QueueWrite()
    {
        if (writer == null) return;
        dirty = true;
        if (queued) return;
        queued = true;
        writer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    // Serialize the timer and explicit preferences before taking snapshots, so
    // an old checkpoint can never overwrite a newer pause. Record only uses gate.
    private bool WritePending(bool? preference)
    {
        lock (writes)
        {
            State snapshot;
            lock (gate)
            {
                if (closed) return false;
                CheckDay();
                if (preference.HasValue)
                {
                    if (!preference.Value) { enabled = false; pausePending = true; }
                }
                else
                {
                    queued = false;
                    if (!dirty) return true;
                }
                snapshot = new(day, count, preference ?? enabled);
                dirty = false;
            }
            bool saved = Save(snapshot, preference);
            lock (gate)
            {
                if (saved) pausePending = false;
                if (preference.HasValue) enabled = saved && preference.Value;
                if (!saved)
                {
                    dirty = true;
                    if (!closed && preference.HasValue) QueueWrite(); // One delayed retry, then retry on shutdown.
                }
            }
            return saved;
        }
    }

    private static bool StorageError(Exception error) => error is IOException or UnauthorizedAccessException
        or System.Security.SecurityException or NotSupportedException or ArgumentException;

    private bool Save(State snapshot, bool? preference = null) => file == null ||
        SettingsWriter.TryWrite(file, () => MergeAndSave(file, snapshot, preference ?? (pausePending ? false : null)));

    private static long Add(long total, long delta) => total + Math.Clamp(delta, 0, long.MaxValue - total);

    private bool MergeAndSave(string path, State snapshot, bool? preference)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            State? previous;
            try { previous = Read(path); }
            catch (Exception e) when (preference.HasValue && e is JsonException or InvalidDataException)
            {
                previous = null; // Only an explicit preference may repair a damaged file.
            }
            if (snapshot.Day != today()) return false;
            // Add only events since this copy's last successful write. If a
            // different copy paused, discard any ambiguous pending events.
            long delta = snapshot.Count - (checkpoint?.Day == snapshot.Day ? checkpoint.Count : 0);
            long total = previous?.Day == snapshot.Day ? previous.Count : 0;
            var state = new State(snapshot.Day, Add(total, previous?.Enabled == false ? 0 : delta),
                preference ?? previous?.Enabled ?? snapshot.Enabled);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(state));
            File.Move(temp, path, overwrite: true);
            checkpoint = state;
            lock (gate)
            {
                // Record may have run while the disk write was in progress.
                if (day == snapshot.Day) count = Add(state.Count, state.Enabled ? count - snapshot.Count : 0);
                if (!state.Enabled) enabled = false;
            }
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            lock (gate) enabled = false;
            return false;
        }
        catch (Exception e) when (StorageError(e))
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (StorageError(cleanup)) { }
            return false;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (closed) return;
            CheckDay();
            closed = true;
        }
        if (writer == null) return;
        writer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        lock (writes)
            if (dirty) Save(new(day, count, enabled));
    }
}
