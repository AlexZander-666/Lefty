using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace Luobi;

internal readonly record struct Chord(Key Key, ModifierKeys Modifiers)
{
    [JsonIgnore]
    public bool Valid => Key is Key.Space or >= Key.D0 and <= Key.D9 or >= Key.A and <= Key.Z or
            >= Key.NumPad0 and <= Key.NumPad9 or >= Key.F1 and <= Key.F11 or >= Key.F13 and <= Key.F24
        && (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0
        && (Modifiers & ~(ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)) == 0
        && !(Key == Key.F4 && Modifiers == ModifierKeys.Alt);

    internal bool Register(nint hwnd, int id) => Valid &&
        Native.RegisterHotKey(hwnd, id, (uint)Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(Key));

    // WM_HOTKEY carries the virtual key and modifiers, not MOD_NOREPEAT.
    // An id may have been reassigned while an older message was queued.
    internal bool MatchesHotkey(nint message) => Valid &&
        message == ((KeyInterop.VirtualKeyFromKey(Key) << 16) | (int)Modifiers);

    public override string ToString() => this == default ? "" :
        (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
        (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
        (Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
        (Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString());
}

internal readonly record struct IconPosition(double X, double Y, bool Compact = false);

internal sealed record KeyMap(Chord Entry, Chord Recent, Chord Desk, Chord Scan, Chord Pick, Chord Simulate, Chord Save)
{
    private const ModifierKeys Ctrl = ModifierKeys.Control;
    private const ModifierKeys Shifted = Ctrl | ModifierKeys.Shift;
    public static KeyMap Default { get; } = new(new(Key.D1, Ctrl), new(Key.D2, Ctrl),
        new(Key.D3, Ctrl), new(Key.D4, Ctrl), new(Key.Q, Ctrl), new(Key.D5, Ctrl), new(Key.S, Ctrl));
    internal static readonly Chord DefaultVoice = new(Key.W, Ctrl);
    public Chord? VoiceOverride { get; init; }
    // Older profiles serialized Ctrl+F even when the user never edited it.
    // An explicit choice of that same chord in this build must survive reload.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepLegacyConfirmation { get; init; }
    // Retain the old JSON shape. The first eight commands use their named
    // properties. For all others [] explicitly clears a default shortcut.
    public Dictionary<Feature, Chord[]>? Bindings { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Feature, string>? ChineseLabels { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Feature, string>? EnglishLabels { get; init; }

    internal const int LabelLimit = 64;
    internal static bool ValidLabel(string? text) => !string.IsNullOrWhiteSpace(text) && text.Length <= LabelLimit &&
        !text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069');

    internal string Label(Feature feature, bool english)
    {
        var text = (english ? EnglishLabels : ChineseLabels)?.GetValueOrDefault(feature);
        return ValidLabel(text) ? text! : Features.DefaultName(feature, english);
    }

    internal KeyMap WithLabel(Feature feature, bool english, string? value)
    {
        value = value?.Trim();
        if (value == Features.DefaultName(feature, english)) value = null;
        if (!Enum.IsDefined(feature) || value != null && !ValidLabel(value)) throw new ArgumentException(nameof(value));
        var existing = english ? EnglishLabels : ChineseLabels;
        if (existing?.GetValueOrDefault(feature) == value) return this;
        var labels = existing == null ? new Dictionary<Feature, string>() : new(existing);
        if (value == null) labels.Remove(feature);
        else labels[feature] = value;
        return english ? this with { EnglishLabels = labels.Count == 0 ? null : labels }
                       : this with { ChineseLabels = labels.Count == 0 ? null : labels };
    }
    // Full and Lite can save independently. A label edit must not overwrite
    // another instance's layout, shortcuts or unrelated names.
    internal static KeyMap? MergeChanges(KeyMap? before, KeyMap? updated, KeyMap? latest)
    {
        if (before == updated) return latest;
        if (updated == null) return null;
        var old = before ?? Default;
        var current = latest ?? Default;
        var priorLabels = updated with { ChineseLabels = old.ChineseLabels, EnglishLabels = old.EnglishLabels };
        var result = priorLabels == old ? current :
            updated with { ChineseLabels = current.ChineseLabels, EnglishLabels = current.EnglishLabels };
        foreach (bool en in new[] { false, true })
        {
            var first = en ? old.EnglishLabels : old.ChineseLabels;
            var last = en ? updated.EnglishLabels : updated.ChineseLabels;
            if (ReferenceEquals(first, last)) continue;
            foreach (var feature in Enum.GetValues<Feature>())
            {
                string? value = last?.GetValueOrDefault(feature);
                if (first?.GetValueOrDefault(feature) != value)
                    result = result.WithLabel(feature, en, ValidLabel(value) ? value : null);
            }
        }
        return result;
    }
    public Feature[]? Favorites { get; init; }
    // Page orders are optional in existing profiles. Neither is a command binding.
    public Feature[]? ShortcutOrder { get; init; }
    public Feature[]? FavoriteOrder { get; init; }
    // Toolbar order and free placement are independent of membership.
    public Feature[]? HomeOrder { get; init; }
    public Feature[]? HeaderOrder { get; init; }
    public Feature[]? MoreOrder { get; init; }
    public Dictionary<string, IconPosition>? IconPositions { get; init; }
    public Feature[]? InMore { get; init; }
    public Feature[]? FromMore { get; init; }
    // A layout drag must never uninstall a tool, even in a reduced installation.
    public Feature[]? KeptInMore { get; init; }
    public Dictionary<Feature, bool>? InHeader { get; init; }
    internal KeyMap ResetLayout() => this with
    {
        Favorites = StoredPins, HomeOrder = null, HeaderOrder = null, MoreOrder = null, IconPositions = null,
        InMore = null, FromMore = null, InHeader = null
    };
    internal KeyMap RestoreHomeDefaults()
    {
        // Reset placement without changing which components are installed. Keep
        // Full-only entries stored even when the reset is requested from Lite.
        var layout = ResetLayout() with { ShortcutOrder = null, FavoriteOrder = null };
        if (!Removed) return layout with { Favorites = null, KeptInMore = null };
        var defaults = Features.Defaults.Where(Installed).ToArray();
        var others = StoredPins.Union(KeptInMore ?? []).Except(defaults).ToArray();
        return layout with { Favorites = defaults, KeptInMore = others.Length == 0 ? null : others };
    }
    public bool Removed { get; init; }
    private Feature[] StoredPins
    {
        get
        {
            if (Favorites != null) return Favorites;
            // Old "remove unused" profiles with implicit stars had only three commands installed.
            if (Removed) return [Feature.Voice, Feature.Scan, Feature.Translate];
            if (InMore is not { Length: > 0 } && FromMore is not { Length: > 0 }) return Features.Defaults;
            var pins = Features.Defaults.Except(InMore ?? []).Union((FromMore ?? []).Where(Features.Placeable)).ToList();
            if (FromMore?.Contains(Feature.Simulate) == true && !pins.Contains(Feature.StartTyping))
                pins.Add(Feature.StartTyping);
            if (!pins.Contains(Feature.StartTyping)) pins.Remove(Feature.Simulate);
            return pins.ToArray();
        }
    }
    internal Feature[] Pins => StoredPins.Where(Features.CanPin).ToArray();
    private bool Installed(Feature f) => !Removed || StoredPins.Contains(f) || KeptInMore?.Contains(f) == true;
    internal bool Enabled(Feature f) => Features.Available(f) && Installed(f);
    private bool CanPlace(Feature f) => Features.Placeable(f) && Enabled(f) &&
        (f != Feature.StartTyping || Enabled(Feature.Simulate));
    internal bool OnHome(Feature f) => CanPlace(f) && (StoredPins.Contains(f) ||
        (f == Feature.StartTyping && StoredPins.Contains(Feature.Simulate)));
    internal bool InMenu(Feature f) => CanPlace(f) && !OnHome(f);
    internal bool OnHeader(Feature f) => InHeader?.GetValueOrDefault(f, Features.DefaultHeader(f)) ?? Features.DefaultHeader(f);
    internal IEnumerable<Feature> MenuFeatures() =>
        (MoreOrder ?? []).Union(Features.MenuOrder).Union(InMore ?? []).Union(Features.All).Where(InMenu);

    internal KeyMap ReorderMore(Feature[] moving, int insertion)
    {
        var visible = MenuFeatures().ToArray();
        if (insertion < 0 || insertion > visible.Length) return this;
        var group = visible.Intersect(moving).ToArray();
        if (group.Length == 0) return this;
        // The drop marker was positioned before lifting the selected rows.
        int slot = visible.Take(insertion).Count(f => !group.Contains(f));
        var reordered = visible.Except(group).ToList();
        reordered.InsertRange(slot, group);
        if (visible.SequenceEqual(reordered)) return this;

        // Only fill visible slots. Home icons, disabled tools and a Full
        // translation row parked in Lite must return to the same positions.
        var order = (MoreOrder ?? []).Union(visible).ToArray();
        int next = 0;
        for (int i = 0; i < order.Length; ++i)
            if (visible.Contains(order[i])) order[i] = reordered[next++];
        return this with { MoreOrder = order };
    }

    internal KeyMap PlaceOnHome(Feature feature, bool home)
    {
        if (!CanPlace(feature)) return this;
        Feature[] group = feature == Feature.StartTyping ? [feature, Feature.Simulate] : [feature];
        var pins = home ? Pins.Union(group) : Pins.Except(group);
        var kept = (KeptInMore ?? []).Except(group);
        if (Removed && !home) kept = kept.Union(group);
        var retained = kept.ToArray();
        return WithPins(pins.ToArray()) with
        {
            KeptInMore = retained.Length == 0 ? null : retained,
            InMore = home ? InMore?.Except(group).ToArray() : (InMore ?? []).Union([feature]).ToArray(),
            FromMore = home ? (FromMore ?? []).Union([feature]).ToArray() : FromMore?.Except(group).ToArray()
        };
    }
    internal KeyMap WithPins(Feature[] pins)
    {
        // Preserve dormant tools when editing the active favorites.
        var stored = pins.ToList();
        var previous = StoredPins;
        for (int i = 0; i < previous.Length; i++)
            if (!Features.Available(previous[i]) && !stored.Contains(previous[i]))
                stored.Insert(Math.Min(i, stored.Count), previous[i]);
        var kept = KeptInMore?.Except(stored).ToArray();
        return this with { Favorites = stored.ToArray(), KeptInMore = kept is { Length: > 0 } ? kept : null };
    }
    internal KeyMap WithRemoval(bool remove)
    {
        if (remove == Removed) return this;
        var map = this with { Favorites = StoredPins, Removed = remove, KeptInMore = null };
        // A drag can place a launcher and its prerequisite on different surfaces.
        // Apply the same pairing as the star editor before confirming removal.
        if (remove)
            foreach (var f in Pins)
                if (Features.IsCapture(f) || f is Feature.Trick or Feature.ClearRecent
                    or Feature.CopyNote or Feature.StartTyping or Feature.Simulate)
                    map = map.ChangePin(f, true);
        return map;
    }
    internal KeyMap ChangePin(Feature feature, bool selected)
    {
        var pins = Pins.ToList();
        void Set(Feature f)
        {
            if (!selected) pins.Remove(f);
            else if (!pins.Contains(f)) pins.Add(f);
        }
        Set(feature);
        if (selected && feature == Feature.Trick) Set(Feature.Avatar);
        if (!selected && feature == Feature.Avatar) Set(Feature.Trick);
        if (feature is Feature.Pick or Feature.Deliver) { Set(Feature.Pick); Set(Feature.Deliver); }
        if (feature is Feature.StartTyping or Feature.Simulate) { Set(Feature.StartTyping); Set(Feature.Simulate); }
        if (selected && feature is Feature.CopyNote or Feature.ClearRecent) Set(Feature.Recent);
        if (!selected && feature == Feature.Recent) { Set(Feature.CopyNote); Set(Feature.ClearRecent); }
        bool Kept(Feature f) => pins.Contains(f) || (Removed && KeptInMore?.Contains(f) == true);
        bool canCapture = Kept(Feature.Scan) || Kept(Feature.Scroll);
        if (selected && Features.IsCapture(feature) && !canCapture)
            Set(Feature.Scan);
        if (!selected && feature is Feature.Scan or Feature.Scroll && !canCapture)
            pins.RemoveAll(Features.IsCapture);
        return WithPins(pins.ToArray());
    }
    private bool LegacyUses(Chord c) => Entry == c || Recent == c || Desk == c || Scan == c ||
        Simulate == c || Save == c;
    internal Chord? Voice => VoiceOverride is { } value ? (value == default ? null : value)
        : LegacyUses(DefaultVoice) ? null : DefaultVoice;

    internal string Hint(Feature f) => Enabled(f) ? KeysFor(f).SingleOrDefault().ToString() : "";

    internal Chord[] KeysFor(Feature f)
    {
        var keys = Bindings?.GetValueOrDefault(f);
        if (f > Feature.Voice && keys != null) return keys.Length == 0 ? [] : [keys[0]];
        Chord first = f switch
        {
            Feature.Entry => Entry, Feature.Recent => Recent, Feature.Desk => Desk, Feature.Scan => Scan,
            Feature.Pick => Pick, Feature.Simulate => Simulate, Feature.Save => Save, Feature.Voice => Voice ?? default,
            Feature.Appearance => new(Key.R, Ctrl), Feature.Deliver => new(Key.D, Ctrl),
            Feature.Pin => new(Key.T, Ctrl), Feature.FileSearch => new(Key.G, Ctrl),
#if !LEFTY_LITE
            Feature.Translate => new(Key.Q, Ctrl),
#endif
            Feature.Favorites => new(Key.B, Ctrl),
            Feature.CopyNote => new(Key.D, Ctrl), Feature.ClearRecent => new(Key.D2, Shifted),
            Feature.Shortcuts => new(Key.Q, Shifted), Feature.VoiceSettings => new(Key.W, Shifted),
            Feature.StartTyping => new(Key.D, Shifted),
            Feature.Scroll => new(Key.D4, Shifted), Feature.Record => new(Key.D3, Shifted),
            Feature.PinCapture => new(Key.T, Shifted), Feature.CopyCapture => new(Key.C, Shifted),
            Feature.CopyFull => new(Key.S, Shifted), Feature.More => new(Key.E, Shifted),
            Feature.Tutorial => new(Key.D1, Shifted), Feature.Updates => new(Key.D5, Shifted),
            Feature.ResetAppearance => new(Key.R, Shifted), Feature.Search => new(Key.F, Shifted),
            Feature.Avatar => new(Key.A, Shifted),
            Feature.Trick => new(Key.Space, Ctrl),
            Feature.LinkDownload => new(Key.X, Shifted),
            _ => default
        };
        return first == default ? [] : [first];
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
            Feature.Pick => map with { Pick = first },
            Feature.Simulate => map with { Simulate = first, KeepLegacyConfirmation = first == new Chord(Key.F, Ctrl) },
            Feature.Save => map with { Save = first }, Feature.Voice => map with { VoiceOverride = first },
            _ => map
        };
        var bindings = Bindings == null ? new Dictionary<Feature, Chord[]>() : new(Bindings);
        if (f <= Feature.Voice) bindings.Remove(f);
        else bindings[f] = first == default ? [] : [first];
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
        if (Bindings != null)
        {
            // A legacy array on a named property contained only aliases.
            // Discard them before checking conflicts so an inactive duplicate
            // cannot cause the entire appearance profile to be reset.
            var singles = Bindings.Where(p => p.Key > Feature.Voice)
                .ToDictionary(p => p.Key, p => p.Value is { Length: > 0 } ? new[] { p.Value[0] } : Array.Empty<Chord>());
            // The former workspace-only download binding could share a history key.
            // Keep history intact and let the normal fallback choose a free global key.
            if (Enabled(Feature.LinkDownload) && singles.GetValueOrDefault(Feature.LinkDownload) is [var link] &&
                Features.All.Any(f => Enabled(f) && Features.Context(f) == KeyScope.History && KeysFor(f).Contains(link)))
                singles.Remove(Feature.LinkDownload);
            result = this with { Bindings = singles.Count == 0 ? null : singles };
        }
        if (Bindings == null)
        {
            foreach (var f in Features.All.TakeWhile(f => f <= Feature.Voice))
                if (KeysFor(f).Any(k => Reserved(k, f))) result = result.WithKeys(f, []);
            if (LegacyUses(new(Key.R, Ctrl)) || Voice == new Chord(Key.R, Ctrl))
                result = result.WithKeys(Feature.Appearance, LegacyUses(new(Key.B, Ctrl)) ? [] : [new(Key.B, Ctrl)]);
        }
        // Older profiles can explicitly use a chord that is now a default
        // elsewhere. Keep the user's key (including an explicit clear) and
        // remap only the new implicit defaults, never the existing globals.
        if (!result.KeepLegacyConfirmation && result.Simulate == new Chord(Key.F, Ctrl) &&
            !Features.ProfileCommands.Any(f => f != Feature.Simulate && result.KeysFor(f).Contains(Default.Simulate)))
            result = result with { Simulate = Default.Simulate };
        var used = new Dictionary<Chord, KeyScope>();
        bool Explicit(Feature feature) => feature < Feature.Voice ||
            (feature == Feature.Voice ? result.VoiceOverride != null : result.Bindings?.ContainsKey(feature) == true);
        bool Reserve(Feature feature, Chord chord)
        {
            var scope = Features.Context(feature);
            var previous = used.GetValueOrDefault(chord);
            if ((previous & scope) != 0) return false;
            used[chord] = previous | scope;
            return true;
        }
        var displaced = new List<Feature>();
        foreach (var f in Features.ProfileCommands)
            if (Explicit(f) && result.KeysFor(f) is [var key])
                used[key] = used.GetValueOrDefault(key) | Features.Context(f);
        foreach (var f in Features.ProfileCommands)
            if (!Explicit(f) && result.KeysFor(f) is [var proposed] && !Reserve(f, proposed))
                displaced.Add(f);
        foreach (var f in displaced)
        {
            // Reuse the free chords left behind by custom assignments. Keep
            // global fallbacks off plain application editing combinations.
            var options = Features.ProfileCommands.SelectMany(Default.KeysFor);
            options = Features.Context(f) == KeyScope.Global
                ? new[] { new Chord(Key.F1, Shifted), new Chord(Key.F2, Shifted), new Chord(Key.F3, Shifted) }
                : options.Prepend(new Chord(Key.D5, Ctrl)).Prepend(new Chord(Key.E, Ctrl));
            Chord alternative = options.FirstOrDefault(c => Reserve(f, c));
            result = result.WithKeys(f, alternative.Valid ? [alternative] : []);
        }
        return result;
    }

    internal Chord? Conflict()
    {
        var seen = new Dictionary<Chord, KeyScope>();
        foreach (var f in Features.ProfileCommands)
        {
            if (!Installed(f)) continue;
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
        (Bindings == null || Bindings.All(pair => Enum.IsDefined(pair.Key) && pair.Key > Feature.Voice && pair.Value is { Length: <= 1 })) &&
        Features.ProfileCommands.All(f => KeysFor(f).All(c => c.Valid && !Reserved(c, f))) && Conflict() == null;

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
            if (KeysFor(f) is [var chord]) yield return (primary == 0 ? extra++ : primary, chord, f);
        }
    }

    internal IEnumerable<(int Id, Chord Hotkey)> Global() => Registrations().Select(k => (k.Id, k.Hotkey));
}
