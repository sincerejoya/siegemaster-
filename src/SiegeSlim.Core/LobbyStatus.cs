namespace SiegeSlim.Core;

public static class LobbyStatus
{
    /// <summary>Says how many players loaded, who was not found, and passes on a slow-down message from Ubisoft.</summary>
    public static string Describe(LiveMatch match, string? notice)
    {
        if (!string.IsNullOrWhiteSpace(notice)) return notice;
        var rows = match.TeamA.Concat(match.TeamB).Where(row => row.Name != "?").ToList();
        var missing = rows.Where(row => row.Unknown).Select(row => row.Name).ToList();
        if (rows.Count == 0) return "No names to look up.";
        if (missing.Count == 0) return "Loaded all " + rows.Count + " players.";
        return "Loaded " + (rows.Count - missing.Count) + " of " + rows.Count + ". Not found: " + string.Join(", ", missing) + ".";
    }
}
