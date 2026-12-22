namespace SiegeSlim.Core;

public readonly record struct RankMark(string File, int? Place)
{
    public static RankMark Unranked { get; } = new("unranked", null);
}

/// <summary>
/// Maps a rank label such as "Diamond III", "Champion V", or "Legend #1" to a bundled emblem.
/// Legend is a single crest. Plain Champion uses Champion I.
/// </summary>
public static class RankEmblems
{
    public static IReadOnlyList<string> Files { get; } = BuildFiles();

    public static RankMark Parse(string? rank)
    {
        if (string.IsNullOrWhiteSpace(rank) || rank is "?" or "—") return RankMark.Unranked;
        var lower = rank.Trim().ToLowerInvariant();
        if (lower.Contains("unranked")) return RankMark.Unranked;
        var tier = TierOf(lower);
        if (tier is null) return RankMark.Unranked;
        if (tier == "legend") return new RankMark("legend", PlaceOf(rank));
        var division = DivisionOf(lower);
        if (tier == "champion" && division is null) return new RankMark("champion-i", PlaceOf(rank));
        var mark = new RankMark(tier + "-" + (division ?? "i"), null);
        if (tier == "champion") return mark with { Place = PlaceOf(rank) };
        return mark;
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
        if (lower.Contains("legend")) return "legend";
        if (lower.Contains("champion") || lower.Contains("champ")) return "champion";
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
        foreach (var tier in new[] { "copper", "bronze", "silver", "gold", "platinum", "emerald", "diamond", "champion" })
        {
            foreach (var division in new[] { "v", "iv", "iii", "ii", "i" })
                files.Add(tier + "-" + division);
        }
        files.Add("legend");
        return files.ToArray();
    }

    static string? DivisionOf(string lower)
    {
        foreach (var token in lower.Split([' ', '-', '_', '·'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith('#')) continue;
            var division = token switch
            {
                "v" or "5" => "v",
                "iv" or "4" => "iv",
                "iii" or "3" => "iii",
                "ii" or "2" => "ii",
                "i" or "1" => "i",
                _ => null,
            };
            if (division is not null) return division;
        }
        return null;
    }
}
