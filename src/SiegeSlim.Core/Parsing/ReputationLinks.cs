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
        var id = PlayerLinks.KnownProfileId(profileId);
        if (string.IsNullOrWhiteSpace(username) || id is null)
            return "https://reputation.gg/";
        var name = Uri.EscapeDataString(username.Trim());
        return $"https://reputation.gg/players/{name}/{id}";
    }
}

/// <summary>Public stats.cc profile pages. The app only opens these in the browser.</summary>
public static class StatsCcLinks
{
    public static string BuildStatsCcUrl(string? username, string? profileId) => Profile(username, profileId);

    public static string Profile(string? username, string? profileId)
    {
        var name = Uri.EscapeDataString((username ?? "").Trim());
        var id = PlayerLinks.KnownProfileId(profileId);
        if (name.Length == 0 || id is null) return "https://stats.cc/siege";
        return "https://stats.cc/siege/" + name + "/" + Uri.EscapeDataString(id);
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

    public static string? KnownProfileId(string? profileId)
    {
        var id = (profileId ?? "").Trim().Trim('/');
        if (id.Length == 0) return null;
        if (id.StartsWith("sample-", StringComparison.OrdinalIgnoreCase)) return null;
        return Guid.TryParse(id, out var guid) ? guid.ToString() : null;
    }

    public static bool HasProfile(string? name, string? profileId) =>
        IsKnown(name) && KnownProfileId(profileId) is not null;

    public static string? Stats(string? name, string? profileId) =>
        IsKnown(name) ? StatsCcLinks.Profile(name, KnownProfileId(profileId)) : null;

    public static string? Reputation(string? name, string? profileId) =>
        HasProfile(name, profileId) ? ReputationLinks.Profile(name, KnownProfileId(profileId)) : null;
}

/// <summary>Builds the browser URL after an optional on-the-fly profile lookup.</summary>
public static class PlayerLinkOpen
{
    public static string Stats(string? name, string? profileId) =>
        PlayerLinks.Stats(name, profileId) ?? "https://stats.cc/siege";

    public static string Reputation(string? name, string? profileId) =>
        PlayerLinks.Reputation(name, profileId) ?? "https://reputation.gg/";

    public static async Task<(string Url, string? ProfileId)> StatsAsync(
        string? name,
        string? profileId,
        Func<string, Task<string?>> resolve,
        CancellationToken ct = default)
    {
        var id = await ResolveAsync(name, profileId, resolve, ct).ConfigureAwait(false);
        return (Stats(name, id), id);
    }

    public static async Task<(string Url, string? ProfileId)> ReputationAsync(
        string? name,
        string? profileId,
        Func<string, Task<string?>> resolve,
        CancellationToken ct = default)
    {
        var id = await ResolveAsync(name, profileId, resolve, ct).ConfigureAwait(false);
        return (Reputation(name, id), id);
    }

    static async Task<string?> ResolveAsync(
        string? name,
        string? profileId,
        Func<string, Task<string?>> resolve,
        CancellationToken ct)
    {
        var known = PlayerLinks.KnownProfileId(profileId);
        if (known is not null) return known;
        if (!PlayerLinks.IsKnown(name)) return null;
        ct.ThrowIfCancellationRequested();
        return PlayerLinks.KnownProfileId(await resolve(name!.Trim()).ConfigureAwait(false));
    }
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
