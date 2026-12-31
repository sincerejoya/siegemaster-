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
        for (var slot = 0; slot < Math.Min(10, hits.Count); slot++)
        {
            if (hits[slot] is null) continue;
            var x0 = (int)(preset.EmblemZone(slot) * width);
            var x1 = Math.Min(width, (int)(preset.NameRight(slot) * width) + 1);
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

    /// <summary>
    /// Blanks what follows a name, such as a rank or an unplugged icon. Those stay bright when a dead player's
    /// name turns gray, and next to them the name is too faint to read. Needs the name boxes to have been found.
    /// </summary>
    public static byte[] KeepNames(byte[] rgb, int width, int height, ScoreboardPreset preset)
    {
        if (preset.Boxes is null) return rgb;
        var copy = (byte[])rgb.Clone();
        for (var slot = 0; slot < 10; slot++)
        {
            var x0 = (int)(preset.NameLeft(slot) * width);
            var x1 = Math.Min(width, (int)(preset.NameRight(slot) * width) + 1);
            var y0 = Math.Max(0, (int)((preset.Centers[slot] - preset.RowHalf) * height));
            var y1 = Math.Min(height, (int)((preset.Centers[slot] + preset.RowHalf) * height) + 1);
            int Luma(int x, int y)
            {
                var i = (y * width + x) * 3;
                return (rgb[i] * 3 + rgb[i + 1] * 6 + rgb[i + 2]) / 10;
            }
            var reach = (int)(0.3 * preset.Step * height);
            var middle = (int)(preset.Centers[slot] * height);
            var all = new List<int>();
            for (var y = middle - reach; y <= middle + reach; y++)
            for (var x = x0; x < x1; x++) all.Add(Luma(x, y));
            all.Sort();
            var ink = all[all.Count / 2] + 40;
            // Letters in a name are never this far apart.
            var gap = (int)(0.7 * preset.Step * height);
            var end = -1;
            for (var x = x0; x < x1; x++)
            {
                var drawn = false;
                for (var y = middle - reach; y <= middle + reach && !drawn; y++) drawn = Luma(x, y) > ink;
                if (drawn) end = x;
                else if (end >= 0 && x - end > gap) break;
            }
            if (end < 0 || end + gap >= x1) continue;
            var clean = end + gap / 2;
            for (var y = y0; y < y1; y++)
            for (var x = clean + 1; x < x1; x++) Buffer.BlockCopy(rgb, (y * width + clean) * 3, copy, (y * width + x) * 3, 3);
        }
        return copy;
    }
}
