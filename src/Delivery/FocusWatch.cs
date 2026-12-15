using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Luobi.Delivery;

// Inactive GUI threads can report both hwndActive and hwndFocus as zero. Remember
// intervening field changes, without subscribing to keyboard input or other apps.
internal sealed class FocusWatch : IDisposable
{
    private delegate void WinEvent(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(
        uint min, uint max, nint module, WinEvent callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint handle);

    private static readonly Lazy<Dispatcher> Pump = new(StartPump);
    private static readonly Dictionary<nint, WeakReference<FocusWatch>> Watches = new();
    private static readonly WinEvent Callback = OnEvent;
    private readonly nint field;
    private nint handle;
    private bool changed;

    private static Dispatcher StartPump()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Luobi target focus" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }

    internal FocusWatch(uint pid, uint tid, nint field)
    {
        this.field = field;
        if (pid == 0 || tid == 0) throw new InvalidOperationException();
        Pump.Value.Invoke(() =>
        {
            const uint focusEvent = 0x8005;
            handle = SetWinEventHook(focusEvent, focusEvent, 0, Callback, pid, tid, 0);
            if (handle == 0) throw new InvalidOperationException();
            Watches.Add(handle, new(this));
        });
    }

    private static void OnEvent(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (Watches.TryGetValue(hook, out var reference) && reference.TryGetTarget(out var watch)
            && hwnd != watch.field) watch.changed = true;
    }

    internal bool Changed => Pump.Value.Invoke(() => changed || handle == 0, DispatcherPriority.Background);

    private void Release()
    {
        if (handle == 0) return;
        Watches.Remove(handle);
        UnhookWinEvent(handle);
        handle = 0;
    }

    public void Dispose()
    {
        Pump.Value.Invoke(Release);
        GC.SuppressFinalize(this);
    }

    ~FocusWatch()
    {
        if (handle != 0) Pump.Value.BeginInvoke(Release);
    }
}
