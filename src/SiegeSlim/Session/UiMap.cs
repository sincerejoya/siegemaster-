using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

public static class UiMap
{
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
}
