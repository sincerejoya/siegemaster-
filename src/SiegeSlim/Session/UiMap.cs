using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

public static class UiMap
{
    public static void ApplyHome(HomeModel home, HomeDashboard dash, RateLine? previous)
    {
        home.MatchesPlayed = dash.Current.Matches.ToString();
        home.MatchesCompare = Fmt.CompareCount(dash.Current.Matches, previous?.Matches);
        home.MatchesUp = previous is null || dash.Current.Matches >= previous.Matches;
        home.WinRate = Fmt.Wr(dash.Current.Wr);
        home.WinCompare = Fmt.CompareRatio(dash.Current.Wr, previous?.Wr, true);
        home.WinUp = Fmt.Up(dash.Current.Wr, previous?.Wr) || previous is null;
        home.Kd = Fmt.Kd(dash.Current.Kd);
        home.KdCompare = Fmt.CompareRatio(dash.Current.Kd, previous?.Kd, false);
        home.KdUp = Fmt.Up(dash.Current.Kd, previous?.Kd) || previous is null;
        home.Damage = dash.DamagePerRound is null ? "—" : dash.DamagePerRound.Value.ToString("0");
        home.DamageCompare = dash.DamagePerRound is null ? "Not in the stats feed" : "";
        home.MatchesTrend = dash.MatchesTrend;
        home.KdTrend = dash.KdTrend;
        home.Operators = dash.TopOperators.Select(Op).ToList();
        home.Maps = dash.TopMaps.Select(Map).ToList();
    }

    public static void ApplyMatches(HomeModel home, IReadOnlyList<MatchListItem> matches)
    {
        home.MatchRows = matches.Select(m => new MatchRow
        {
            When = m.Started.ToLocalTime().ToString("MMM d HH:mm"),
            Map = m.Map,
            Playlist = m.Playlist,
            Score = m.ScoreFor + "-" + m.ScoreAgainst,
            Kd = Fmt.Kd(m.Kd),
            Outcome = m.Outcome,
        }).ToList();
    }

    public static void ApplyBoard(BoardModel board, LeaderboardPage page, Distribution? dist)
    {
        board.PageLabel = page.Page + " / " + Math.Max(1, page.TotalPages);
        board.Rows = page.Rows.Select(r =>
        {
            var up = r.PositionDelta > 0;
            var down = r.PositionDelta < 0;
            return new BoardRow
            {
                Delta = up ? "▲" : down ? "▼" : "•",
                DeltaColor = up ? "#3dcc7a" : down ? "#f05252" : "#8b8d93",
                Rank = r.Position.ToString(),
                Name = r.Player.Username,
                Initial = r.Player.Username.Length == 0 ? "?" : r.Player.Username[..1].ToUpperInvariant(),
                ProfileId = r.Player.ProfileId,
                Url = AvatarUrls.ForProfile(r.Player.UserId) ?? AvatarUrls.ForProfile(r.Player.ProfileId) ?? "",
                Platform = r.Player.PlatformLabel,
                Level = r.Player.Level.ToString(),
                WinRate = Fmt.Wr(r.Wr),
                Kd = Fmt.Kd(r.Kd),
                Rp = r.Rp?.ToString("N0") ?? "—",
                Badge = r.Player.Flex?.Name ?? "—",
                BadgeColor = r.Player.Flex?.Color ?? "#8b8d93",
            };
        }).ToList();
        if (dist is { Bars.Count: > 0 })
        {
            var max = Math.Max(1, dist.Bars.Max(b => b.Count));
            board.Bars = dist.Bars.Select(b => new RankBarVm
            {
                Height = 16 + 90.0 * b.Count / max,
                Color = b.Color,
                Label = Short(b.Name),
                RankName = b.Name,
            }).ToList();
        }
    }

    public static void ApplyProfile(ProfileModel model, ProfilePageData page)
    {
        var header = page.Header;
        model.ProfileId = header.ProfileId;
        model.Url = AvatarUrls.ForProfile(header.UserId) ?? AvatarUrls.ForProfile(header.ProfileId) ?? "";
        model.Name = header.Username;
        model.Level = header.Level.ToString();
        model.Platform = header.PlatformLabel;
        model.LastPlayed = header.LastPlayed is null ? "Last played unknown" : "Last played " + header.LastPlayed.Value.ToLocalTime().ToString("MMM d HH:mm");
        model.RankName = header.Flex?.Name ?? "Unranked";
        model.RankColor = header.Flex?.Color ?? "#8b8d93";
        model.Rp = header.Flex?.Rp is null ? "" : header.Flex.Rp.Value.ToString("N0") + " RP";
        model.Kd = Fmt.Kd(header.Ranked?.Kd);
        model.WinRate = Fmt.Wr(header.Ranked?.Wr);
        model.Headshot = Fmt.Wr(header.Hs);
        model.BanText = BanLabels.Profile(header.Bans);
        model.BanColor = header.Bans.UbisoftActive || header.Bans.ReputationListed ? "#f05252" : "#9a9aa3";
        model.ReputationUrl = header.Bans.ReputationProfileUrl;
        var ops = page.TopAttack.Concat(page.TopDefense).Take(4).Select(Op).ToList();
        model.TopOperators = ops;
        model.TopOps = ops.Count == 0 ? "—" : string.Join(" · ", ops.Select(o => o.Name));
        model.Modes = page.Modes.Select(m => new ModeRow
        {
            Mode = m.Name,
            Kd = Fmt.Kd(m.Kd),
            WinRate = Fmt.Wr(m.Wr),
            Matches = "",
        }).ToList();
        model.Sessions = page.SessionRank;
        model.WeekMatches = page.Past7Days.Matches.ToString();
        model.WeekStreak = page.Past7Days.Streak is null ? "—" : (page.Past7Days.Streak > 0 ? "W" : "L") + Math.Abs(page.Past7Days.Streak.Value);
        model.WeekRp = page.Past7Days.RankPointsDelta is null ? "—" : (page.Past7Days.RankPointsDelta > 0 ? "+" : "") + page.Past7Days.RankPointsDelta;
        model.WeekWr = Fmt.Wr(page.Past7Days.Wr);
        model.WeekKd = Fmt.Kd(page.Past7Days.Kd);
        model.WeekKpm = Fmt.Num(page.Past7Days.Kpm, "0.00");
    }

    public static void ApplySeasons(ProfileModel model, IReadOnlyList<SeasonRow> rows)
    {
        model.Seasons = rows.Select(row => new SeasonVm
        {
            Name = string.IsNullOrWhiteSpace(row.SeasonName) ? row.Season : row.SeasonName,
            Flex = row.Flex?.Name ?? "—",
            FlexColor = row.Flex?.Color ?? "#8b8d93",
            FlexRp = row.Flex?.Rp is null ? "" : row.Flex.Rp.Value.ToString("N0") + " RP",
            Solo = row.Solo?.Name ?? "—",
            SoloColor = row.Solo?.Color ?? "#8b8d93",
            SoloRp = row.Solo?.Rp is null ? "" : row.Solo.Rp.Value.ToString("N0") + " RP",
        }).ToList();
    }

    public static void ApplyMet(ProfileModel model, IReadOnlyList<MetPlayer> players)
    {
        model.Encounters = players.Select(player => new MetVm
        {
            Name = player.Name,
            ProfileId = player.ProfileId ?? "",
            Url = AvatarUrls.ForProfile(player.ProfileId) ?? "",
            Matches = player.Matches.ToString(),
            Last = player.LastPlayed is null ? "" : player.LastPlayed.Value.ToLocalTime().ToString("MMM d"),
            Map = player.LastMap,
        }).ToList();
    }

    public static void ApplyOperatorList(ProfileModel model, IReadOnlyList<OperatorStat> ops) =>
        model.Operators = ops.Select(Op).ToList();

    public static void ApplyMapList(ProfileModel model, IReadOnlyList<MapStat> maps) =>
        model.Maps = maps.Select(Map).ToList();

    public static void ApplyPlatforms(ProfileModel model, ProfilePageData page)
    {
        var headers = new List<PlayerHeader> { page.Header };
        headers.AddRange(page.OtherPlatforms);
        model.Slices = GamePlatforms.Keys.Select(key =>
        {
            var hit = headers.FirstOrDefault(h => GamePlatforms.Normalize(h.Platform) == key && h.ProfileId.Length > 0);
            return new PlatformSlice
            {
                Key = key,
                Linked = hit is not null,
                ProfileId = hit?.ProfileId ?? "",
                RankName = hit?.Flex?.Name ?? "",
                RankColor = hit?.Flex?.Color ?? "",
                Rp = hit?.Flex?.Rp is int rp ? rp.ToString("N0") + " RP" : "",
                Kd = Fmt.Kd(hit?.Ranked?.Kd),
                WinRate = Fmt.Wr(hit?.Ranked?.Wr),
                Level = hit is null ? "" : hit.Level.ToString(),
            };
        }).ToList();
        model.PlatformKey = GamePlatforms.Normalize(page.Header.Platform);
        model.Platform = GamePlatforms.Label(model.PlatformKey);
        model.PlatformNote = "";
    }

    public static void ApplyAlts(ProfileModel model, ProfilePageData page)
    {
        var list = new List<AltVm>();
        foreach (var other in page.OtherPlatforms)
        {
            if (string.Equals(other.ProfileId, page.Header.ProfileId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(other.Platform, page.Header.Platform, StringComparison.OrdinalIgnoreCase))
                continue;
            list.Add(new AltVm
            {
                Name = other.Username,
                Platform = other.PlatformLabel,
                Detail = other.Flex?.Name ?? "Other platform",
                ProfileId = other.ProfileId,
                Url = AvatarUrls.ForProfile(other.UserId) ?? AvatarUrls.ForProfile(other.ProfileId) ?? "",
            });
        }
        foreach (var alias in page.Aliases)
        {
            if (string.IsNullOrWhiteSpace(alias) || alias.Equals(page.Header.Username, StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new AltVm
            {
                Name = alias,
                Platform = page.Header.PlatformLabel,
                Detail = "Previous name",
                ProfileId = page.Header.ProfileId,
                Url = model.Url,
            });
        }
        model.Alts = list;
    }

    public static void ApplyLive(LiveModel model, LiveMatch match)
    {
        model.Status = match.StatusText;
        model.Playlist = string.IsNullOrWhiteSpace(match.Playlist) ? model.Playlist : match.Playlist;
        model.Map = string.IsNullOrWhiteSpace(match.Map) ? model.Map : match.Map;
        model.TeamA = match.TeamA.Select(Row).ToList();
        model.TeamB = match.TeamB.Select(Row).ToList();
        model.AvgA = "Avg  KD " + match.AverageA.Kd + "   WR " + match.AverageA.Wr + "   KPM " + match.AverageA.Kpm;
        model.AvgB = "Avg  KD " + match.AverageB.Kd + "   WR " + match.AverageB.Wr + "   KPM " + match.AverageB.Kpm;
        model.Rounds = match.Rounds.Select(r => new RoundMarkVm
        {
            Text = string.IsNullOrWhiteSpace(r.Side) ? r.Result : r.Side,
            Color = r.Result.Contains("loss", StringComparison.OrdinalIgnoreCase) || r.Result == "L" ? "#f05252" : "#3dcc7a",
        }).ToList();
    }

    public static StoredRoster RosterFrom(LiveMatch match, string key, string? score)
    {
        var players = match.TeamA.Concat(match.TeamB)
            .Where(r => !string.IsNullOrWhiteSpace(r.Name) && r.Name != "?")
            .Select(r => new RosterPlayer { ProfileId = r.ProfileId, Name = r.Name, Self = r.IsSelf })
            .ToList();
        return new StoredRoster
        {
            MatchKey = key,
            PlayedAt = match.EndedAt ?? DateTimeOffset.UtcNow,
            Map = match.Map ?? "",
            Playlist = match.Playlist ?? "",
            Score = score ?? "",
            Source = string.IsNullOrWhiteSpace(match.Source) ? "manual" : match.Source,
            Complete = players.Count >= 8 && match.Source == "api",
            Players = players,
        };
    }

    public static LivePlayer Row(LiveRow row) => new()
    {
        Name = row.Unknown ? (string.IsNullOrWhiteSpace(row.Name) ? "?" : row.Name) : row.Name,
        ProfileId = row.ProfileId ?? "",
        Url = AvatarUrls.ForProfile(row.ProfileId) ?? "",
        Flex = row.Flex,
        FlexColor = row.FlexColor,
        Solo = row.Solo,
        SoloColor = row.SoloColor,
        Level = row.Level,
        Matches = row.Matches,
        WinRate = row.Wr,
        Kd = row.Kd,
        Kpm = row.Kpm,
        Hs = row.Hs,
        Atk = Join(row.Atk1, row.Atk2),
        Def = Join(row.Def1, row.Def2),
        Max = row.MaxRank,
        MaxColor = row.MaxColor,
        Ban = BanLabels.Row(row.UbisoftBan, row.ReputationBan),
        Hidden = row.Unknown,
    };

    static string Join(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || a == "—") return string.IsNullOrWhiteSpace(b) || b == "—" ? "" : b;
        if (string.IsNullOrWhiteSpace(b) || b == "—") return a;
        return a + ", " + b;
    }

    static OpRow Op(OperatorStat op) => new()
    {
        Name = op.Name,
        Side = op.Side.StartsWith("att", StringComparison.OrdinalIgnoreCase) ? "ATK" : op.Side.StartsWith("def", StringComparison.OrdinalIgnoreCase) ? "DEF" : op.Side,
        Rounds = op.Rounds.ToString(),
        WinRate = Fmt.Wr(op.Wr),
        Kd = Fmt.Kd(op.Kd),
    };

    static MapRow Map(MapStat map) => new()
    {
        Name = map.Name,
        Matches = map.Matches.ToString(),
        WinRate = Fmt.Wr(map.Wr),
        Kd = Fmt.Kd(map.Kd),
    };

    static string Short(string name)
    {
        if (name.Contains("champion", StringComparison.OrdinalIgnoreCase)) return "Ch";
        return name.Length == 0 ? "" : name[..1].ToUpperInvariant();
    }
}
