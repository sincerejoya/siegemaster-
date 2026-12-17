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
