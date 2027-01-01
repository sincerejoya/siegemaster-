namespace SiegeSlim.Core;

/// <summary>Any keys and mouse buttons held together, with or without Ctrl, Alt, Shift and Win.</summary>
public readonly record struct HotkeyChord(uint Mods, IReadOnlyList<uint> Keys, string Canonical)
{
    public const uint Alt = 0x0001;
    public const uint Control = 0x0002;
    public const uint Shift = 0x0004;
    public const uint Win = 0x0008;
    public const uint LeftClick = 0x01;

    static readonly (uint Key, string Name)[] Named =
    [
        (0x01, "Left click"), (0x02, "Right click"), (0x04, "Middle click"), (0x05, "Mouse 4"), (0x06, "Mouse 5"),
        (0x08, "Backspace"), (0x09, "Tab"), (0x0D, "Enter"), (0x13, "Pause"), (0x14, "CapsLock"), (0x1B, "Esc"), (0x20, "Space"),
        (0x21, "Page Up"), (0x22, "Page Down"), (0x23, "End"), (0x24, "Home"), (0x25, "Left"), (0x26, "Up"), (0x27, "Right"), (0x28, "Down"),
        (0x2C, "Print Screen"), (0x2D, "Insert"), (0x2E, "Delete"), (0x5D, "Menu"),
        (0x6A, "Num *"), (0x6B, "Num plus"), (0x6C, "Num ,"), (0x6D, "Num -"), (0x6E, "Num ."), (0x6F, "Num /"),
        (0x90, "Num Lock"), (0x91, "Scroll Lock"),
        (0xBA, ";"), (0xBB, "="), (0xBC, ","), (0xBD, "-"), (0xBE, "."), (0xBF, "/"), (0xC0, "`"),
        (0xDB, "["), (0xDC, "\\"), (0xDD, "]"), (0xDE, "'"), (0xE2, "<"),
        (0xAD, "Mute"), (0xAE, "Volume Down"), (0xAF, "Volume Up"), (0xB0, "Next Track"), (0xB1, "Previous Track"), (0xB2, "Stop Track"), (0xB3, "Play"),
    ];

    public uint VirtualKey => Keys is { Count: > 0 } ? Keys[0] : 0;

    public static bool TryParse(string? text, out HotkeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        uint mods = 0;
        var keys = new List<uint>();
        foreach (var part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "alt": mods |= Alt; break;
                case "ctrl":
                case "control": mods |= Control; break;
                case "shift": mods |= Shift; break;
                case "win":
                case "meta": mods |= Win; break;
                default:
                    if (!TryKey(part, out var key, out _)) return false;
                    keys.Add(key);
                    break;
            }
        }
        if (mods == 0 && keys.Count == 0) return false;
        chord = Create(mods, keys);
        return true;
    }

    /// <summary>The chord for everything that is down right now, or null when nothing usable is.</summary>
    public static HotkeyChord? FromKeys(IEnumerable<int> down)
    {
        uint mods = 0;
        var keys = new List<uint>();
        foreach (var key in down)
        {
            if (Modifier(key) is var mod and not 0) mods |= mod;
            else if (Usable(key)) keys.Add((uint)key);
        }
        return mods == 0 && keys.Count == 0 ? null : Create(mods, keys);
    }

    static HotkeyChord Create(uint mods, IEnumerable<uint> keys)
    {
        var sorted = keys.Distinct().Order().ToArray();
        return new HotkeyChord(mods, sorted, Join(mods, sorted, NameOf));
    }

    /// <summary>What to show. <paramref name="local"/> names a key the way this keyboard prints it, or returns null.</summary>
    public string Display(Func<uint, string?> local) => Join(Mods, Keys, key => local(key) ?? NameOf(key));

    static string Join(uint mods, IReadOnlyList<uint> keys, Func<uint, string> name)
    {
        var names = new List<string>();
        if ((mods & Control) != 0) names.Add("Ctrl");
        if ((mods & Alt) != 0) names.Add("Alt");
        if ((mods & Shift) != 0) names.Add("Shift");
        if ((mods & Win) != 0) names.Add("Win");
        names.AddRange(keys.Select(name));
        return string.Join('+', names);
    }

    public static uint Modifier(int key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => Shift,
        0x11 or 0xA2 or 0xA3 => Control,
        0x12 or 0xA4 or 0xA5 => Alt,
        0x5B or 0x5C => Win,
        _ => 0,
    };

    // 0xE5 and 0xE7 stand for typed text, not for a key.
    static bool Usable(int key) => key is > 0 and < 0xFF and not (0xE5 or 0xE7);

    public static uint ModsDown(Func<int, bool> down) =>
        (down(0x12) ? Alt : 0) | (down(0x11) ? Control : 0) | (down(0x10) ? Shift : 0) | (down(0x5B) || down(0x5C) ? Win : 0);

    public bool KeysDown(Func<int, bool> down)
    {
        foreach (var key in Keys) if (!down((int)key)) return false;
        return true;
    }

    /// <summary>True when this is the other chord with something added to it, like Alt+X next to X.</summary>
    public bool Extends(HotkeyChord other) =>
        (Mods & other.Mods) == other.Mods && other.Keys.All(Keys.Contains) && (Mods != other.Mods || Keys.Count != other.Keys.Count);

    public static string NameOf(uint key)
    {
        if (key is >= 'A' and <= 'Z' or >= '0' and <= '9') return ((char)key).ToString();
        if (key is >= 0x60 and <= 0x69) return "Num " + (key - 0x60);
        if (key is >= 0x70 and <= 0x87) return "F" + (key - 0x6F);
        foreach (var (named, name) in Named) if (named == key) return name;
        return "Key " + key;
    }

    public static bool TryKey(string token, out uint vk, out string label)
    {
        vk = Find(token);
        label = vk == 0 ? token : NameOf(vk);
        return vk != 0;
    }

    static uint Find(string token)
    {
        if (token.Length == 1 && char.ToUpperInvariant(token[0]) is var c and (>= 'A' and <= 'Z' or >= '0' and <= '9')) return c;
        var lower = token.ToLowerInvariant();
        if (lower is "~" or "backtick" or "oem3") return 0xC0;
        if (lower is "caps") return 0x14;
        foreach (var (key, name) in Named) if (name.Equals(token, StringComparison.OrdinalIgnoreCase)) return key;
        if (lower[0] == 'f' && uint.TryParse(lower[1..], out var f) && f is >= 1 and <= 24) return 0x6F + f;
        if (lower.StartsWith("num ", StringComparison.Ordinal) && uint.TryParse(lower[4..], out var n) && n <= 9) return 0x60 + n;
        if (lower.StartsWith("key ", StringComparison.Ordinal) && int.TryParse(lower[4..], out var raw) && Usable(raw) && Modifier(raw) == 0) return (uint)raw;
        return 0;
    }
}

/// <summary>Collects a new hotkey: everything held together, taken as soon as one of them is let go.</summary>
public sealed class HotkeyCapture
{
    HashSet<int> _held = [];
    bool _ready;

    public bool Holding => _ready && _held.Count > 0;

    public HotkeyChord? Feed(IReadOnlyCollection<int> down)
    {
        // The click or key that pressed the Change button is still down at first.
        if (!_ready)
        {
            _ready = down.Count == 0;
            return null;
        }
        if (_held.IsSubsetOf(down))
        {
            _held = [.. down];
            return null;
        }
        var chord = HotkeyChord.FromKeys(_held);
        _held = [];
        _ready = down.Count == 0;
        // A plain left click is how the page itself is used.
        return chord is { Mods: 0, Keys: [HotkeyChord.LeftClick] } ? null : chord;
    }
}

/// <summary>Decides when the hotkeys fire, from which keys are down. It reads keys and never blocks them.</summary>
public sealed class HotkeyMatcher
{
    HotkeyChord? _main, _overlay;
    bool _hold, _mainDown, _overlayDown, _shown, _settle = true;

    HotkeyChord?[] _extras = [];
    bool[] _extraDown = [];

    /// <summary>One of the extra hotkeys was pressed, by its place in <see cref="SetExtras"/>.</summary>
    public event Action<int>? ExtraPressed;
    public event Action? MainPressed;
    public event Action? OverlayPressed;
    public event Action<bool>? OverlayHeld;

    public void Set(HotkeyChord? main, HotkeyChord? overlay, bool hold)
    {
        if (hold == _hold && main?.Canonical == _main?.Canonical && overlay?.Canonical == _overlay?.Canonical) return;
        (_main, _overlay, _hold, _settle) = (main, overlay, hold, true);
    }

    public void SetExtras(params HotkeyChord?[] extras)
    {
        if (extras.Select(key => key?.Canonical).SequenceEqual(_extras.Select(key => key?.Canonical))) return;
        (_extras, _extraDown, _settle) = (extras, new bool[extras.Length], true);
    }

    public void Tick(Func<int, bool> down, bool paused = false)
    {
        var extras = _extras.Select(key => Down(key, HotkeyChord.ModsDown(down), down)).ToArray();
        var before = _extraDown;
        _extraDown = extras;
        var mods = HotkeyChord.ModsDown(down);
        var main = Down(_main, mods, down);
        var overlay = Down(_overlay, mods, down);
        // Keys still down from choosing a hotkey must be let go before they count.
        if (paused) _settle = true;
        if (_settle)
        {
            if (_shown) OverlayHeld?.Invoke(_shown = false);
            (_mainDown, _overlayDown) = (main, overlay);
            _settle = paused || main || overlay || extras.Any(held => held);
            return;
        }
        for (var i = 0; i < extras.Length; i++)
        {
            if (!extras[i] || before[i] || mods != _extras[i]!.Value.Mods || Covered(_extras[i], _main, main) || Covered(_extras[i], _overlay, overlay)) continue;
            if (!Enumerable.Range(0, extras.Length).Any(other => other != i && Covered(_extras[i], _extras[other], extras[other]))) ExtraPressed?.Invoke(i);
        }
        // The other hotkey wins when it is this one plus something more and all of it is held.
        var mainAll = main && (mods & _main!.Value.Mods) == _main.Value.Mods;
        var overlayAll = overlay && (mods & _overlay!.Value.Mods) == _overlay.Value.Mods;
        if (main && !_mainDown && mods == _main!.Value.Mods && !Covered(_main, _overlay, overlayAll)) MainPressed?.Invoke();
        if (_hold)
        {
            var show = overlayAll && !Covered(_overlay, _main, mainAll);
            if (show != _shown) OverlayHeld?.Invoke(_shown = show);
        }
        else if (overlay && !_overlayDown && mods == _overlay!.Value.Mods && !Covered(_overlay, _main, mainAll)) OverlayPressed?.Invoke();
        (_mainDown, _overlayDown) = (main, overlay);
    }

    // Letting go of Alt first must not turn Alt+X into a fresh X, so only the keys themselves make an edge.
    static bool Down(HotkeyChord? chord, uint mods, Func<int, bool> down) => chord is { } c
        && (c.Keys.Count > 0 ? c.KeysDown(down) : (mods & c.Mods) == c.Mods);

    static bool Covered(HotkeyChord? chord, HotkeyChord? other, bool otherDown) =>
        otherDown && chord is { } mine && other is { } theirs && theirs.Extends(mine);
}