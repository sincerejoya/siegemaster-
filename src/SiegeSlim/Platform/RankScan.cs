using Avalonia.Platform;
using SiegeSlim.Core;

namespace SiegeSlim;

/// <summary>Reads the rank emblems off a captured Tab scoreboard with the bundled art.</summary>
static class RankScan
{
    static readonly Lazy<RankEmblemReader> Reader = new(() => new RankEmblemReader(Load));

    public static EmblemHit?[] Read(byte[] rgb, int width, int height, ScoreboardPreset preset)
    {
        try
        {
            return Reader.Value.ReadRows(rgb, width, height, preset);
        }
        catch (Exception ex)
        {
            AppLog.Write("Rank scan: " + ex.Message);
            return new EmblemHit?[10];
        }
    }

    static (byte[] Rgba, int Width, int Height)? Load(string slug)
    {
        var uri = new Uri("avares://SiegeSlim/Assets/ranks/" + slug + ".png");
        if (!AssetLoader.Exists(uri)) return null;
        using var stream = AssetLoader.Open(uri);
        return PngRgb.ReadRgba(stream);
    }
}
