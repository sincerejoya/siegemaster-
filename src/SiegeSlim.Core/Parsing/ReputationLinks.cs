namespace SiegeSlim.Core;

/// <summary>
/// Builds public reputation.gg profile links. The app never requests reputation.gg:
/// its terms forbid scrapers and automated tools. Ban rows come from stats.cc's
/// documented external_bans feed (provider "reputation") and from Ubisoft ban fields.
/// </summary>
public static class ReputationLinks
{
    public static string Profile(string? username, string? profileId)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(profileId))
            return "https://reputation.gg/";
        var name = Uri.EscapeDataString(username.Trim());
        return $"https://reputation.gg/players/{name}/{profileId}";
    }
}

/// <summary>Public stats.cc profile pages. The app only opens these in the browser.</summary>
public static class StatsCcLinks
{
    public static string Profile(string? username, string? profileId)
    {
        var name = Uri.EscapeDataString((username ?? "").Trim());
        if (name.Length == 0) return "https://stats.cc/siege";
        if (string.IsNullOrWhiteSpace(profileId))
            return "https://stats.cc/siege/" + name;
        return "https://stats.cc/siege/" + name + "/" + Uri.EscapeDataString(profileId.Trim());
    }
}
