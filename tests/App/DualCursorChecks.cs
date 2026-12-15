using System.Diagnostics;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    // Use only the verified receiver. Feed the button transitions directly so
    // these checks neither move the user's mouse nor send input to the desktop.
    private static async Task DualCursorChecks(Desk panel, Process child, nint window)
    {
        VerifyFixture(child, window);
        var cursor = panel.followTimer;
        const ushort down = 1, up = 2;
        panel.Editor.Select(1, 2);
        cursor.FollowMouse(down, window);
        cursor.FollowMouse(up, window);
        cursor.FollowMouse(down, window);
        await Task.Delay(165);
        Expect(!await cursor.CheckFollowClick() && Native.GetForegroundWindow() == window,
            "a new press cancels the prior release during a selection");

        // A complete click can arrive between two 35 ms timer ticks. The
        // receiver has not called AllowSetForegroundWindow for this first run.
        cursor.FollowMouse(up, window);
        cursor.FollowMouse(down, window);
        cursor.FollowMouse(up, window);
        await Task.Delay(165);
        Expect(await cursor.CheckFollowClick() && Native.GetForegroundWindow() == panel.Handle() &&
            panel.Editor.IsKeyboardFocused && panel.Editor.SelectionStart == 1 && panel.Editor.SelectionLength == 2,
            "short reference click restores keyboard and draft selection without a receiver grant");
        await FocusReceiver(child, window, "button", "same reference window ready");
        Expect(await panel.ResumeAfterClick(window) && panel.Editor.IsKeyboardFocused,
            "keyboard returns to draft after reading");
        await FocusReceiver(child, window, "readonly", "read-only reference text ready");
        Expect(await panel.ResumeAfterClick(window) && panel.Editor.IsKeyboardFocused,
            "explicitly read-only reference text permits a return to the draft");
        cursor.FollowMouse(down, window);
        cursor.FollowMouse(up, window);
        await Task.Delay(165);
        Expect(!await cursor.CheckFollowClick() && !cursor.IsEnabled && panel.Editor.IsKeyboardFocused,
            "foreground changes between release and inspection discard the stale click");
        panel.FollowClick(null, null);
    }
}
