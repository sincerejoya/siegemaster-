using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

/// <summary>
/// A player's best rank over every season, kept on this PC. Ubisoft only returns the current season,
/// so this comes from Arenyze once per player per season.
/// </summary>
public sealed class SavedPeak
{
    /// <summary>Solar Raid. Earlier seasons used MMR, which does not compare with today's ranks.</summary>
    public const int FirstSeason = 28;

    public int Rank { get; init; }
    public int Rp { get; init; }
    public int Place { get; init; }
    /// <summary>The season it was fetched in. A new season fetches again.</summary>
    public int Season { get; init; }

    public static string Key(string profileId) => "peak:" + profileId.ToLowerInvariant();

    public string ToJson() => JsonSerializer.Serialize(this);

    public static SavedPeak? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<SavedPeak>(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Null when the answer has no season list, so an incomplete answer is never saved as the peak.</summary>
    public static SavedPeak? FromArenyze(JsonObject root, int season)
    {
        if (root["seasons"]?["data"]?["segments"] is not JsonArray segments) return null;
        if ((root["meta"]?["errors"] as JsonObject)?.ContainsKey("seasons") == true) return null;
        var best = new SavedPeak { Season = season };
        foreach (var item in segments)
        {
            if (item is not JsonObject segment || JsonRead.Str(segment, "type") != "season") continue;
            var about = segment["attributes"] as JsonObject;
            if (JsonRead.Str(about, "gamemode") is not ("pvp_ranked" or "pvp_ranked_solo")) continue;
            if (JsonRead.Int(about, "season") < FirstSeason) continue;
            var rank = Value(segment, "maxRank");
            var rp = Value(segment, "maxRankPoints");
            if (rank <= 0 || rank < best.Rank || (rank == best.Rank && rp <= best.Rp)) continue;
            best = new SavedPeak { Rank = rank, Rp = rp, Place = Value(segment, "topRankPosition"), Season = season };
        }
        return best;
    }

    static int Value(JsonObject segment, string name) =>
        segment["stats"]?[name] is JsonObject stat ? JsonRead.Int(stat, "value") : 0;

    /// <summary>The better of the saved peak and the current season's.</summary>
    public RankChip? Best(RankChip? current)
    {
        var past = UbiRanks.Chip(Rank, Rp, Place);
        var best = Rank <= 0 || (current is { Unknown: false } && (current.Rp ?? 0) >= Rp) ? current : past;
        return best is null ? null : new RankChip
        {
            Slug = best.Slug, Name = best.Name, Rp = best.Rp, Color = best.Color, Unknown = best.Unknown, Lifetime = true,
        };
    }
}