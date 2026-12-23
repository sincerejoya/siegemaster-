using System.Globalization;

namespace SiegeSlim.Core;

public static class StatTone
{
    public const string Neutral = "#F8FAFC";
    public const string Good = "#3DCC7A";
    public const string Bad = "#F07178";

    public static string Kd(string? text)
    {
        if (!TryNumber(text, out var value)) return Neutral;
        if (value >= 1.20) return Good;
        if (value < 1.00) return Bad;
        return Neutral;
    }

    public static string WinRate(string? text)
    {
        if (!TryNumber(text, out var value)) return Neutral;
        if (value >= 55) return Good;
        if (value < 48) return Bad;
        return Neutral;
    }

    static bool TryNumber(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text) || text is "—" or "?" or "-") return false;
        var cleaned = text.Trim().TrimEnd('%');
        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || double.TryParse(cleaned, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }
}
