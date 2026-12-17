namespace SiegeSlim.Core;

public static class PresenceText
{
    public static string Phase(string? activity)
    {
        if (string.IsNullOrWhiteSpace(activity)) return "unknown";
        var t = activity.Trim();
        if (t.Equals("IN MENU", StringComparison.OrdinalIgnoreCase)) return "menu";
        if (t.StartsWith("LOOKING FOR", StringComparison.OrdinalIgnoreCase)) return "queue";
        if (t.Contains("ROUND", StringComparison.OrdinalIgnoreCase)) return "match";
        if (t.Equals("DEATHMATCH", StringComparison.OrdinalIgnoreCase)) return "match";
        if (t.Contains("MATCH", StringComparison.OrdinalIgnoreCase) && !t.Contains("LOOKING", StringComparison.OrdinalIgnoreCase))
            return "match";
        return "other";
    }

    public static bool InMatch(string phase) => phase is "match";
}
