using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace Luobi;

internal readonly record struct Chord(Key Key, ModifierKeys Modifiers)
{
    [JsonIgnore]
    public bool Valid => Key is >= Key.D0 and <= Key.D9 or >= Key.A and <= Key.Z
        && (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0
        && (Modifiers & ~(ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)) == 0;

    internal bool Register(nint hwnd, int id) => Valid &&
        Native.RegisterHotKey(hwnd, id, (uint)Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(Key));

    public override string ToString() =>
        (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
        (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
        (Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
        (Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString());
}

internal sealed record KeyMap(Chord Entry, Chord Recent, Chord Desk, Chord Scan, Chord Pick, Chord Simulate, Chord Save)
{
    private const ModifierKeys Ctrl = ModifierKeys.Control;
    public static KeyMap Default { get; } = new(new(Key.D1, Ctrl), new(Key.D2, Ctrl),
        new(Key.D3, Ctrl), new(Key.D4, Ctrl), new(Key.V, Ctrl | ModifierKeys.Alt),
        new(Key.S, Ctrl | ModifierKeys.Alt), new(Key.S, Ctrl));
    public static KeyMap Alternate { get; } = Default with
    {
        Entry = new(Key.D4, Ctrl), Recent = new(Key.D5, Ctrl),
        Desk = new(Key.Q, Ctrl | ModifierKeys.Alt), Scan = new(Key.E, Ctrl | ModifierKeys.Alt)
    };

    [JsonIgnore]
    public bool Valid
    {
        get
        {
            Chord[] items = { Entry, Recent, Desk, Scan, Pick, Simulate, Save };
            return items.All(x => x.Valid && x != new Chord(Key.E, Ctrl)) &&
                items.Distinct().Count() == items.Length;
        }
    }

    internal IEnumerable<(int Id, Chord Hotkey)> Global()
    {
        yield return (100, Entry);
        yield return (101, Recent);
        yield return ('L', Desk);
        yield return ('O', Scan);
        yield return ('V', Pick);
    }
}
