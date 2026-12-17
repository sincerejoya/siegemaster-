namespace SiegeSlim.Core;

public readonly record struct RankMark(string File, int? Place)
{
    public static RankMark Unranked { get; } = new("unranked", null);
}

/// <summary>
/// Maps a rank label such as "Diamond III" or "Champion #142" to a bundled emblem.
/// </summary>
public static class RankEmblems
{
    public static IReadOnlyList<string> Files { get; } = BuildFiles();

    public static RankMark Parse(string? rank)
    {
        if (string.IsNullOrWhiteSpace(rank) || rank is "?" or "—") return RankMark.Unranked;
        var text = rank.Trim();
        var lower = text.ToLowerInvariant();
        var place = PlaceOf(text);
        if (lower.Contains("legend")) return new RankMark("legend", null);
        if (lower.Contains("champion") || lower.Contains("champ")) return new RankMark("champion", place);
        if (lower.Contains("unranked")) return RankMark.Unranked;
        var tier = TierOf(lower);
        if (tier is null) return RankMark.Unranked;
        return new RankMark(tier + "-" + DivisionOf(lower), null);
    }

    static int? PlaceOf(string text)
    {
        var hash = text.IndexOf('#');
        if (hash < 0) return null;
        var digits = new string(text[(hash + 1)..].TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var n) && n > 0 ? n : null;
    }

    static string? TierOf(string lower)
    {
        if (lower.Contains("diamond")) return "diamond";
        if (lower.Contains("emerald")) return "emerald";
        if (lower.Contains("platinum")) return "platinum";
        if (lower.Contains("gold")) return "gold";
        if (lower.Contains("silver")) return "silver";
        if (lower.Contains("bronze")) return "bronze";
        if (lower.Contains("copper")) return "copper";
        return null;
    }

    static string[] BuildFiles()
    {
        var files = new List<string> { "unranked" };
        foreach (var tier in new[] { "copper", "bronze", "silver", "gold", "platinum", "emerald", "diamond" })
        {
            for (var division = 5; division >= 1; division--)
                files.Add(tier + "-" + division);
        }
        files.Add("champion");
        files.Add("legend");
        return files.ToArray();
    }

    static int DivisionOf(string lower)
    {
        var token = lower.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        return token switch
        {
            "v" or "5" => 5,
            "iv" or "4" => 4,
            "iii" or "3" => 3,
            "ii" or "2" => 2,
            "i" or "1" => 1,
            _ => 1,
        };
    }
}
