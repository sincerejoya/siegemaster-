namespace SiegeSlim.Core;

/// <summary>
/// Maps Ubisoft skill rank ids and Ranked 3.0 RP onto the bundled emblem names.
/// Rank 0 is unranked. Copper V through Diamond I are ids 1–35. Champion V–I are 36–40.
/// Legend is shown when Ubisoft reports a top-rank position.
/// </summary>
public static class UbiRanks
{
    static readonly string[] Tiers = ["copper", "bronze", "silver", "gold", "platinum", "emerald", "diamond", "champion"];
    static readonly string[] Divisions = ["v", "iv", "iii", "ii", "i"];

    public static RankChip Chip(int rank, int? rp, int topRankPosition = 0)
    {
        var slug = Slug(rank, rp, topRankPosition);
        var name = RankStyle.Humanize(slug);
        if (topRankPosition > 0 && slug.StartsWith("legend", StringComparison.Ordinal))
            name += " #" + topRankPosition;
        return new RankChip
        {
            Slug = slug,
            Name = name,
            Rp = rp,
            Color = RankStyle.ColorFor(slug),
            Unknown = rank <= 0 && (rp is null or 0) && topRankPosition <= 0,
        };
    }

    public static string Slug(int rank, int? rp, int topRankPosition = 0)
    {
        if (topRankPosition > 0 && (rank >= 36 || (rp ?? 0) >= 4500))
            return LegendSlug(rp);
        if (rank <= 0) return rp is > 0 ? FromRp(rp.Value) : "unranked";
        if (rank == 36) return rp is >= 4500 ? FromRp(rp.Value) : "champion-v";
        if (rank >= 37 && rank <= 40) return "champion-" + Divisions[rank - 36];
        if (rank > 40) return LegendSlug(rp);
        var index = rank - 1;
        var tier = index / 5;
        var division = index % 5;
        if (tier < 0 || tier >= Tiers.Length) return "unranked";
        return Tiers[tier] + "-" + Divisions[division];
    }

    public static string FromRp(int rp)
    {
        if (rp < 1000) return "unranked";
        if (rp >= 4900) return "champion-i";
        var step = Math.Clamp((rp - 1000) / 100, 0, 39);
        var tier = step / 5;
        var division = step % 5;
        if (tier >= Tiers.Length) return "champion-i";
        return Tiers[tier] + "-" + Divisions[division];
    }

    static string LegendSlug(int? rp)
    {
        if (rp is >= 4900) return "legend-i";
        return "legend-v";
    }
}
