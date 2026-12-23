using Avalonia.Platform;
using SiegeSlim.Core;

namespace SiegeSlim;

static class RankScan
{
    static readonly Lazy<IReadOnlyList<RankTemplate>> Templates = new(LoadTemplates);

    public static ScoreboardScan Attach(byte[] png, IReadOnlyList<OcrLine> lines, ScoreboardScan scan, ScoreboardPreset? preset = null)
    {
        try
        {
            var (rgb, width, height) = PngRgb.Read(png);
            var ranks = new string?[10];
            foreach (var line in lines)
            {
                var name = ScoreboardText.PlayerName(line.Text);
                if (name is null) continue;
                var index = scan.Names.ToList().FindIndex(item => item.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (index < 0) continue;
                ranks[index] = MatchNear(rgb, width, height, line);
            }
            if (preset is not null && !scan.FreeForAll)
            {
                for (var slot = 0; slot < 10; slot++)
                {
                    if (!string.IsNullOrWhiteSpace(ranks[slot])) continue;
                    ranks[slot] = MatchRow(rgb, width, height, preset, slot);
                }
            }
            return new ScoreboardScan
            {
                Names = scan.Names,
                Map = scan.Map,
                Mode = scan.Mode,
                Playlist = scan.Playlist,
                FreeForAll = scan.FreeForAll,
                LooksLikeScoreboard = scan.LooksLikeScoreboard,
                Ranks = ranks,
                Layout = scan.Layout,
            };
        }
        catch (Exception)
        {
            return scan;
        }
    }

    static string? MatchRow(byte[] rgb, int width, int height, ScoreboardPreset preset, int slot)
    {
        var size = Math.Max(8, (int)(preset.Step * height * 0.70));
        var cy = (int)(preset.Centers[slot] * height);
        var left = (int)(0.248 * width);
        var right = (int)(ScoreboardLayouts.NameRight * width) + 2;
        return MatchCrop(rgb, width, height, left, cy - size / 2, size)
            ?? MatchCrop(rgb, width, height, right, cy - size / 2, size);
    }

    static string? MatchNear(byte[] rgb, int width, int height, OcrLine line)
    {
        var rowH = Math.Max(8, (int)(line.Height * height));
        var size = Math.Max(8, (int)(rowH * 0.85));
        var cy = (int)(line.CenterY * height);
        var left = (int)(line.X * width) - size - 2;
        var right = (int)((line.X + line.Width) * width) + 2;
        return MatchCrop(rgb, width, height, left, cy - size / 2, size)
            ?? MatchCrop(rgb, width, height, right, cy - size / 2, size);
    }

    static string? MatchCrop(byte[] rgb, int width, int height, int x, int y, int size)
    {
        if (x < 0 || y < 0 || x + size > width || y + size > height) return null;
        var crop = new byte[size * size * 3];
        for (var yy = 0; yy < size; yy++)
        for (var xx = 0; xx < size; xx++)
        {
            var src = ((y + yy) * width + (x + xx)) * 3;
            var dst = (yy * size + xx) * 3;
            crop[dst] = rgb[src];
            crop[dst + 1] = rgb[src + 1];
            crop[dst + 2] = rgb[src + 2];
        }
        return RankIconMatcher.Match(crop, size, size, Templates.Value)?.Slug;
    }

    static IReadOnlyList<RankTemplate> LoadTemplates()
    {
        var list = new List<RankTemplate>();
        foreach (var slug in RankEmblems.Files.Where(file => file != "unranked"))
        {
            try
            {
                var uri = new Uri("avares://SiegeSlim/Assets/ranks/" + slug + ".png");
                if (!AssetLoader.Exists(uri)) continue;
                using var stream = AssetLoader.Open(uri);
                var (rgb, width, height) = PngRgb.Read(stream);
                list.Add(RankIconMatcher.Template(slug, rgb, width, height));
            }
            catch (Exception)
            {
                // A missing emblem just stays unmatched.
            }
        }
        return list;
    }
}
