namespace SiegeSlim.Core;

/// <summary>A rank emblem found on the scoreboard, with its pixel box in the capture.</summary>
public sealed record EmblemHit(string Slug, double Shape, double Numeral, int X, int Y, int Width, int Height);

/// <summary>
/// Reads the Ranked 3.0 emblem at the right end of each scoreboard name box.
/// The shape finds the emblem, the white numeral gives the division, and the hue gives the tier.
/// Hue is used instead of exact colors because the game dims dead players and draws Copper redder
/// than the bundled art. Anything unclear returns null, so a row never shows a guessed rank.
/// </summary>
public sealed class RankEmblemReader
{
    /// <summary>Emblem center, measured from ranked scoreboards: 94.5% across the name box.</summary>
    public const double CenterX = 0.4732;
    public const double WidthOfScreen = 0.0142;
    public const double HeightOfStep = 0.688;
    /// <summary>Left edge of the area a rank emblem and its squad marker can cover.</summary>
    public const double ZoneLeft = 0.4535;

    /// <summary>Both checks have a floor, and together they must be convincing.</summary>
    public const double MinShape = 0.50;
    public const double MinNumeral = 0.60;
    public const double MinTotal = 1.25;
    public const double MinLegend = 0.62;
    const float Backdrop = 26;
    const int Legend = 5;
    const int Dark = 6;

    static readonly string[] Divisions = ["i", "ii", "iii", "iv", "v"];

    readonly Art[] _shields;
    readonly Art _dark;
    readonly Art? _legend;
    readonly Dictionary<(int Shape, int W, int H), Stamp> _stamps = [];
    readonly object _gate = new();

    /// <param name="art">RGBA pixels for the gold emblems and the Legend crest, by slug.</param>
    public RankEmblemReader(Func<string, (byte[] Rgba, int Width, int Height)?> art)
    {
        _shields = Divisions.Select(d => Art.From(art("gold-" + d) ?? throw new InvalidDataException("Missing gold-" + d))).ToArray();
        _dark = Art.From(art("copper-iii") ?? throw new InvalidDataException("Missing copper-iii"));
        _legend = art("legend") is { } legend ? Art.From(legend) : null;
    }

    public EmblemHit?[] ReadRows(byte[] rgb, int width, int height, ScoreboardPreset preset)
    {
        var hits = new EmblemHit?[10];
        for (var slot = 0; slot < 10; slot++)
        {
            hits[slot] = ReadAt(rgb, width, height,
                preset.EmblemCenter(slot) * width, preset.Centers[slot] * height,
                WidthOfScreen * preset.BoxScale * width, HeightOfStep * preset.Step * height);
        }
        return hits;
    }

    public EmblemHit? ReadAt(byte[] rgb, int width, int height, double centerX, double centerY, double emblemWidth, double emblemHeight)
    {
        var slackX = Math.Max(4, (int)Math.Ceiling(emblemWidth * 0.40));
        var slackY = Math.Max(3, (int)Math.Ceiling(emblemHeight * 0.20));
        lock (_gate)
        {
            Spot best = default;
            // Place it at the expected size first, then try slightly smaller and larger ones around that spot.
            var baseW = (int)Math.Round(emblemWidth);
            var baseH = (int)Math.Round(emblemHeight);
            foreach (var shape in Shapes()) Scan(shape, baseW, baseH, centerX, centerY, slackX, slackY, ref best);
            if (best.Score < MinShape - 0.12) return null;
            var (midX, midY) = (best.X + best.W / 2.0, best.Y + best.H / 2.0);
            foreach (var h in Sizes(baseH))
            foreach (var w in Sizes(baseW))
            foreach (var shape in Shapes())
                Scan(shape, w, h, midX, midY, 2, 2, ref best);
            if (best.Score < (best.Shape == Legend ? MinLegend : MinShape)) return null;
            var tone = Tone(rgb, width, best);
            if (best.Shape == Legend)
                return Tier(tone) == "platinum" ? new EmblemHit("legend", best.Score, 1, best.X, best.Y, best.W, best.H) : null;
            var tier = Tier(tone);
            if (tier is null) return null;
            var (division, numeral) = Division(rgb, width, height, best);
            return numeral < MinNumeral || numeral + best.Score < MinTotal ? null
                : new EmblemHit(tier + "-" + Divisions[division], best.Score, numeral, best.X, best.Y, best.W, best.H);

            void Scan(int shape, int w, int h, double cx, double cy, int slackX, int slackY, ref Spot top)
            {
                var stamp = StampFor(shape, w, h);
                var left = (int)Math.Round(cx - w / 2.0);
                var up = (int)Math.Round(cy - h / 2.0);
                for (var y = Math.Max(0, up - slackY); y <= Math.Min(height - h, up + slackY); y++)
                for (var x = Math.Max(0, left - slackX); x <= Math.Min(width - w, left + slackX); x++)
                {
                    var score = Correlate(rgb, width, x, y, w, stamp.All, stamp.Luma, luma: true);
                    if (score > top.Score) top = new Spot(score, shape, x, y, w, h);
                }
            }
        }
    }

    IEnumerable<int> Shapes()
    {
        yield return 2;
        yield return Dark;
        if (_legend is not null) yield return Legend;
    }

    static IEnumerable<int> Sizes(int middle)
    {
        var spread = Math.Max(1, (int)Math.Round(middle * 0.07));
        yield return middle;
        yield return middle - spread;
        yield return middle + spread;
    }

    (int Division, double Score) Division(byte[] rgb, int width, int height, Spot spot)
    {
        var best = (0, -1.0);
        for (var i = 0; i < Divisions.Length; i++)
        for (var dh = -1; dh <= 1; dh++)
        for (var dw = -1; dw <= 1; dw++)
        {
            var w = spot.W + dw;
            var h = spot.H + dh;
            var stamp = StampFor(i, w, h);
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                var x = spot.X + dx;
                var y = spot.Y + dy;
                if (x < 0 || y < 0 || x + w > width || y + h > height) continue;
                var score = Correlate(rgb, width, x, y, w, stamp.Numeral, stamp.White, luma: false);
                if (score > best.Item2) best = (i, score);
            }
        }
        return best;
    }

    (double Hue, double Sat) Tone(byte[] rgb, int width, Spot spot)
    {
        var stamp = StampFor(spot.Shape == Legend ? Legend : 2, spot.W, spot.H);
        double r = 0, g = 0, b = 0;
        foreach (var at in stamp.Tint)
        {
            var i = ((spot.Y + at / spot.W) * width + spot.X + at % spot.W) * 3;
            r += rgb[i];
            g += rgb[i + 1];
            b += rgb[i + 2];
        }
        return HueSat(r, g, b);
    }

    /// <summary>Tier for the average emblem color, or null when the hue belongs to no tier.</summary>
    public static string? Tier((double Hue, double Sat) tone)
    {
        if (tone.Sat < 0.13) return "silver";
        return tone.Hue switch
        {
            >= 350 or < 24.5 => "copper",
            < 34 => "bronze",
            < 75 => "gold",
            < 161 => "emerald",
            < 210 => "platinum",
            >= 225 and < 290 => "diamond",
            >= 300 => "champion",
            _ => null,
        };
    }

    static (double Hue, double Sat) HueSat(double r, double g, double b)
    {
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        if (max <= 0 || d <= 0) return (0, 0);
        var h = max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((h * 60 + 360) % 360, d / max);
    }

    /// <summary>Normalized correlation, which ignores overall brightness and contrast.</summary>
    static double Correlate(byte[] rgb, int width, int x, int y, int w, int[] pixels, float[] template, bool luma)
    {
        double sum = 0, squares = 0, cross = 0;
        for (var n = 0; n < pixels.Length; n++)
        {
            var at = pixels[n];
            var i = ((y + at / w) * width + x + at % w) * 3;
            var v = luma
                ? (rgb[i] * 3 + rgb[i + 1] * 6 + rgb[i + 2]) / 10.0
                : Math.Min(rgb[i], Math.Min(rgb[i + 1], rgb[i + 2]));
            sum += v;
            squares += v * v;
            cross += v * template[n];
        }
        var variance = squares - sum * sum / pixels.Length;
        // Under about 8 levels of deviation this is an empty name box, not an emblem.
        if (variance < 64.0 * pixels.Length) return -1;
        return cross / Math.Sqrt(variance);
    }

    Stamp StampFor(int shape, int w, int h)
    {
        if (_stamps.TryGetValue((shape, w, h), out var stamp)) return stamp;
        return _stamps[(shape, w, h)] = Stamp.Render(shape == Legend ? _legend! : shape == Dark ? _dark : _shields[shape], w, h);
    }

    readonly record struct Spot(double Score, int Shape, int X, int Y, int W, int H);

    sealed record Art(byte[] Rgba, int Width, int Left, int Top, int Right, int Bottom)
    {
        public static Art From((byte[] Rgba, int Width, int Height) image)
        {
            int left = image.Width, top = image.Height, right = 0, bottom = 0;
            for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Rgba[(y * image.Width + x) * 4 + 3] < 128) continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
            if (right <= left) throw new InvalidDataException("Empty emblem.");
            return new Art(image.Rgba, image.Width, left, top, right, bottom);
        }
    }

    /// <summary>One emblem drawn at scoreboard size, with templates already centered and scaled to unit length.</summary>
    sealed record Stamp(int[] All, float[] Luma, int[] Numeral, float[] White, int[] Tint)
    {
        public static Stamp Render(Art art, int w, int h)
        {
            var luma = new float[w * h];
            var white = new float[w * h];
            var numeral = new List<int>();
            var tint = new List<int>();
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (r, g, b, a) = Average(art, w, h, x, y);
                var at = y * w + x;
                luma[at] = (r * 3 + g * 6 + b) / 10;
                white[at] = Math.Min(r, Math.Min(g, b));
                var fx = (x + 0.5) / w;
                var fy = (y + 0.5) / h;
                if (fx is > 0.27 and < 0.73 && fy is > 0.20 and < 0.62) numeral.Add(at);
                var max = Math.Max(r, Math.Max(g, b));
                if (a > 0.98 && max > 110 && (max - white[at]) / max > 0.45) tint.Add(at);
            }
            var all = Enumerable.Range(0, w * h).ToArray();
            return new Stamp(all, Unit(luma, all), [.. numeral], Unit(white, numeral), [.. tint]);
        }

        static (float R, float G, float B, float A) Average(Art art, int w, int h, int x, int y)
        {
            var x0 = art.Left + (art.Right - art.Left) * x / w;
            var x1 = Math.Max(x0 + 1, art.Left + (art.Right - art.Left) * (x + 1) / w);
            var y0 = art.Top + (art.Bottom - art.Top) * y / h;
            var y1 = Math.Max(y0 + 1, art.Top + (art.Bottom - art.Top) * (y + 1) / h);
            float r = 0, g = 0, b = 0, a = 0;
            for (var yy = y0; yy < y1; yy++)
            for (var xx = x0; xx < x1; xx++)
            {
                var i = (yy * art.Width + xx) * 4;
                var alpha = art.Rgba[i + 3] / 255f;
                r += art.Rgba[i] * alpha + Backdrop * (1 - alpha);
                g += art.Rgba[i + 1] * alpha + Backdrop * (1 - alpha);
                b += art.Rgba[i + 2] * alpha + Backdrop * (1 - alpha);
                a += alpha;
            }
            var n = (float)((x1 - x0) * (y1 - y0));
            return (r / n, g / n, b / n, a / n);
        }

        static float[] Unit(float[] source, IReadOnlyList<int> pixels)
        {
            var mean = pixels.Average(at => (double)source[at]);
            var length = Math.Sqrt(pixels.Sum(at => (source[at] - mean) * (source[at] - mean)));
            return pixels.Select(at => (float)((source[at] - mean) / Math.Max(1e-6, length))).ToArray();
        }
    }
}
