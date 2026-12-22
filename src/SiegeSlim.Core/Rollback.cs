namespace SiegeSlim.Core;

/// <summary>
/// A point-in-time read of the signed-in player's ranked record.
/// Ubisoft does not publish a rollback event. SiegeMaster compares these samples.
/// </summary>
public sealed class RankSample
{
    public DateTimeOffset At { get; init; }
    public int? Rp { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
    public int Matches { get; init; }
    public string? LatestMatchId { get; init; }
    public List<string> RecentMatchIds { get; init; } = [];
    public string SeasonKey { get; init; } = "";
    public string SeasonLabel { get; init; } = "";
}

public sealed class RollbackSignal
{
    public int RpDelta { get; init; }
    public int WinsDelta { get; init; }
    public int LossesDelta { get; init; }
    public int MatchesDelta { get; init; }
    public bool NewMatchPlayed { get; init; }
    public List<string> MissingMatchIds { get; init; } = [];
    public string Reason { get; init; } = "";
}

public sealed class RosterPlayer
{
    public string? ProfileId { get; init; }
    public string Name { get; init; } = "";
    public bool Self { get; init; }
    public int? Team { get; init; }
}

public sealed class StoredRoster
{
    public string MatchKey { get; init; } = "";
    public DateTimeOffset? PlayedAt { get; init; }
    public string Map { get; init; } = "";
    public string Playlist { get; init; } = "";
    public string Score { get; init; } = "";
    public string Source { get; init; } = "";
    public bool Complete { get; init; }
    public List<RosterPlayer> Players { get; init; } = [];
}

public sealed class BanSnapshot
{
    public string? ProfileId { get; init; }
    public string Name { get; init; } = "";
    public bool UbisoftBanned { get; init; }
    public bool ReputationListed { get; init; }
    public bool Banned => UbisoftBanned || ReputationListed;
}

public enum AttributionCertainty
{
    Unknown,
    Likely,
    Confirmed,
}

public sealed class RollbackFinding
{
    public AttributionCertainty Certainty { get; init; }
    public string Headline { get; init; } = "";
    public string Detail { get; init; } = "";
    public string? PlayerId { get; init; }
    public string? PlayerName { get; init; }
    public string? MatchKey { get; init; }
    public string? MatchLabel { get; init; }
    public int RpDelta { get; init; }
    public string SeasonLabel { get; init; } = "";
}

public static class RollbackDetect
{
    public static RollbackSignal? Compare(RankSample previous, RankSample current)
    {
        var prevIds = Ids(previous.RecentMatchIds);
        var curIds = Ids(current.RecentMatchIds);
        var missing = prevIds.Where(id => !curIds.Contains(id)).ToList();
        var added = curIds.Where(id => !prevIds.Contains(id)).ToList();

        var winsDelta = current.Wins - previous.Wins;
        var lossesDelta = current.Losses - previous.Losses;
        var matchesDelta = current.Matches - previous.Matches;
        var rpDelta = previous.Rp is null || current.Rp is null ? 0 : current.Rp.Value - previous.Rp.Value;
        var newMatch = matchesDelta > 0 || added.Count > 0;
        var recordReversed = winsDelta < 0 || lossesDelta < 0 || matchesDelta < 0 || missing.Count > 0;
        var rpWithoutMatch = previous.Rp is not null && current.Rp is not null && rpDelta != 0
            && !newMatch && missing.Count == 0 && winsDelta == 0 && lossesDelta == 0 && matchesDelta == 0;
        var seasonChanged = !string.IsNullOrWhiteSpace(previous.SeasonKey) && !string.IsNullOrWhiteSpace(current.SeasonKey)
            && !previous.SeasonKey.Equals(current.SeasonKey, StringComparison.OrdinalIgnoreCase);

        if (seasonChanged || (!recordReversed && !rpWithoutMatch)) return null;

        var reason = missing.Count > 0
            ? "A ranked match disappeared from the recent history SiegeMaster had stored."
            : recordReversed
                ? "Wins, losses, or the match count moved backward."
                : "Ranked RP changed and no new match was played. Ubisoft does not publish a rollback event; this is inferred.";

        return new RollbackSignal
        {
            RpDelta = rpDelta,
            WinsDelta = winsDelta,
            LossesDelta = lossesDelta,
            MatchesDelta = matchesDelta,
            NewMatchPlayed = newMatch,
            MissingMatchIds = missing,
            Reason = reason,
        };
    }

    public static RankSample FromStats(PlayerHeader header, IReadOnlyList<MatchListItem> recent, DateTimeOffset at)
    {
        var ranked = header.Ranked;
        var ids = recent.Select(m => m.Id).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        return new RankSample
        {
            At = at,
            Rp = header.Flex?.Rp,
            Wins = ranked?.Wins ?? 0,
            Losses = ranked?.Losses ?? 0,
            Matches = ranked?.Matches ?? 0,
            LatestMatchId = ids.FirstOrDefault(),
            RecentMatchIds = ids,
            SeasonKey = SeasonKey(header),
            SeasonLabel = SeasonNotifications.Label(header),
        };
    }

    public static string SeasonKey(PlayerHeader header)
    {
        if (header.SeasonId > 0) return header.SeasonId.ToString();
        return string.IsNullOrWhiteSpace(header.SeasonLabel) ? "" : header.SeasonLabel.Trim();
    }

    static HashSet<string> Ids(IEnumerable<string> ids) =>
        new(ids.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.Ordinal);
}

public static class RollbackExplain
{
    public static RollbackFinding Explain(RollbackSignal signal, IReadOnlyList<StoredRoster> rosters, IReadOnlyList<BanSnapshot> bans)
    {
        var focus = signal.MissingMatchIds.Count == 0
            ? rosters.ToList()
            : rosters.Where(r => signal.MissingMatchIds.Contains(r.MatchKey)).ToList();
        if (focus.Count == 0) focus = rosters.ToList();

        var hits = new List<(BanSnapshot Ban, StoredRoster Roster)>();
        foreach (var roster in focus)
        {
            foreach (var player in roster.Players.Where(p => !p.Self))
            {
                var ban = bans.FirstOrDefault(b => Same(b, player));
                if (ban is not { Banned: true }) continue;
                if (hits.Any(h => Same(h.Ban, player))) continue;
                hits.Add((ban, roster));
            }
        }

        var rp = signal.RpDelta;
        var rpText = rp > 0 ? $"+{rp} RP restored" : rp < 0 ? $"{rp} RP" : "RP unchanged";
        if (hits.Count == 1)
        {
            var (ban, roster) = hits[0];
            var disappeared = signal.MissingMatchIds.Contains(roster.MatchKey);
            var certain = disappeared && roster.Complete && roster.Source == "api";
            var label = MatchLabel(roster);
            var name = string.IsNullOrWhiteSpace(ban.Name) ? "unknown" : ban.Name;
            var headline = certain
                ? $"Rollback: {rpText}, banned player {name} from your {label}"
                : $"Likely rollback: {rpText}, banned player {name} from your {label}";
            var why = certain
                ? "That match left the recent history, the roster was complete, and this is the only banned account on it."
                : roster.Complete
                    ? "Only one banned account is on the stored roster, but the match did not disappear from history or the roster did not come from the match API."
                    : "Only one banned account is on the stored roster, and that roster was incomplete, so this is not certain.";
            return new RollbackFinding
            {
                Certainty = certain ? AttributionCertainty.Confirmed : AttributionCertainty.Likely,
                Headline = headline,
                Detail = signal.Reason + " " + why + " Ban status is from stats.cc (Ubisoft ban flag and a reputation provider entry). reputation.gg is not queried.",
                PlayerId = ban.ProfileId,
                PlayerName = name,
                MatchKey = roster.MatchKey,
                MatchLabel = label,
            };
        }

        if (hits.Count > 1)
        {
            var names = string.Join(", ", hits.Select(h => h.Ban.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct());
            return new RollbackFinding
            {
                Certainty = AttributionCertainty.Unknown,
                Headline = $"Rollback detected ({rpText}). More than one banned account is in the stored matches.",
                Detail = signal.Reason + " Banned accounts seen: " + names + ". Attribution is not certain. Ban status is from stats.cc. reputation.gg is not queried.",
                MatchLabel = MatchLabel(hits[0].Roster),
            };
        }

        return new RollbackFinding
        {
            Certainty = AttributionCertainty.Unknown,
            Headline = $"Rollback detected ({rpText}). No stored roster identifies a banned account.",
            Detail = signal.Reason + " Save a scoreboard (scan or paste) or load match history with a stats.cc key so the next check can name a player. This app does not query reputation.gg.",
        };
    }

    public static string MatchLabel(StoredRoster roster)
    {
        var map = string.IsNullOrWhiteSpace(roster.Map) ? "ranked" : roster.Map;
        var date = roster.PlayedAt?.ToLocalTime().ToString("MMM d") ?? "an unknown date";
        var score = string.IsNullOrWhiteSpace(roster.Score) ? "" : " " + roster.Score;
        var playlist = string.IsNullOrWhiteSpace(roster.Playlist) ? "" : " " + roster.Playlist;
        return $"{map}{playlist} match on {date}{score}";
    }

    static bool Same(BanSnapshot ban, RosterPlayer player)
    {
        if (!string.IsNullOrEmpty(ban.ProfileId) && !string.IsNullOrEmpty(player.ProfileId)
            && string.Equals(ban.ProfileId, player.ProfileId, StringComparison.OrdinalIgnoreCase))
            return true;
        return !string.IsNullOrWhiteSpace(ban.Name) && !string.IsNullOrWhiteSpace(player.Name)
            && string.Equals(ban.Name, player.Name, StringComparison.OrdinalIgnoreCase);
    }
}

public static class AvatarUrls
{
    public static string? ForProfile(string? profileId)
    {
        if (!Guid.TryParse(profileId, out var id) || id == Guid.Empty) return null;
        return "https://ubisoft-avatars.akamaized.net/" + id.ToString("D") + "/default_146_146.png";
    }
}

public static class BanLabels
{
    public static string Profile(BanInfo bans)
    {
        if (bans.UbisoftActive && bans.ReputationListed) return "Ubisoft ban · reputation.gg";
        if (bans.UbisoftActive) return "Ubisoft ban";
        if (bans.ReputationListed) return "reputation.gg";
        return "No active Ubisoft ban";
    }

    public static string Row(bool ubisoft, bool reputation)
    {
        if (ubisoft && reputation) return "Ubi · Rep";
        if (ubisoft) return "Ubi";
        if (reputation) return "Rep";
        return "";
    }
}
