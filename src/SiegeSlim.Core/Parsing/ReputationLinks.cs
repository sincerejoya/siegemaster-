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

    public static string Match(string? matchId)
    {
        if (string.IsNullOrWhiteSpace(matchId)) return "";
        return "https://stats.cc/siege/matches/" + Uri.EscapeDataString(matchId.Trim());
    }

    public static string ForMatch(string? matchId, string? username, string? profileId)
    {
        var match = Match(matchId);
        return match.Length > 0 ? match : Profile(username, profileId);
    }

    public static string Rp(int? delta) => delta switch
    {
        null => "",
        > 0 => "+" + delta + " RP",
        _ => delta + " RP",
    };
}

public static class PlayerLinks
{
    public static bool IsKnown(string? name)
    {
        var text = (name ?? "").Trim();
        return text.Length > 0 && text is not "?" and not "—" and not "-" and not "Unknown";
    }

    public static bool HasProfile(string? name, string? profileId) =>
        IsKnown(name) && !string.IsNullOrWhiteSpace(profileId);

    public static string? Stats(string? name, string? profileId) =>
        IsKnown(name) ? StatsCcLinks.Profile(name, profileId) : null;

    public static string? Reputation(string? name, string? profileId) =>
        HasProfile(name, profileId) ? ReputationLinks.Profile(name, profileId) : null;
}

/// <summary>Live Match player links use the clicked profile, never a fallback to the signed-in profile.</summary>
public static class LiveProfileTarget
{
    public static string? ProfileId(string? clickedProfileId, string? selfProfileId)
    {
        if (string.IsNullOrWhiteSpace(clickedProfileId)) return null;
        return clickedProfileId.Trim();
    }
}
