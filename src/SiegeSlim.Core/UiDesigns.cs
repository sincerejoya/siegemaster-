namespace SiegeSlim.Core;

public static class UiDesigns
{
    public const string TacticalGlass = "TacticalGlass";
    public const string EsportsBroadcast = "EsportsBroadcast";
    public const string MinimalStealth = "MinimalStealth";

    public static string Normalize(string? id)
    {
        var text = (id ?? "").Trim();
        if (text.Length == 0) return MinimalStealth;
        if (EqualsId(text, EsportsBroadcast) || EqualsId(text, "esports-broadcast") || EqualsId(text, "esports") || EqualsId(text, "broadcast"))
            return EsportsBroadcast;
        if (EqualsId(text, MinimalStealth) || EqualsId(text, "minimal-stealth") || EqualsId(text, "stealth") || EqualsId(text, "minimal"))
            return MinimalStealth;
        return MinimalStealth;
    }

    public static string DisplayName(string? id) => Normalize(id) switch
    {
        EsportsBroadcast => "Esports Broadcast",
        MinimalStealth => "Minimal Stealth",
        _ => "Tactical Glass",
    };

    public static double ClampOpacity(double value) => Math.Clamp(value, 25, 100);

    static bool EqualsId(string text, string id) =>
        string.Equals(text, id, StringComparison.OrdinalIgnoreCase);
}
