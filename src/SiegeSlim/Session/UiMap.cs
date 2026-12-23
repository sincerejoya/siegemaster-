using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

public static class UiMap
{
    public static void ApplyLive(LiveModel model, LiveMatch match)
    {
        model.Status = match.StatusText;
        model.Playlist = string.IsNullOrWhiteSpace(match.Playlist) ? model.Playlist : match.Playlist;
        model.FreeForAll = match.FreeForAll || ScoreboardLayout.IsFreeForAllText(model.Playlist);
        model.Map = string.IsNullOrWhiteSpace(match.Map) ? "" : match.Map;
        model.HasMap = MapThumbnails.Key(model.Map) is not null;
        var missingMatch = match.TeamA.Concat(match.TeamB).All(r => string.IsNullOrWhiteSpace(r.Kills) || r.Kills is "—" or "?");
        model.MatchNote = missingMatch ? "This Match fills in when the scoreboard OCR or replay includes K/D/A." : "";
        model.TeamA = match.TeamA.Select(Row).ToList();
        model.TeamB = match.TeamB.Select(Row).ToList();
        model.AvgA = "Team avg   KD " + match.AverageA.Kd + "  ·  WR " + match.AverageA.Wr + "  ·  KPM " + match.AverageA.Kpm;
        model.AvgB = "Team avg   KD " + match.AverageB.Kd + "  ·  WR " + match.AverageB.Wr + "  ·  KPM " + match.AverageB.Kpm;
        model.AvgLobby = model.FreeForAll ? "Lobby avg   KD " + match.AverageA.Kd + "  ·  WR " + match.AverageA.Wr + "  ·  KPM " + match.AverageA.Kpm : "";
        model.Rounds = match.Rounds.Select(r => new RoundMarkVm
        {
            Text = string.IsNullOrWhiteSpace(r.Side) ? r.Result : r.Side,
            Color = r.Result.Contains("loss", StringComparison.OrdinalIgnoreCase) || r.Result == "L" ? "#f05252" : "#3dcc7a",
        }).ToList();
    }

    public static StoredRoster RosterFrom(LiveMatch match, string key, string? score)
    {
        var players = match.TeamA
            .Where(r => !string.IsNullOrWhiteSpace(r.Name) && r.Name != "?")
            .Select(r => new RosterPlayer { ProfileId = r.ProfileId, Name = r.Name, Self = r.IsSelf, Team = 0 })
            .Concat(match.TeamB
                .Where(r => !string.IsNullOrWhiteSpace(r.Name) && r.Name != "?")
                .Select(r => new RosterPlayer { ProfileId = r.ProfileId, Name = r.Name, Self = r.IsSelf, Team = 1 }))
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
        IsSelf = row.IsSelf,
        Url = SampleAvatar(row) ?? AvatarUrls.ForProfile(row.ProfileId) ?? "",
        Flex = Dash(row.Flex),
        FlexColor = row.FlexColor,
        FlexTip = string.IsNullOrWhiteSpace(row.Flex) || row.Flex is "?" or "—" ? "Flex rank unavailable" : "Flex · " + row.Flex,
        Solo = row.Solo,
        SoloColor = row.SoloColor,
        SoloTip = string.IsNullOrWhiteSpace(row.Solo) || row.Solo is "?" or "—" ? "Solo/Duo rank unavailable" : "Solo/Duo · " + row.Solo,
        Level = Dash(row.Level),
        Matches = Dash(row.Matches),
        WinRate = Dash(row.Wr),
        Kd = Dash(row.Kd),
        WrColor = StatTone.WinRate(Dash(row.Wr)),
        KdColor = StatTone.Kd(Dash(row.Kd)),
        Kpm = Dash(row.Kpm),
        Hs = Dash(row.Hs),
        Atk = Join(row.Atk1, row.Atk2),
        Def = Join(row.Def1, row.Def2),
        Max = Dash(row.MaxRank),
        MaxColor = row.MaxColor,
        MaxTip = string.IsNullOrWhiteSpace(row.MaxTip) ? "Lifetime peak rank and RP" : row.MaxTip,
        Ban = BanLabels.Row(row.UbisoftBan, row.ReputationBan),
        Hidden = row.Unknown,
        Kills = Dash(row.Kills),
        Deaths = Dash(row.Deaths),
        Assists = Dash(row.Assists),
        MatchKd = Dash(row.MatchKd),
        Score = Dash(row.Score),
        Ping = Dash(row.Ping),
        Operator = Dash(row.Operator),
        AllowScan = row.ProfileId is null || !row.ProfileId.StartsWith("sample-", StringComparison.Ordinal),
    };

    static string? SampleAvatar(LiveRow row)
    {
        if (string.IsNullOrWhiteSpace(row.Operator) || row.Operator is "?" or "—") return null;
        if (row.ProfileId is null || !row.ProfileId.StartsWith("sample-", StringComparison.Ordinal)) return null;
        return "avares://SiegeSlim/Assets/operators/" + row.Operator.Trim().ToLowerInvariant() + ".png";
    }

    static string Dash(string? value) =>
        string.IsNullOrWhiteSpace(value) || value is "?" ? "—" : value;

    static string Join(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || a == "—") return string.IsNullOrWhiteSpace(b) || b == "—" ? "" : b;
        if (string.IsNullOrWhiteSpace(b) || b == "—") return a;
        return a + ", " + b;
    }
}
