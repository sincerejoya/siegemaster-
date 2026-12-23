namespace SiegeSlim.Core;

public sealed class RankTemplate
{
    public string Slug { get; init; } = "";
    public float[] Luma { get; init; } = [];
    public float Hue { get; init; }
    public float Sat { get; init; }
}

public readonly record struct RankIconMatch(string Slug, double Score);

/// <summary>Matches a cropped Tab-scoreboard rank icon against Ranked 3.0 emblem templates.</summary>
public static class RankIconMatcher
{
    public const int Size = 24;
    public const double Threshold = 0.72;

    public static RankTemplate Template(string slug, byte[] rgb, int width, int height)
    {
        var sample = Sample(rgb, width, height);
        return new RankTemplate { Slug = slug, Luma = sample.Luma, Hue = sample.Hue, Sat = sample.Sat };
    }

    public static RankIconMatch? Match(byte[] rgb, int width, int height, IReadOnlyList<RankTemplate> templates)
    {
        if (width < 4 || height < 4 || templates.Count == 0) return null;
        var sample = Sample(rgb, width, height);
        if (sample.Sat < 0.12f && sample.Value < 0.18f) return null;
        RankIconMatch? best = null;
        foreach (var template in templates)
        {
            var score = Score(sample, template);
            if (best is null || score > best.Value.Score)
                best = new RankIconMatch(template.Slug, score);
        }
        return best is { Score: >= Threshold } ? best : null;
    }

    static double Score((float[] Luma, float Hue, float Sat, float Value) sample, RankTemplate template)
    {
        if (template.Luma.Length != sample.Luma.Length) return 0;
        double err = 0;
        for (var i = 0; i < sample.Luma.Length; i++)
            err += Math.Abs(sample.Luma[i] - template.Luma[i]);
        var luma = 1.0 - err / sample.Luma.Length;
        var hue = 1.0 - Math.Min(1.0, HueDistance(sample.Hue, template.Hue) / 0.5);
        var sat = 1.0 - Math.Min(1.0, Math.Abs(sample.Sat - template.Sat));
        return luma * 0.62 + hue * 0.26 + sat * 0.12;
    }

    static (float[] Luma, float Hue, float Sat, float Value) Sample(byte[] rgb, int width, int height)
    {
        var luma = new float[Size * Size];
        double hueX = 0, hueY = 0, sat = 0, value = 0;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var sx = Math.Clamp(x * width / Size, 0, width - 1);
                var sy = Math.Clamp(y * height / Size, 0, height - 1);
                var i = (sy * width + sx) * 3;
                var r = rgb[i] / 255f;
                var g = rgb[i + 1] / 255f;
                var b = rgb[i + 2] / 255f;
                var max = Math.Max(r, Math.Max(g, b));
                var min = Math.Min(r, Math.Min(g, b));
                var v = max;
                var s = max <= 0 ? 0 : (max - min) / max;
                var h = Hue(r, g, b, max, min);
                luma[y * Size + x] = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                hueX += Math.Cos(h * Math.PI * 2) * s;
                hueY += Math.Sin(h * Math.PI * 2) * s;
                sat += s;
                value += v;
            }
        }
        var count = Size * Size;
        var hue = Math.Atan2(hueY, hueX) / (Math.PI * 2);
        if (hue < 0) hue += 1;
        return (luma, (float)hue, (float)(sat / count), (float)(value / count));
    }

    static float Hue(float r, float g, float b, float max, float min)
    {
        var d = max - min;
        if (d <= 0.0001f) return 0;
        float h;
        if (max == r) h = ((g - b) / d) % 6;
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        h /= 6;
        return h < 0 ? h + 1 : h;
    }

    static double HueDistance(float a, float b)
    {
        var d = Math.Abs(a - b);
        return Math.Min(d, 1 - d);
    }
}
