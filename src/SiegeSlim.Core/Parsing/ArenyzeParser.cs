using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

public static class ArenyzeParser
{
    public static PlayerHeader? Profile(string json)
    {
        var root = JsonRead.ParseObj(json);
        var player = root["player"] as JsonObject;
        var name = JsonRead.Str(player, "nameOnPlatform") ?? "";
        var platform = GamePlatforms.Normalize(JsonRead.Str(player, "platformType"));
        var boards = UbiSkillParser.FullProfiles(json);
        if (boards.Count == 0 && root["stats"] is JsonObject stats)
            boards = UbiSkillParser.FullProfiles(stats.ToJsonString());
        var profileId = boards.Select(b => b.ProfileId).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id))
            ?? JsonRead.Str(root["stats"]?["platform_families_full_profiles"]?[0] as JsonObject, "profile_id")
            ?? "";
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(profileId)) return null;
        var account = root["account"] as JsonObject;
        var banned = root["banned"] as JsonObject;
        var profile = new UbiProfileRef
        {
            ProfileId = profileId,
            UserId = profileId,
            Name = name,
            PlatformType = platform == "pc" ? "uplay" : platform,
        };
        var hs = UbiSkillParser.Headshot(json);
        var header = UbiSkillParser.Header(profile, boards, JsonRead.Int(account, "level"), hs, bans: new BanInfo
        {
            UbisoftActive = JsonRead.Bool(banned, "isBanned"),
            ReputationProfileUrl = ReputationLinks.Profile(name, profileId),
        });
        var archived = UbiSkillParser.Archived(json);
        if (archived.Count == 0 && root["stats"] is JsonObject archivedStats)
            archived = UbiSkillParser.Archived(archivedStats.ToJsonString());
        header.MaxFlex = UbiSkillParser.LifetimePeak(profileId, platform == "pc" ? "pc" : "console", boards, archived) ?? header.MaxFlex;
        if (SavedPeak.FromArenyze(root, header.SeasonId) is SavedPeak peak) header.MaxFlex = peak.Best(header.MaxFlex);
        return header;
    }

    public static List<OperatorStat> Operators(string json)
    {
        var root = JsonRead.ParseObj(json);
        var list = new List<OperatorStat>();
        var block = root["operators"] as JsonObject;
        var rows = JsonRead.Arr(block, "operators") ?? JsonRead.Arr(root, "operators");
        foreach (var item in rows ?? [])
        {
            if (item is not JsonObject o) continue;
            var name = JsonRead.Str(o, "operator") ?? JsonRead.Str(o, "name") ?? "";
            if (name.Length == 0) continue;
            var side = (JsonRead.Str(o, "side") ?? "").ToLowerInvariant();
            list.Add(new OperatorStat
            {
                Slug = name.ToLowerInvariant().Replace(' ', '-'),
                Name = name,
                Side = side.StartsWith("atk") || side.StartsWith("att") ? "attack" : side.StartsWith("def") ? "defense" : "unknown",
                Rounds = JsonRead.Int(o, "roundsPlayed"),
                Kd = JsonRead.Dbl(o, "kd"),
                Wr = JsonRead.Dbl(o, "winPercentage") ?? JsonRead.Dbl(o, "wr"),
                Kills = JsonRead.Int(o, "kills"),
                Deaths = JsonRead.Int(o, "deaths"),
                Wins = JsonRead.Int(o, "wins"),
                Losses = JsonRead.Int(o, "losses"),
            });
        }
        return list.OrderByDescending(o => o.Rounds).ToList();
    }

    public static LeaderboardPage Leaderboard(string json)
    {
        var root = JsonRead.ParseObj(json);
        var rows = new List<LeaderboardRow>();
        foreach (var item in JsonRead.Arr(root, "entries") ?? [])
        {
            if (item is not JsonObject o) continue;
            var id = JsonRead.Str(o, "id") ?? "";
            var rp = JsonRead.Int(o, "rankPoints");
            var chip = UbiRanks.Chip(0, rp, JsonRead.Int(o, "position") > 0 && rp >= 4900 ? JsonRead.Int(o, "position") : 0);
            rows.Add(new LeaderboardRow
            {
                Position = JsonRead.Int(o, "position"),
                Player = new PlayerHeader
                {
                    ProfileId = id,
                    UserId = id,
                    Username = JsonRead.Str(o, "nameOnPlatform") ?? JsonRead.Str(o, "name") ?? id,
                    Platform = GamePlatforms.Normalize(JsonRead.Str(root, "platform")),
                    Flex = chip,
                    Ranked = RateLine.FromCounts(0, 0, 0, 0, JsonRead.Int(o, "matchesPlayed")),
                },
                Kd = JsonRead.Dbl(o, "kd"),
                Rp = rp,
                Value = rp,
            });
        }
        var page = JsonRead.Int(root, "page", 1);
        return new LeaderboardPage
        {
            Rows = rows,
            Page = page,
            TotalPages = Math.Max(page, 50),
            TotalItems = rows.Count,
        };
    }
}
