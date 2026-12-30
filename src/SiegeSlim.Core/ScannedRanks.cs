namespace SiegeSlim.Core;

/// <summary>Keeps scanned ranks beside the right player when some scoreboard rows had no readable name.</summary>
public static class ScannedRanks
{
    /// <summary>Ranks for one team's visible rows. Slots without a name are dropped, the same way the lobby drops them.</summary>
    public static IReadOnlyList<string?> ForTeam(IReadOnlyList<string> names, IReadOnlyList<string?> ranks, int team)
    {
        var rows = new List<string?>();
        for (var slot = team * 5; slot < Math.Min(names.Count, team * 5 + 5); slot++)
        {
            if (string.IsNullOrWhiteSpace(names[slot]) || names[slot] == "?") continue;
            rows.Add(slot < ranks.Count ? ranks[slot] : null);
        }
        return rows;
    }

    /// <summary>Paints over the emblem area in rows that have one, so its numeral is not read as part of the name.</summary>
    public static byte[] HideEmblems(byte[] rgb, int width, int height, ScoreboardPreset preset, IReadOnlyList<EmblemHit?> hits)
    {
        if (hits.All(hit => hit is null)) return rgb;
        var copy = (byte[])rgb.Clone();
        var x0 = (int)(RankEmblemReader.ZoneLeft * width);
        var x1 = Math.Min(width, (int)(ScoreboardLayouts.NameRight * width) + 1);
        for (var slot = 0; slot < Math.Min(10, hits.Count); slot++)
        {
            if (hits[slot] is null) continue;
            var y0 = Math.Max(0, (int)((preset.Centers[slot] - preset.RowHalf) * height));
            var y1 = Math.Min(height, (int)((preset.Centers[slot] + preset.RowHalf) * height) + 1);
            for (var y = y0; y < y1; y++)
            {
                var from = (y * width + x0 - 1) * 3;
                for (var x = x0; x < x1; x++) Buffer.BlockCopy(rgb, from, copy, (y * width + x) * 3, 3);
            }
        }
        return copy;
    }
}
