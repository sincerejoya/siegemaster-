namespace SiegeSlim.Core;

public sealed class HistoryPlayer
{
    public string Name { get; init; } = "";
    public string ProfileId { get; init; } = "";
    public string Rank { get; init; } = "";
    public string RankColor { get; init; } = "#8b8d93";
    public string Operator { get; init; } = "";
    public string Kills { get; init; } = "";
    public string Deaths { get; init; } = "";
    public string Assists { get; init; } = "";
    public string Kd { get; init; } = "";
    public string Hs { get; init; } = "";
    public string Score { get; init; } = "";
    public string Ban { get; init; } = "";
}

public sealed class HistoryRound
{
    public string Side { get; init; } = "";
    public string Result { get; init; } = "";
    public string Color => Result is "L" or "loss" ? "#f05252" : "#3dcc7a";
}

public sealed class HistoryMatch
{
    public string Id { get; init; } = "";
    public string Map { get; init; } = "";
    public string Playlist { get; init; } = "";
    public string When { get; init; } = "";
    public string Outcome { get; init; } = "";
    public string OutcomeColor { get; init; } = "#3dcc7a";
    public string Score { get; init; } = "";
    public string Rp { get; init; } = "";
    public string RpColor { get; init; } = "#3dcc7a";
    public string Rank { get; init; } = "";
    public string RankColor { get; init; } = "#8b8d93";
    public string Kills { get; init; } = "";
    public string Deaths { get; init; } = "";
    public string Assists { get; init; } = "";
    public string Kd { get; init; } = "";
    public string Hs { get; init; } = "";
    public string Operators { get; init; } = "";
    public string Duration { get; init; } = "";
    public string Server { get; init; } = "";
    public string StatsUrl { get; init; } = "";
    public bool Expanded { get; set; }
    public List<HistoryRound> Rounds { get; set; } = [];
    public List<HistoryPlayer> TeamA { get; set; } = [];
    public List<HistoryPlayer> TeamB { get; set; } = [];

    public void Apply(LiveMatch live)
    {
        TeamA = live.TeamA.Select(FromRow).ToList();
        TeamB = live.TeamB.Select(FromRow).ToList();
        Rounds = live.Rounds.Select(round => new HistoryRound
        {
            Side = string.IsNullOrWhiteSpace(round.Side) ? round.Result : round.Side,
            Result = round.Result,
        }).ToList();
    }

    static HistoryPlayer FromRow(LiveRow row) => new()
    {
        Name = row.Name,
        ProfileId = row.ProfileId ?? "",
        Rank = row.Flex,
        RankColor = row.FlexColor,
        Operator = row.Atk1 is "—" or "" ? row.Def1 : row.Atk1,
        Kills = row.Kills,
        Deaths = row.Deaths,
        Assists = row.Assists,
        Kd = row.Kd,
        Hs = row.Hs,
        Ban = row.UbisoftBan || row.ReputationBan ? "Banned" : "",
    };

    public static void Toggle(IList<HistoryMatch> rows, HistoryMatch row)
    {
        var open = !row.Expanded;
        foreach (var item in rows) item.Expanded = false;
        row.Expanded = open;
    }

    public static List<HistoryMatch> FromItems(IEnumerable<MatchListItem> items, string? username, string? profileId, DateTimeOffset? now = null)
    {
        var clock = now ?? DateTimeOffset.UtcNow;
        return items.Select(item => new HistoryMatch
        {
            Id = item.Id,
            Map = item.Map,
            Playlist = string.IsNullOrWhiteSpace(item.Playlist) ? item.Mode : item.Playlist,
            When = Ago(item.Ended == default ? item.Started : item.Ended, clock),
            Outcome = item.Outcome.Equals("loss", StringComparison.OrdinalIgnoreCase) || item.Outcome == "L" ? "Loss" : "Win",
            OutcomeColor = item.Outcome.Equals("loss", StringComparison.OrdinalIgnoreCase) || item.Outcome == "L" ? "#f05252" : "#3dcc7a",
            Score = item.ScoreFor + " - " + item.ScoreAgainst,
            Rp = StatsCcLinks.Rp(item.RpDelta),
            RpColor = item.RpDelta is < 0 ? "#f05252" : "#3dcc7a",
            Rank = item.Rank,
            RankColor = RankStyle.ColorFor(item.Rank),
            Kills = item.Kills.ToString(),
            Deaths = item.Deaths.ToString(),
            Assists = item.Assists.ToString(),
            Kd = item.Kd?.ToString("0.00") ?? "",
            Hs = HsText(item.Hs),
            Operators = item.Operators,
            Duration = Length(item.Started, item.Ended),
            StatsUrl = StatsCcLinks.ForMatch(item.Id, username, profileId),
        }).ToList();
    }

    public static List<HistoryMatch> FromRosters(IEnumerable<StoredRoster> rosters, string? username, string? profileId)
    {
        return rosters.Select(roster =>
        {
            var allies = roster.Players.Where(p => p.Team is null or 0).ToList();
            var enemies = roster.Players.Where(p => p.Team == 1).ToList();
            if (enemies.Count == 0 && allies.Count > 5)
            {
                enemies = allies.Skip(5).ToList();
                allies = allies.Take(5).ToList();
            }
            return new HistoryMatch
            {
                Id = roster.MatchKey,
                Map = roster.Map,
                Playlist = roster.Playlist,
                When = roster.PlayedAt?.ToLocalTime().ToString("MMM d HH:mm") ?? "",
                Score = roster.Score,
                Outcome = "Played",
                StatsUrl = StatsCcLinks.ForMatch(roster.MatchKey, username, profileId),
                TeamA = allies.Select(Player).ToList(),
                TeamB = enemies.Select(Player).ToList(),
            };
        }).ToList();
    }

    static HistoryPlayer Player(RosterPlayer player) => new()
    {
        Name = player.Name,
        ProfileId = player.ProfileId ?? "",
    };

    static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        if (at == default) return "";
        var delta = now - at;
        if (delta < TimeSpan.Zero) delta = TimeSpan.Zero;
        if (delta < TimeSpan.FromHours(1)) return Math.Max(1, (int)delta.TotalMinutes) + "m ago";
        if (delta < TimeSpan.FromHours(36)) return (int)delta.TotalHours + "h ago";
        return at.ToLocalTime().ToString("MMM d HH:mm");
    }

    static string Length(DateTimeOffset start, DateTimeOffset end)
    {
        if (start == default || end == default || end <= start) return "";
        var span = end - start;
        return (int)span.TotalMinutes + " min";
    }

    static string HsText(double? hs)
    {
        if (hs is null) return "";
        var value = hs.Value <= 1 ? hs.Value * 100 : hs.Value;
        return value.ToString("0") + "%";
    }
}
