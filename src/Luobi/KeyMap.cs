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
        new(Key.D3, Ctrl), new(Key.D4, Ctrl), new(Key.D5, Ctrl), new(Key.G, Ctrl), new(Key.S, Ctrl));
    internal static readonly Chord DefaultVoice = new(Key.A, Ctrl | ModifierKeys.Shift);
    public Chord? VoiceOverride { get; init; }
    // Keep an existing assignment from 1.2. The microphone remains available by mouse.
    internal Chord? Voice => VoiceOverride ?? (ExistingKeys().Contains(DefaultVoice) ? null : DefaultVoice);
    private Chord[] ExistingKeys() => new[] { Entry, Recent, Desk, Scan, Pick, Simulate, Save };

    // Existing custom maps remain readable. Prevent new global assignments from
    // swallowing workspace commands before their window receives the keystroke.
    internal static bool Reserved(Chord chord, int row) => chord.Modifiers == Ctrl &&
        (chord.Key == Key.E || ((row < 5 || row == 7) && chord.Key is Key.D or Key.B) ||
            (row == 7 && chord.Key is Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z));

    internal KeyMap UpgradeDefaults() => this == (Default with
    {
        Pick = new(Key.V, Ctrl | ModifierKeys.Alt), Simulate = new(Key.S, Ctrl | ModifierKeys.Alt)
    }) ? Default : this;

    [JsonIgnore]
    public bool Valid
    {
        get
        {
            var items = ExistingKeys();
            return items.All(x => x.Valid && x != new Chord(Key.E, Ctrl)) &&
                items.Distinct().Count() == items.Length &&
                (VoiceOverride is not { } key || (key.Valid && !Reserved(key, 7) && !items.Contains(key)));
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
