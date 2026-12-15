using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace Luobi;

internal readonly record struct Chord(Key Key, ModifierKeys Modifiers)
{
    [JsonIgnore]
    public bool Valid => Key is >= Key.D0 and <= Key.D9 or >= Key.A and <= Key.Z or
            >= Key.NumPad0 and <= Key.NumPad9 or >= Key.F1 and <= Key.F11 or >= Key.F13 and <= Key.F24
        && (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0
        && (Modifiers & ~(ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)) == 0
        && !(Key == Key.F4 && Modifiers == ModifierKeys.Alt);

    internal bool Register(nint hwnd, int id) => Valid &&
        Native.RegisterHotKey(hwnd, id, (uint)Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(Key));

    public override string ToString() => this == default ? "" :
        (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
        (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
        (Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
        (Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString());
}

internal sealed record KeyMap(Chord Entry, Chord Recent, Chord Desk, Chord Scan, Chord Pick, Chord Simulate, Chord Save)
{
    private const ModifierKeys Ctrl = ModifierKeys.Control;
    public static KeyMap Default { get; } = new(new(Key.D1, Ctrl), new(Key.D2, Ctrl),
        new(Key.D3, Ctrl), new(Key.D4, Ctrl), new(Key.Q, Ctrl), new(Key.F, Ctrl), new(Key.S, Ctrl));
    internal static readonly Chord DefaultVoice = new(Key.W, Ctrl);
    public Chord? VoiceOverride { get; init; }
    // Older releases store the first eight keys directly. For these actions only,
    // Bindings contains additional keys. An explicit empty chord clears a primary.
    public Dictionary<Feature, Chord[]>? Bindings { get; init; }
    public Feature[]? Favorites { get; init; }
    // The user can move unpinned icons without selecting them for "Remove unused".
    public Feature[]? HomeOrder { get; init; }
    public Feature[]? HeaderOrder { get; init; }
    public bool Removed { get; init; }
    private Feature[] StoredPins => Favorites ?? Features.Defaults;
    internal Feature[] Pins => StoredPins.Any(f => !Features.Available(f))
        ? StoredPins.Where(Features.Available).ToArray() : StoredPins;
    internal bool Enabled(Feature f) => Features.Available(f) && (!Removed || StoredPins.Contains(f));
    internal KeyMap WithPins(Feature[] pins)
    {
        // Preserve dormant tools when editing the active favorites.
        var stored = pins.ToList();
        var previous = StoredPins;
        for (int i = 0; i < previous.Length; i++)
            if (!Features.Available(previous[i]) && !stored.Contains(previous[i]))
                stored.Insert(Math.Min(i, stored.Count), previous[i]);
        return this with { Favorites = stored.ToArray() };
    }
    internal KeyMap WithRemoval(bool remove) => this with { Removed = remove };
    internal KeyMap ChangePin(Feature feature, bool selected)
    {
        var pins = Pins.ToList();
        void Set(Feature f)
        {
            if (!selected) pins.Remove(f);
            else if (!pins.Contains(f)) pins.Add(f);
        }
        Set(feature);
        if (feature is Feature.Pick or Feature.Deliver) { Set(Feature.Pick); Set(Feature.Deliver); }
        if (feature is Feature.StartTyping or Feature.Simulate) { Set(Feature.StartTyping); Set(Feature.Simulate); }
        if (selected && feature is Feature.CopyNote or Feature.ClearRecent) Set(Feature.Recent);
        if (!selected && feature == Feature.Recent) { Set(Feature.CopyNote); Set(Feature.ClearRecent); }
        if (selected && Features.IsCapture(feature) && !pins.Any(f =>
            f is Feature.Scan or Feature.Scroll))
            Set(Feature.Scan);
        if (!selected && !pins.Any(f => f is Feature.Scan or Feature.Scroll))
            pins.RemoveAll(Features.IsCapture);
        return WithPins(pins.ToArray());
    }
    private bool LegacyUses(Chord c) => Entry == c || Recent == c || Desk == c || Scan == c ||
        Simulate == c || Save == c;
    internal Chord? Voice => VoiceOverride is { } value ? (value == default ? null : value)
        : LegacyUses(DefaultVoice) ? null : DefaultVoice;

    internal string Hint(Feature f) => Enabled(f) ? string.Join(" / ", KeysFor(f).Select(k => k.ToString())) : "";

    internal Chord[] KeysFor(Feature f)
    {
        var keys = Bindings?.GetValueOrDefault(f);
        if (f > Feature.Voice && keys != null) return keys;
        Chord first = f switch
        {
            Feature.Entry => Entry, Feature.Recent => Recent, Feature.Desk => Desk, Feature.Scan => Scan,
            Feature.Pick => Pick, Feature.Simulate => Simulate, Feature.Save => Save, Feature.Voice => Voice ?? default,
            Feature.Appearance => new(Key.R, Ctrl), Feature.Deliver => new(Key.D, Ctrl), _ => default
        };
        if (first == default) return [];
        return keys == null ? [first] : [first, ..keys];
    }

    internal KeyMap WithKeys(Feature f, Chord[] keys)
    {
        var first = keys.FirstOrDefault();
        // Freeze the effective voice key before changing a legacy assignment.
        var map = this with { VoiceOverride = Voice ?? default(Chord) };
        map = f switch
        {
            Feature.Entry => map with { Entry = first }, Feature.Recent => map with { Recent = first },
            Feature.Desk => map with { Desk = first }, Feature.Scan => map with { Scan = first },
            Feature.Pick => map with { Pick = first }, Feature.Simulate => map with { Simulate = first },
            Feature.Save => map with { Save = first }, Feature.Voice => map with { VoiceOverride = first },
            _ => map
        };
        var bindings = Bindings == null ? new Dictionary<Feature, Chord[]>() : new(Bindings);
        if (f <= Feature.Voice && keys.Length <= 1) bindings.Remove(f);
        else bindings[f] = f <= Feature.Voice ? keys[1..] : keys.ToArray();
        return map with { Bindings = bindings.Count == 0 ? null : bindings };
    }

    internal static bool Reserved(Chord c, Feature _) => c.Modifiers == Ctrl &&
        c.Key is Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z;

    internal KeyMap UpgradeDefaults()
    {
        if (this == (Default with { Pick = new(Key.V, Ctrl | ModifierKeys.Alt), Simulate = new(Key.S, Ctrl | ModifierKeys.Alt) }) ||
            this == (Default with { Pick = new(Key.D5, Ctrl), Simulate = new(Key.G, Ctrl) }))
            return Default;
        var result = this;
        if (Bindings == null)
        {
            foreach (var f in Features.All.TakeWhile(f => f <= Feature.Voice))
                if (KeysFor(f).Any(k => Reserved(k, f))) result = result.WithKeys(f, []);
            if (LegacyUses(new(Key.R, Ctrl)) || Voice == new Chord(Key.R, Ctrl))
                result = result.WithKeys(Feature.Appearance, LegacyUses(new(Key.B, Ctrl)) ? [] : [new(Key.B, Ctrl)]);
        }
        return result;
    }

    internal Chord? Conflict()
    {
        var seen = new Dictionary<Chord, KeyScope>();
        foreach (var f in Features.All)
        {
            if (!Enabled(f)) continue;
            var scope = Features.Context(f);
            foreach (var chord in KeysFor(f))
            {
                var previous = seen.GetValueOrDefault(chord);
                if ((previous & scope) != 0) return chord;
                seen[chord] = scope | previous;
            }
        }
        return null;
    }

    [JsonIgnore]
    public bool Valid => StoredPins.All(f => Enum.IsDefined(f)) && StoredPins.Distinct().Count() == StoredPins.Length &&
        (Bindings == null || Bindings.All(pair => Enum.IsDefined(pair.Key) && pair.Value != null &&
            (pair.Key > Feature.Voice || KeysFor(pair.Key).Length == pair.Value.Length + 1))) &&
        Features.All.All(f => KeysFor(f).All(c => c.Valid && !Reserved(c, f))) && Conflict() == null;

    internal Dictionary<Chord, Feature> Local(KeyScope context)
    {
        var commands = new Dictionary<Chord, Feature>();
        foreach (var f in Features.All)
        {
            var scope = Features.Context(f);
            if (!Enabled(f) || scope is KeyScope.Global or KeyScope.Confirm || (scope & context) == 0) continue;
            foreach (var key in KeysFor(f)) commands[key] = f;
        }
        return commands;
    }

    internal IEnumerable<(int Id, Chord Hotkey, Feature Action)> Registrations()
    {
        int extra = 200;
        foreach (var f in Features.All)
        {
            if (!Enabled(f) || Features.Context(f) != KeyScope.Global) continue;
            int primary = f switch
            {
                Feature.Entry => 100, Feature.Recent => 101, Feature.Desk => 'L',
                Feature.Scan => 'O', Feature.Pick => 'V', _ => 0
            };
            foreach (var chord in KeysFor(f))
            {
                yield return (primary == 0 ? extra++ : primary, chord, f);
                primary = 0;
            }
        }
    }

    internal IEnumerable<(int Id, Chord Hotkey)> Global() => Registrations().Select(k => (k.Id, k.Hotkey));
}
