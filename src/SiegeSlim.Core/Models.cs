namespace SiegeSlim.Core;

public sealed class CatalogEntry
{
    public string Slug { get; init; } = "";
    public string Name { get; init; } = "";
    public override string ToString() => Name;
}

public sealed class BoardDefinition
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Route { get; init; } = "ranked";
    public string? Playlist { get; init; }
    public List<CatalogEntry> Stats { get; init; } = [];
    public override string ToString() => Label;
}

public sealed class GameCatalog
{
    public List<CatalogEntry> Seasons { get; init; } = [];
    public string? CurrentSeason { get; init; }
    public List<CatalogEntry> Playlists { get; init; } = [];
    public List<CatalogEntry> Maps { get; init; } = [];
    public List<BoardDefinition> Boards { get; init; } = [];
    public Dictionary<string, string> RankNames { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> OperatorSides { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> OperatorNames { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> MapNames { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> PlaylistNames { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, (DateTimeOffset Start, DateTimeOffset End)> SeasonWindows { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public string RankName(string? slug) =>
        slug is null ? "—" : RankNames.TryGetValue(slug, out var n) ? n : RankStyle.Humanize(slug);

    public string OperatorName(string? slug) =>
        slug is null ? "—" : OperatorNames.TryGetValue(slug, out var n) ? n : RankStyle.Humanize(slug);

    public string MapName(string? slug) =>
        slug is null ? "—" : MapNames.TryGetValue(slug, out var n) ? n : RankStyle.Humanize(slug);

    public string PlaylistName(string? slug) =>
        slug is null ? "All" : PlaylistNames.TryGetValue(slug, out var n) ? n : RankStyle.Humanize(slug);

    public string? OperatorSide(string? slug) =>
        slug is not null && OperatorSides.TryGetValue(slug, out var s) ? s : null;
}

public sealed class BanInfo
{
    public bool UbisoftActive { get; init; }
    public string? UbisoftReason { get; init; }
    public bool ReputationListed { get; init; }
    public string? ReputationReason { get; init; }
    public string? ReputationReportUrl { get; init; }
    public string ReputationProfileUrl { get; init; } = "https://reputation.gg/";
}

public sealed class RankChip
{
    public string Slug { get; init; } = "";
    public string Name { get; init; } = "—";
    public int? Rp { get; init; }
    public string Color { get; init; } = "#8b8d93";
    public bool Unknown { get; init; }
    /// <summary>True when this is the best of every season, not only the current one.</summary>
    public bool Lifetime { get; init; }
}

public sealed class RateLine
{
    public int Matches { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
    public int Kills { get; init; }
    public int Deaths { get; init; }
    public int? Rounds { get; init; }
    public double? Kd { get; init; }
    public double? Wr { get; init; }
    public double? Hs { get; init; }
    public double? Kpm { get; init; }
    public int? RankPointsDelta { get; init; }
    public int? Streak { get; init; }
    public double? DamagePerRound { get; init; }

    public static RateLine FromCounts(int kills, int deaths, int wins, int losses, int matches = 0)
    {
        var played = matches > 0 ? matches : wins + losses;
        return new RateLine
        {
            Matches = played,
            Wins = wins,
            Losses = losses,
            Kills = kills,
            Deaths = deaths,
            Kd = Math.Round(kills / (double)Math.Max(1, deaths), 2),
            Wr = wins + losses == 0 ? null : Math.Round(100.0 * wins / (wins + losses), 2),
        };
    }
}

public sealed class PlayerHeader
{
    public string ProfileId { get; init; } = "";
    public string UserId { get; init; } = "";
    public string Username { get; init; } = "";
    public string Platform { get; init; } = "pc";
    public int Level { get; set; }
    public bool Hidden { get; init; }
    public string? AvatarUrl { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
    public BanInfo Bans { get; init; } = new();
    public RankChip? Flex { get; init; }
    public RankChip? Solo { get; init; }
    public RankChip? MaxFlex { get; set; }
    public RankChip? MaxSolo { get; init; }
    public int SeasonId { get; init; }
    public string SeasonLabel { get; init; } = "";
    public double? Hs { get; set; }
    public RateLine? Ranked { get; init; }
    public RateLine? RankedSolo { get; init; }
    public RateLine? Casual { get; init; }
    public RateLine? Unranked { get; init; }
    public RateLine? Arcade { get; init; }

    public RateLine? RatesFor(string? playlist)
    {
        var key = (playlist ?? "").Trim().ToLowerInvariant();
        if (key.Contains("quick") || key.Contains("casual")) return Casual ?? Unranked ?? Ranked;
        if (key.Contains("unranked") || key.Contains("standard")) return Unranked ?? Casual ?? Ranked;
        if (key.Contains("arcade") || key.Contains("deathmatch") || key.Contains("free")) return Arcade ?? Casual ?? Unranked ?? Ranked;
        return Ranked ?? Casual ?? Unranked ?? Arcade;
    }
    public string PlatformLabel => Platform switch
    {
        "pc" or "uplay" => "PC",
        "psn" or "ps4" or "ps5" => "PS",
        "xbl" or "xbox" or "xb1" or "xsx" => "XB",
        _ => Platform.ToUpperInvariant(),
    };
}

public sealed class SearchHit
{
    public PlayerHeader Player { get; init; } = new();
    public string MatchType { get; init; } = "username";
}

public sealed class OperatorStat
{
    public string Slug { get; init; } = "";
    public string Name { get; init; } = "";
    public string Side { get; init; } = "unknown";
    public int Rounds { get; init; }
    public double? Kd { get; init; }
    public double? Wr { get; init; }
    public int Kills { get; init; }
    public int Deaths { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
}

public sealed class MapStat
{
    public string Slug { get; init; } = "";
    public string Name { get; init; } = "";
    public int Matches { get; init; }
    public double? Kd { get; init; }
    public double? Wr { get; init; }
}

public sealed class MatchListItem
{
    public string Id { get; init; } = "";
    public string Map { get; init; } = "";
    public string Playlist { get; init; } = "";
    public string Mode { get; init; } = "";
    public DateTimeOffset Started { get; init; }
    public DateTimeOffset Ended { get; init; }
    public int Kills { get; init; }
    public int Deaths { get; init; }
    public int Assists { get; init; }
    public double? Kd { get; init; }
    public double? Hs { get; init; }
    public string Rank { get; init; } = "";
    public string Operators { get; init; } = "";
    public string Outcome { get; init; } = "";
    public int ScoreFor { get; init; }
    public int ScoreAgainst { get; init; }
    public int? RpDelta { get; init; }
}

public sealed class ChartPoint
{
    public string Label { get; init; } = "";
    public double Value { get; init; }
    public DateTimeOffset? At { get; init; }
}

public sealed class HomeDashboard
{
    public RateLine Current { get; init; } = new();
    public RateLine? PreviousSeason { get; init; }
    public double? DamagePerRound { get; init; }
    public List<ChartPoint> MatchesTrend { get; init; } = [];
    public List<ChartPoint> KdTrend { get; init; } = [];
    public List<OperatorStat> TopOperators { get; init; } = [];
    public List<MapStat> TopMaps { get; init; } = [];
    public List<MatchListItem> Matches { get; init; } = [];
}

public sealed class ModeRate
{
    public string Name { get; init; } = "";
    public double? Kd { get; init; }
    public double? Wr { get; init; }
}

public sealed class ProfilePageData
{
    public PlayerHeader Header { get; init; } = new();
    public List<PlayerHeader> OtherPlatforms { get; init; } = [];
    public List<ModeRate> Modes { get; init; } = [];
    public List<OperatorStat> TopAttack { get; init; } = [];
    public List<OperatorStat> TopDefense { get; init; } = [];
    public RateLine Past7Days { get; init; } = new();
    public List<ChartPoint> SessionRank { get; init; } = [];
    public List<string> Aliases { get; init; } = [];
}

public sealed class EncounterRow
{
    public PlayerHeader Player { get; init; } = new();
    public int Count { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
}

public sealed class SeasonRow
{
    public string Season { get; init; } = "";
    public string SeasonName { get; init; } = "";
    public RankChip? Flex { get; init; }
    public RankChip? Solo { get; init; }
}

public sealed class LeaderboardRow
{
    public int Position { get; init; }
    public int PositionDelta { get; init; }
    public PlayerHeader Player { get; init; } = new();
    public double? Wr { get; init; }
    public double? Kd { get; init; }
    public int? Rp { get; init; }
    public double Value { get; init; }
}

public sealed class LeaderboardPage
{
    public List<LeaderboardRow> Rows { get; init; } = [];
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; }
    public int TotalItems { get; init; }
    public DateTimeOffset? Updated { get; init; }
}

public sealed class RankBar
{
    public string RankSlug { get; init; } = "";
    public string Name { get; init; } = "";
    public string Color { get; init; } = "#8b8d93";
    public int Count { get; init; }
}

public sealed class Distribution
{
    public List<RankBar> Bars { get; init; } = [];
    public int Total { get; init; }
    public DateTimeOffset? Updated { get; init; }
}

public sealed class LiveRow
{
    public string Name { get; init; } = "?";
    public string? ProfileId { get; init; }
    public bool Unknown { get; init; }
    public bool IsSelf { get; init; }
    public string Level { get; init; } = "?";
    public string Flex { get; init; } = "?";
    public string FlexColor { get; init; } = "#8b8d93";
    public string Solo { get; init; } = "?";
    public string SoloColor { get; init; } = "#8b8d93";
    public string MaxRank { get; init; } = "?";
    public string MaxColor { get; init; } = "#8b8d93";
    public string MaxTip { get; init; } = "";
    public string Matches { get; init; } = "?";
    public string Wr { get; init; } = "?";
    public string Kd { get; init; } = "?";
    public string Kpm { get; init; } = "?";
    public string Hs { get; init; } = "?";
    public string Atk1 { get; init; } = "—";
    public string Atk2 { get; init; } = "—";
    public string Def1 { get; init; } = "—";
    public string Def2 { get; init; } = "—";
    public string Kills { get; init; } = "?";
    public string Deaths { get; init; } = "?";
    public string Assists { get; init; } = "?";
    public string MatchKd { get; init; } = "?";
    public string Score { get; init; } = "?";
    public string Ping { get; init; } = "?";
    public string Operator { get; init; } = "?";
    public bool UbisoftBan { get; init; }
    public bool ReputationBan { get; init; }
    public string ReputationUrl { get; init; } = "https://reputation.gg/";
    public double? KdValue { get; init; }
    public double? WrValue { get; init; }
    public double? KpmValue { get; init; }
    public int? MatchesValue { get; init; }
    public int Team { get; init; }
}

public sealed class TeamAverage
{
    public string Matches { get; init; } = "—";
    public string Kd { get; init; } = "—";
    public string Kpm { get; init; } = "—";
    public string Wr { get; init; } = "—";
}

public sealed class RoundMark
{
    public int Index { get; init; }
    public string Side { get; init; } = "";
    public string Result { get; init; } = "";
}

public sealed class LiveMatch
{
    public string? MatchId { get; init; }
    public string? Map { get; set; }
    public string? Playlist { get; set; }
    public bool FreeForAll { get; set; }
    public string Source { get; set; } = "";
    public string StatusText { get; set; } = "";
    public bool InMatch { get; set; }
    public int YourTeam { get; init; }
    public List<LiveRow> TeamA { get; init; } = [];
    public List<LiveRow> TeamB { get; init; } = [];
    public TeamAverage AverageA { get; set; } = new();
    public TeamAverage AverageB { get; set; } = new();
    public List<RoundMark> Rounds { get; init; } = [];
    public DateTimeOffset? EndedAt { get; init; }
}

public sealed class PresenceSnapshot
{
    public bool SignedIn { get; set; }
    public bool Online { get; set; }
    public bool InSiege { get; set; }
    public string Phase { get; set; } = "unknown";
    public string Activity { get; set; } = "";
    public List<string> Names { get; set; } = [];
}

public sealed class ProgressPoint
{
    public DateTimeOffset At { get; init; }
    public string? RankSlug { get; init; }
    public int? RankPoints { get; init; }
    public double? Kd { get; init; }
    public double? Wr { get; init; }
    public int? Level { get; init; }
}
