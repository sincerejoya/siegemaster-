namespace SiegeSlim.Core;

public readonly record struct HotkeyChord(uint Mods, uint VirtualKey, string Canonical)
{
    public const uint Alt = 0x0001;
    public const uint Control = 0x0002;
    public const uint Shift = 0x0004;
    public const uint Win = 0x0008;

    public static bool TryParse(string? text, out HotkeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        uint mods = 0;
        string? key = null;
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
                default: key = part; break;
            }
        }
        if (key is null || !TryKey(key, out var vk, out var label)) return false;
        var names = new List<string>();
        if ((mods & Control) != 0) names.Add("Ctrl");
        if ((mods & Alt) != 0) names.Add("Alt");
        if ((mods & Shift) != 0) names.Add("Shift");
        if ((mods & Win) != 0) names.Add("Win");
        names.Add(label);
        chord = new HotkeyChord(mods, vk, string.Join('+', names));
        return true;
    }

    public static bool TryKey(string token, out uint vk, out string label)
    {
        vk = 0;
        label = token;
        if (token is "`" or "~" or "backtick" or "oem3")
        {
            vk = 0xC0;
            label = "`";
            return true;
        }
        if (token.Equals("capslock", StringComparison.OrdinalIgnoreCase) || token.Equals("caps", StringComparison.OrdinalIgnoreCase))
        {
            vk = 0x14;
            label = "CapsLock";
            return true;
        }
        if (token.Length == 1)
        {
            var c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z')
            {
                vk = c;
                label = c.ToString();
                return true;
            }
            if (c is >= '0' and <= '9')
            {
                vk = c;
                label = c.ToString();
                return true;
            }
        }
        if (token.Length is 2 or 3 && token[0] is 'F' or 'f' && int.TryParse(token[1..], out var n) && n is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + n - 1);
            label = "F" + n;
            return true;
        }
        return false;
    }
}
