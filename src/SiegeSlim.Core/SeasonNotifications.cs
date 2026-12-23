namespace SiegeSlim.Core;

public sealed class MatchNotice
{
    public string Kind { get; init; } = "";
    public string Dedupe { get; init; } = "";
    public string? PlayerId { get; init; }
    public string PlayerName { get; init; } = "";
    public string MatchKey { get; init; } = "";
    public string Map { get; init; } = "";
    public string Playlist { get; init; } = "";
    public string Side { get; init; } = "";
    public DateTimeOffset? PlayedAt { get; init; }
    public int? RpDelta { get; init; }
    public string SeasonLabel { get; init; } = "This season";
    public string Badge { get; init; } = "";
    public string Headline { get; init; } = "";
    public string ReputationUrl { get; init; } = "";
}

public sealed class StoredNotice
{
    public long Id { get; init; }
    public DateTimeOffset At { get; init; }
    public MatchNotice Notice { get; init; } = new();
    public bool Seen { get; init; }
}

public sealed class RecentOpponent
{
    public string? ProfileId { get; init; }
    public string Name { get; init; } = "";
    public StoredRoster Roster { get; init; } = new();
    public RosterPlayer Player { get; init; } = new();
}

/// <summary>This-season rollback notes and the once-a-day recent-opponent ban check.</summary>
public static class SeasonNotifications
{
    public static readonly TimeSpan RecentWindow = TimeSpan.FromHours(48);

    public static string Label(PlayerHeader header)
    {
        if (!string.IsNullOrWhiteSpace(header.SeasonLabel)) return header.SeasonLabel.Trim();
        if (header.SeasonId > 0) return "Season " + header.SeasonId;
        return "This season";
    }

    public static string Today(DateTime localNow) => localNow.ToString("yyyy-MM-dd");

    public static bool BanCheckDue(string? lastBanCheckDate, DateTime localNow) =>
        !string.Equals(lastBanCheckDate, Today(localNow), StringComparison.Ordinal);

    public static string RpText(int? delta) => delta switch
    {
        null => "",
        > 0 => "+" + delta + " RP",
        _ => delta + " RP",
    };

    public static string SideLabel(StoredRoster roster, RosterPlayer player)
    {
        var self = roster.Players.FirstOrDefault(p => p.Self);
        if (self?.Team is int selfTeam && player.Team is int team)
            return team == selfTeam ? "Your team" : "Enemy team";
        if (player.Team is 0) return "Team A";
        if (player.Team is 1) return "Team B";
        return "";
    }

    public static string MatchLine(StoredRoster roster, RosterPlayer? player = null)
    {
        var map = string.IsNullOrWhiteSpace(roster.Map) ? "Unknown map" : roster.Map;
        var playlist = string.IsNullOrWhiteSpace(roster.Playlist) ? "" : " · " + roster.Playlist;
        var side = player is null ? "" : SideLabel(roster, player);
        var sideText = string.IsNullOrWhiteSpace(side) ? "" : " · " + side;
        var when = roster.PlayedAt?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "an unknown time";
        return map + playlist + sideText + " · " + when;
    }

    public static List<RecentOpponent> RecentOpponents(IEnumerable<StoredRoster> rosters, string? selfProfileId, DateTimeOffset now)
    {
        var since = now - RecentWindow;
        var list = new List<RecentOpponent>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var roster in rosters)
        {
            if (roster.PlayedAt is null || roster.PlayedAt < since) continue;
            foreach (var player in roster.Players)
            {
                if (player.Self) continue;
                if (!string.IsNullOrWhiteSpace(selfProfileId)
                    && !string.IsNullOrWhiteSpace(player.ProfileId)
                    && player.ProfileId.Equals(selfProfileId, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrWhiteSpace(player.Name) || player.Name is "?" or "—") continue;
                var key = (player.ProfileId ?? player.Name) + "\n" + roster.MatchKey;
                if (!seen.Add(key)) continue;
                list.Add(new RecentOpponent
                {
                    ProfileId = player.ProfileId,
                    Name = player.Name,
                    Roster = roster,
                    Player = player,
                });
            }
        }
        return list;
    }

    public static string BanDedupe(string? profileId, string name, string matchKey) =>
        "ban:" + (string.IsNullOrWhiteSpace(profileId) ? name.Trim() : profileId.Trim()) + ":" + matchKey;

    public static string RollbackDedupe(RankSample previous, RankSample current) =>
        "rollback:" + previous.At.ToUnixTimeSeconds() + ":" + (current.Rp?.ToString() ?? "") + ":" + current.SeasonKey;

    public static MatchNotice BanNotice(RecentOpponent opponent, BanInfo bans, int? rpDelta, string seasonLabel)
    {
        var url = string.IsNullOrWhiteSpace(bans.ReputationProfileUrl) || bans.ReputationProfileUrl == "https://reputation.gg/"
            ? ReputationLinks.Profile(opponent.Name, opponent.ProfileId)
            : bans.ReputationProfileUrl;
        return new MatchNotice
        {
            Kind = "ban",
            Dedupe = BanDedupe(opponent.ProfileId, opponent.Name, opponent.Roster.MatchKey),
            PlayerId = opponent.ProfileId,
            PlayerName = opponent.Name,
            MatchKey = opponent.Roster.MatchKey,
            Map = opponent.Roster.Map,
            Playlist = opponent.Roster.Playlist,
            Side = SideLabel(opponent.Roster, opponent.Player),
            PlayedAt = opponent.Roster.PlayedAt,
            RpDelta = rpDelta,
            SeasonLabel = string.IsNullOrWhiteSpace(seasonLabel) ? "This season" : seasonLabel,
            Badge = "Banned (reputation.gg)",
            Headline = opponent.Name,
            ReputationUrl = url,
        };
    }

    public static MatchNotice UpdateNotice(string version)
    {
        var label = string.IsNullOrWhiteSpace(version) ? "a newer version" : version.Trim().TrimStart('v');
        return new MatchNotice
        {
            Kind = "update",
            Dedupe = "update:" + label,
            PlayerName = "",
            SeasonLabel = "This season",
            Badge = "Update",
            Headline = "Update " + label + " is available.",
        };
    }

    public static MatchNotice RollbackNotice(RollbackSignal signal, RollbackFinding finding, RankSample previous, RankSample current)
    {
        return new MatchNotice
        {
            Kind = "rollback",
            Dedupe = RollbackDedupe(previous, current),
            PlayerId = finding.PlayerId,
            PlayerName = finding.PlayerName ?? "",
            MatchKey = finding.MatchKey ?? "",
            Map = "",
            Playlist = "",
            Side = "",
            PlayedAt = current.At,
            RpDelta = signal.RpDelta,
            SeasonLabel = string.IsNullOrWhiteSpace(current.SeasonLabel) ? "This season" : current.SeasonLabel,
            Badge = string.IsNullOrWhiteSpace(finding.PlayerName) ? "" : "Banned (reputation.gg)",
            Headline = string.IsNullOrWhiteSpace(finding.Headline) ? RpText(signal.RpDelta) : finding.Headline,
            ReputationUrl = string.IsNullOrWhiteSpace(finding.PlayerName)
                ? ""
                : ReputationLinks.Profile(finding.PlayerName, finding.PlayerId),
        };
    }
}
