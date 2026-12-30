using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

public sealed class SkillBoard
{
    public string ProfileId { get; init; } = "";
    public string PlatformFamily { get; init; } = "pc";
    public string BoardId { get; init; } = "";
    public int Rank { get; init; }
    public int RankPoints { get; init; }
    public int MaxRank { get; init; }
    public int MaxRankPoints { get; init; }
    public int SeasonId { get; init; }
    public int TopRankPosition { get; init; }
    public int Kills { get; init; }
    public int Deaths { get; init; }
    public int Wins { get; init; }
    public int Losses { get; init; }
    public int Abandons { get; init; }
    public int Rounds { get; init; }
    public double? Hs { get; init; }

    public RankChip RankChip => UbiRanks.Chip(Rank, RankPoints, TopRankPosition);
    public RankChip MaxChip => UbiRanks.Chip(MaxRank, MaxRankPoints, PeakPlace);
    public int PeakPlace =>
        TopRankPosition > 0 && (MaxRank >= 36 || MaxRankPoints >= 4500 || Rank >= 36 || RankPoints >= 4500)
            ? TopRankPosition
            : 0;
    public RateLine Rates => new()
    {
        Matches = Wins + Losses + Abandons,
        Wins = Wins,
        Losses = Losses,
        Kills = Kills,
        Deaths = Deaths,
        Rounds = Rounds > 0 ? Rounds : null,
        Kd = Math.Round(Kills / (double)Math.Max(1, Deaths), 2),
        Wr = Wins + Losses == 0 ? null : Math.Round(100.0 * Wins / (Wins + Losses), 2),
        Hs = Hs,
        Kpm = Wins + Losses > 0 || Kills > 0
            ? Math.Round(Kills / (double)Math.Max(1, Wins + Losses), 2)
            : null,
    };
}

public sealed class UbiProfileRef
{
    public string ProfileId { get; init; } = "";
    public string UserId { get; init; } = "";
    public string Name { get; init; } = "";
    public string PlatformType { get; init; } = "uplay";
    public string Platform => GamePlatforms.Normalize(PlatformType);
}

/// <summary>Parses Ubisoft profile and Ranked skill JSON. No network.</summary>
public static class UbiSkillParser
{
    public static List<UbiProfileRef> Profiles(string json) => Profiles(JsonRead.ParseObj(json));

    public static List<UbiProfileRef> Profiles(JsonObject root)
    {
        var list = new List<UbiProfileRef>();
        foreach (var item in JsonRead.Arr(root, "profiles") ?? [])
        {
            if (item is not JsonObject o) continue;
            var id = JsonRead.Str(o, "profileId") ?? "";
            var name = JsonRead.Str(o, "nameOnPlatform") ?? "";
            if (id.Length == 0) continue;
            list.Add(new UbiProfileRef
            {
                ProfileId = id,
                UserId = JsonRead.Str(o, "userId") ?? id,
                Name = name,
                PlatformType = JsonRead.Str(o, "platformType") ?? "uplay",
            });
        }
        return list;
    }

    public static List<SkillBoard> FullProfiles(string json) => Boards(JsonRead.ParseObj(json), "platform_families_full_profiles");

    public static List<SkillBoard> Archived(string json)
    {
        var root = JsonRead.ParseObj(json);
        var boards = Boards(root, "platform_families_full_profiles");
        if (boards.Count > 0) return boards;
        return Boards(root, "platform_families_archived_profiles");
    }

    public static readonly string[] FlexBoards = ["ranked", "pvp_ranked", "ranked_flex"];
    public static readonly string[] SoloBoards = ["ranked_solo", "ranked-solo", "solo_duo", "solo-duo", "pvp_ranked_solo", "ranked_soloduo"];
    public static readonly string[] CasualBoards = ["casual", "quick", "quickmatch", "quick_match", "pvp_casual"];
    public static readonly string[] UnrankedBoards = ["unranked", "standard", "pvp_unranked", "pvp_standard"];
    public static readonly string[] ArcadeBoards = ["arcade", "deathmatch", "warmup", "pvp_arcade"];

    public static SkillBoard? BoardAny(IEnumerable<SkillBoard> boards, string profileId, string family, IReadOnlyList<string> boardIds)
    {
        foreach (var boardId in boardIds)
        {
            var hit = Board(boards, profileId, family, boardId);
            if (hit is not null) return hit;
        }
        return null;
    }

    public static SkillBoard? Board(IEnumerable<SkillBoard> boards, string profileId, string family, string boardId) =>
        boards.FirstOrDefault(b =>
            b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase)
            && b.PlatformFamily.Equals(family, StringComparison.OrdinalIgnoreCase)
            && b.BoardId.Equals(boardId, StringComparison.OrdinalIgnoreCase))
        ?? boards.FirstOrDefault(b =>
            b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase)
            && b.BoardId.Equals(boardId, StringComparison.OrdinalIgnoreCase));

    public static PlayerHeader Header(UbiProfileRef profile, IReadOnlyList<SkillBoard> boards, int level = 0, double? hs = null, BanInfo? bans = null)
    {
        var family = profile.Platform == "pc" ? "pc" : "console";
        var flex = BoardAny(boards, profile.ProfileId, family, FlexBoards);
        var solo = BoardAny(boards, profile.ProfileId, family, SoloBoards);
        var casual = BoardAny(boards, profile.ProfileId, family, CasualBoards);
        var unranked = BoardAny(boards, profile.ProfileId, family, UnrankedBoards);
        var arcade = BoardAny(boards, profile.ProfileId, family, ArcadeBoards);
        return new PlayerHeader
        {
            ProfileId = profile.ProfileId,
            UserId = profile.UserId,
            Username = profile.Name,
            Platform = profile.Platform,
            Level = level,
            Hs = hs ?? flex?.Hs,
            Bans = bans ?? new BanInfo { ReputationProfileUrl = ReputationLinks.Profile(profile.Name, profile.ProfileId) },
            Flex = flex?.RankChip,
            Solo = solo?.RankChip,
            MaxFlex = LifetimePeak(profile.ProfileId, family, boards) ?? flex?.MaxChip,
            MaxSolo = solo?.MaxChip,
            Ranked = flex?.Rates,
            RankedSolo = solo?.Rates,
            Casual = casual?.Rates,
            Unranked = unranked?.Rates,
            Arcade = arcade?.Rates,
            SeasonId = flex?.SeasonId ?? solo?.SeasonId ?? 0,
            SeasonLabel = (flex?.SeasonId ?? solo?.SeasonId ?? 0) > 0
                ? "Season " + (flex?.SeasonId ?? solo?.SeasonId)
                : "This season",
        };
    }

    public static RankChip? LifetimePeak(string profileId, string family, IEnumerable<SkillBoard> current, IEnumerable<SkillBoard>? archived = null)
    {
        var boards = current.Concat(archived ?? []).Where(b =>
            b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase)
            && FlexBoards.Contains(b.BoardId, StringComparer.OrdinalIgnoreCase)
            && (b.PlatformFamily.Equals(family, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(b.PlatformFamily)))
            .ToList();
        if (boards.Count == 0)
        {
            boards = current.Concat(archived ?? []).Where(b =>
                b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase)
                && FlexBoards.Contains(b.BoardId, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        var bestRank = 0;
        var bestRp = 0;
        var bestPlace = 0;
        foreach (var board in boards)
        {
            Consider(board.MaxRank, board.MaxRankPoints, board.PeakPlace);
            Consider(board.Rank, board.RankPoints, board.TopRankPosition);
        }
        if (bestRank <= 0 && bestRp <= 0) return null;
        var champ = bestRank >= 36 || bestRp >= 4500;
        return UbiRanks.Chip(bestRank, bestRp, champ && bestPlace > 0 ? bestPlace : 0);

        void Consider(int rank, int rp, int place)
        {
            if (rank <= 0 && rp <= 0) return;
            var better = rank > bestRank || (rank == bestRank && rp > bestRp);
            if (!better && !(rank == bestRank && rp == bestRp)) 
            {
                if ((bestRank >= 36 || bestRp >= 4500) && place > 0 && (bestPlace <= 0 || place < bestPlace) && (rank >= 36 || rp >= 4500))
                    bestPlace = place;
                return;
            }
            bestRank = rank;
            bestRp = rp;
            bestPlace = place > 0 ? place : 0;
        }
    }

    public static List<SeasonRow> Seasons(string profileId, IReadOnlyList<SkillBoard> archived, SkillBoard? currentFlex, SkillBoard? currentSolo)
    {
        var rows = new List<SeasonRow>();
        var seasons = archived
            .Where(b => b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase))
            .Select(b => b.SeasonId)
            .Distinct()
            .OrderByDescending(id => id)
            .ToList();
        if (currentFlex is not null && !seasons.Contains(currentFlex.SeasonId))
            seasons.Insert(0, currentFlex.SeasonId);
        foreach (var season in seasons)
        {
            var flex = archived.FirstOrDefault(b => b.SeasonId == season && b.BoardId == "ranked" && b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase))
                ?? (currentFlex?.SeasonId == season ? currentFlex : null);
            var solo = archived.FirstOrDefault(b => b.SeasonId == season && SoloBoards.Contains(b.BoardId, StringComparer.OrdinalIgnoreCase) && b.ProfileId.Equals(profileId, StringComparison.OrdinalIgnoreCase))
                ?? (currentSolo?.SeasonId == season ? currentSolo : null);
            rows.Add(new SeasonRow
            {
                Season = season.ToString(),
                SeasonName = "Season " + season,
                Flex = flex?.RankChip,
                Solo = solo?.RankChip,
            });
        }
        return rows;
    }

    public static Dictionary<string, int> Levels(JsonObject root)
    {
        var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in JsonRead.Arr(root, "profiles") ?? [])
        {
            if (item is not JsonObject profile || JsonRead.Str(profile, "profileId") is not string id) continue;
            var stat = (profile["stats"] as JsonObject)?["PClearanceLevel"] as JsonObject;
            if (int.TryParse(JsonRead.Str(stat, "value"), out var level) && level > 0) levels[id] = level;
        }
        return levels;
    }

    public static int Level(string json)
    {
        try
        {
            var root = JsonRead.ParseObj(json);
            var level = JsonRead.Int(root, "level");
            if (level == 0) level = JsonRead.Int(root, "clearance_level");
            if (level == 0 && root["profile"] is JsonObject profile)
                level = JsonRead.Int(profile, "level");
            return level;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException)
        {
            return 0;
        }
    }

    public static double? Headshot(string json)
    {
        try
        {
            var root = JsonRead.ParseObj(json);
            return FindHeadshot(root);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException)
        {
            return null;
        }
    }

    static double? FindHeadshot(JsonNode? node)
    {
        if (node is JsonObject o)
        {
            var direct = JsonRead.Dbl(o, "headshotAccuracy")
                ?? JsonRead.Dbl(o, "headshot_accuracy")
                ?? JsonRead.Dbl(o, "headshotPercentage")
                ?? JsonRead.Dbl(o, "hs");
            if (direct is not null) return direct;
            foreach (var kv in o)
            {
                var nested = FindHeadshot(kv.Value);
                if (nested is not null) return nested;
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                var nested = FindHeadshot(item);
                if (nested is not null) return nested;
            }
        }
        return null;
    }

    static List<SkillBoard> Boards(JsonObject root, string familyKey)
    {
        var list = new List<SkillBoard>();
        var families = JsonRead.Arr(root, familyKey) ?? JsonRead.Arr(root, "platform_families_full_profiles");
        if (families is null) return list;
        foreach (var famNode in families)
        {
            if (famNode is not JsonObject fam) continue;
            var family = JsonRead.Str(fam, "platform_family") ?? "pc";
            var boards = JsonRead.Arr(fam, "board_ids_full_profiles") ?? JsonRead.Arr(fam, "boards");
            if (boards is null) continue;
            foreach (var boardNode in boards)
            {
                if (boardNode is not JsonObject board) continue;
                var boardId = JsonRead.Str(board, "board_id") ?? "";
                var profiles = JsonRead.Arr(board, "full_profiles") ?? JsonRead.Arr(board, "archived_profiles");
                if (profiles is null)
                {
                    var one = ReadBoard(board, family, boardId, JsonRead.Str(board, "id") ?? JsonRead.Str(fam, "profile_id") ?? "");
                    if (one is not null) list.Add(one);
                    continue;
                }
                foreach (var profileNode in profiles)
                {
                    if (profileNode is not JsonObject profile) continue;
                    var id = JsonRead.Str(profile["profile"] as JsonObject, "id")
                        ?? JsonRead.Str(profile["profile"] as JsonObject, "profile_id")
                        ?? JsonRead.Str(profile, "profile_id")
                        ?? JsonRead.Str(profile, "id")
                        ?? JsonRead.Str(fam, "profile_id")
                        ?? "";
                    var parsed = ReadBoard(profile, family, boardId, id);
                    if (parsed is not null) list.Add(parsed);
                }
            }
        }
        return list;
    }

    static SkillBoard? ReadBoard(JsonObject node, string family, string boardId, string profileId)
    {
        var profile = node["profile"] as JsonObject ?? node;
        var stats = node["season_statistics"] as JsonObject;
        var outcomes = stats?["match_outcomes"] as JsonObject ?? profile["match_outcomes"] as JsonObject;
        var id = JsonRead.Str(profile, "id") ?? JsonRead.Str(profile, "profile_id") ?? profileId;
        if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(boardId)) return null;
        var kills = JsonRead.Int(stats, "kills");
        if (kills == 0) kills = JsonRead.Int(profile, "kills");
        var deaths = JsonRead.Int(stats, "deaths");
        if (deaths == 0) deaths = JsonRead.Int(profile, "deaths");
        var wins = JsonRead.Int(outcomes, "wins");
        if (wins == 0) wins = JsonRead.Int(profile, "wins");
        var losses = JsonRead.Int(outcomes, "losses");
        if (losses == 0) losses = JsonRead.Int(profile, "losses");
        var abandons = JsonRead.Int(outcomes, "abandons");
        if (abandons == 0) abandons = JsonRead.Int(profile, "abandon") + JsonRead.Int(profile, "abandons");
        return new SkillBoard
        {
            ProfileId = id,
            PlatformFamily = family,
            BoardId = string.IsNullOrWhiteSpace(boardId) ? JsonRead.Str(profile, "board_id") ?? "" : boardId,
            Rank = JsonRead.Int(profile, "rank"),
            RankPoints = JsonRead.Int(profile, "rank_points"),
            MaxRank = JsonRead.Int(profile, "max_rank"),
            MaxRankPoints = JsonRead.Int(profile, "max_rank_points"),
            SeasonId = JsonRead.Int(profile, "season_id") != 0 ? JsonRead.Int(profile, "season_id") : JsonRead.Int(node, "season_id"),
            TopRankPosition = JsonRead.Int(profile, "top_rank_position"),
            Kills = kills,
            Deaths = deaths,
            Wins = wins,
            Losses = losses,
            Abandons = abandons,
            Rounds = JsonRead.Int(stats, "rounds_played") != 0 ? JsonRead.Int(stats, "rounds_played") : JsonRead.Int(stats, "rounds"),
            Hs = JsonRead.Dbl(stats, "headshot_accuracy") ?? JsonRead.Dbl(stats, "hs"),
        };
    }

    public static List<SkillBoard> WithProfileIds(IReadOnlyList<SkillBoard> boards, IReadOnlyList<string> profileIds)
    {
        if (boards.Count == 0 || profileIds.Count == 0) return boards.ToList();
        var known = new HashSet<string>(profileIds, StringComparer.OrdinalIgnoreCase);
        if (boards.Any(b => known.Contains(b.ProfileId))) return boards.ToList();
        var ranked = boards.Where(b => b.BoardId == "ranked" && (b.PlatformFamily == "pc" || string.IsNullOrWhiteSpace(b.PlatformFamily))).ToList();
        if (ranked.Count != profileIds.Count) return boards.ToList();
        var remap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ranked.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(ranked[i].ProfileId))
                remap[ranked[i].ProfileId] = profileIds[i];
        }
        return boards.Select(board =>
        {
            if (remap.TryGetValue(board.ProfileId, out var id)) return Clone(board, id);
            var index = ranked.FindIndex(r => r.BoardId == board.BoardId && r.Rank == board.Rank && r.RankPoints == board.RankPoints && r.SeasonId == board.SeasonId);
            return index >= 0 ? Clone(board, profileIds[index]) : board;
        }).ToList();
    }

    static SkillBoard Clone(SkillBoard board, string profileId) => new()
    {
        ProfileId = profileId,
        PlatformFamily = board.PlatformFamily,
        BoardId = board.BoardId,
        Rank = board.Rank,
        RankPoints = board.RankPoints,
        MaxRank = board.MaxRank,
        MaxRankPoints = board.MaxRankPoints,
        SeasonId = board.SeasonId,
        TopRankPosition = board.TopRankPosition,
        Kills = board.Kills,
        Deaths = board.Deaths,
        Wins = board.Wins,
        Losses = board.Losses,
        Abandons = board.Abandons,
        Rounds = board.Rounds,
        Hs = board.Hs,
    };
}
