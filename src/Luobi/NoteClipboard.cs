using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Luobi;

// Explicit Save owns the replacement. Never use this path for asynchronously
// completed capture, OCR or dictation results.
internal static class NoteClipboard
{
    private const uint UnicodeText = 13;
    private const uint MoveableZeroed = 0x0002 | 0x0040;
    private static readonly int[] RetryDelays = [8, 16, 24, 32, 48, 64, 80];

    [DllImport("user32.dll")] private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern nint SetClipboardData(uint format, nint memory);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("kernel32.dll")] private static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint memory);

    internal static void SetText(nint owner, string text) =>
        Write(owner, text, OpenClipboard, EmptyClipboard, SetClipboardData, CloseClipboard, Thread.Sleep);

    internal static void Write(nint owner, string text, Func<nint, bool> open, Func<bool> empty,
        Func<uint, nint, nint> publish, Func<bool> close, Action<int> wait)
    {
        // OpenClipboard(NULL) cannot establish ownership after EmptyClipboard.
        if (owner == 0 || text.Length == 0 || text.Contains('\0')) throw new InvalidOperationException();
        nuint bytes = checked(((nuint)text.Length + 1) * sizeof(char));
        nint memory = GlobalAlloc(MoveableZeroed, bytes);
        if (memory == 0) throw new OutOfMemoryException();
        try
        {
            // Prepare all UTF-16 data including the trailing NUL before touching the clipboard.
            nint destination = GlobalLock(memory);
            if (destination == 0) throw new InvalidOperationException();
            try { Marshal.Copy(text.ToCharArray(), 0, destination, text.Length); }
            finally
            {
                if (!GlobalUnlock(memory) && Marshal.GetLastPInvokeError() != 0)
                    throw new InvalidOperationException();
            }

            // Retry only acquisition. No queued work can outlive Save or supersede a later copy.
            for (int attempt = 0; !open(owner); attempt++)
            {
                if (attempt == RetryDelays.Length) throw new InvalidOperationException();
                wait(RetryDelays[attempt]);
            }
            try
            {
                if (!empty() || publish(UnicodeText, memory) == 0) throw new InvalidOperationException();
                memory = 0; // Windows owns the movable allocation after successful publication.
            }
            finally { close(); }
        }
        finally { if (memory != 0) GlobalFree(memory); }
    }
}
