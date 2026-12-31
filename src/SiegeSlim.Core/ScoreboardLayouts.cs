namespace SiegeSlim.Core;

/// <summary>Measured 5v5 scoreboard geometry for one Siege aspect layout.</summary>
public sealed class ScoreboardPreset
{
    public required string Name { get; init; }
    public required double HeaderTop { get; init; }
    public required double HeaderBottom { get; init; }
    public required double YourTop { get; init; }
    public required double YourBottom { get; init; }
    public required double EnemyTop { get; init; }
    public required double EnemyBottom { get; init; }
    public required double FooterTop { get; init; }
    public required double FooterBottom { get; init; }
    public required double FooterCenter { get; init; }
    public required double Step { get; init; }
    public required double[] YourCenters { get; init; }
    public required double[] EnemyCenters { get; init; }

    /// <summary>The name box of each row, when it was found in the picture. Fractions of the screen width.</summary>
    public (double Left, double Right)[]? Boxes { get; init; }

    public double RowHalf => 0.42 * Step;
    public double[] Centers => [.. YourCenters, .. EnemyCenters];

    public (double Left, double Top, double Right, double Bottom) RowBand(int slot)
    {
        var center = Centers[slot];
        return (NameLeft(slot), center - RowHalf, NameRight(slot), center + RowHalf);
    }

    /// <summary>1 for the usual box. Some screens draw the whole scoreboard a little larger.</summary>
    public double BoxScale => Boxes is null ? 1 : Boxes.Select(box => box.Right - box.Left).Order().ElementAt(Boxes.Length / 2) / ScoreboardLayouts.BoxWidth;

    // The icons before a name keep their distance to the left edge of the box, the rank its distance to the right edge.
    public double NameLeft(int slot) => Boxes is null ? ScoreboardLayouts.NameLeft : Boxes[slot].Left + 0.0555 * BoxScale;
    public double NameRight(int slot) => Boxes is null ? ScoreboardLayouts.NameRight : Boxes[slot].Right + 0.0007;
    public double EmblemCenter(int slot) => Boxes is null ? RankEmblemReader.CenterX : Boxes[slot].Right - 0.0117 * BoxScale;
    public double EmblemZone(int slot) => Boxes is null ? RankEmblemReader.ZoneLeft : Boxes[slot].Right - 0.0308 * BoxScale;

    public (double Left, double Top, double Right, double Bottom) HeaderBand =>
        (Boxes is null ? 0.262 : Boxes.Select(box => box.Left).Order().ElementAt(Boxes.Length / 2) - 0.009, HeaderTop, 0.72, HeaderBottom);
}

/// <summary>
/// 16:9, 3:2, and 4:3 stretched scoreboard layouts. Username OCR uses the same
/// X crop on every layout so operator, platform, and chat icons stay out.
/// </summary>
public static class ScoreboardLayouts
{
    public const double NameLeft = 0.326;
    public const double NameRight = 0.485;
    /// <summary>Usual width of a name box, from its left line to its right line.</summary>
    public const double BoxWidth = 0.2136;
    public const double ProfileTop = 0.25;
    public const double ProfileBottom = 0.85;

    public static readonly ScoreboardPreset SixteenNine = new()
    {
        Name = "16:9",
        HeaderTop = 0.145,
        HeaderBottom = 0.265,
        YourTop = 0.295,
        YourBottom = 0.535,
        EnemyTop = 0.555,
        EnemyBottom = 0.795,
        FooterTop = 0.805,
        FooterBottom = 0.840,
        FooterCenter = 0.822,
        Step = 0.0470,
        YourCenters = [0.3202, 0.3665, 0.4152, 0.4597, 0.5083],
        EnemyCenters = [0.5811, 0.6284, 0.6756, 0.7229, 0.7692],
    };

    public static readonly ScoreboardPreset ThreeTwo = new()
    {
        Name = "3:2",
        HeaderTop = 0.205,
        HeaderBottom = 0.285,
        YourTop = 0.325,
        YourBottom = 0.527,
        EnemyTop = 0.548,
        EnemyBottom = 0.748,
        FooterTop = 0.755,
        FooterBottom = 0.790,
        FooterCenter = 0.7705,
        Step = 0.0399,
        YourCenters = [0.3475, 0.3873, 0.4272, 0.4671, 0.5070],
        EnemyCenters = [0.5681, 0.6080, 0.6478, 0.6877, 0.7275],
    };

    public static readonly ScoreboardPreset FourThree = new()
    {
        Name = "4:3",
        HeaderTop = 0.250,
        HeaderBottom = 0.315,
        YourTop = 0.348,
        YourBottom = 0.525,
        EnemyTop = 0.544,
        EnemyBottom = 0.721,
        FooterTop = 0.730,
        FooterBottom = 0.760,
        FooterCenter = 0.743,
        Step = 0.0354,
        YourCenters = [0.3654, 0.4020, 0.4373, 0.4712, 0.5070],
        EnemyCenters = [0.5613, 0.5975, 0.6328, 0.6681, 0.7033],
    };

    public static IReadOnlyList<ScoreboardPreset> All { get; } = [SixteenNine, ThreeTwo, FourThree];

    public static ScoreboardPreset Detect(byte[] rgb, int width, int height, IReadOnlyList<OcrLine>? lines = null)
    {
        var footer = FooterPreset(lines);
        if (footer is not null) return footer;
        var profile = BrightProfile(rgb, width, height);
        return DetectProfile(profile, height);
    }

    public static ScoreboardPreset DetectProfile(IReadOnlyList<double> profile, int height)
    {
        ScoreboardPreset best = SixteenNine;
        var bestScore = double.NegativeInfinity;
        foreach (var preset in All)
        {
            var score = Score(preset, profile, height);
            if (score <= bestScore) continue;
            bestScore = score;
            best = preset;
        }
        return best;
    }

    public static ScoreboardPreset DetectFromLines(IReadOnlyList<OcrLine> lines)
    {
        var footer = FooterPreset(lines);
        if (footer is not null) return footer;
        ScoreboardPreset best = SixteenNine;
        var bestScore = -1;
        foreach (var preset in All)
        {
            var score = 0;
            foreach (var line in lines)
            {
                if (line.CenterX < NameLeft || line.CenterX > NameRight) continue;
                if (ScoreboardText.PlayerName(line.Text) is null) continue;
                if (SlotFor(preset, line.CenterY) >= 0) score++;
            }
            if (score <= bestScore) continue;
            bestScore = score;
            best = preset;
        }
        return best;
    }

    /// <summary>
    /// Siege shrinks the whole scoreboard around one height as the aspect ratio narrows, so the rows of any
    /// layout are the 16:9 rows scaled around it. Finds the scale that lands on the names that were read.
    /// Keeps the preset when too few names line up to be sure.
    /// </summary>
    public static ScoreboardPreset Refine(ScoreboardPreset preset, IReadOnlyList<OcrLine> lines)
    {
        const double anchor = 0.503;
        const double close = 0.004;
        var ys = lines.Where(line => line.X < NameRight && line.X + line.Width > NameLeft && line.CenterY > 0.29 && line.CenterY < 0.80)
            .Select(line => line.CenterY).ToList();
        int Hits(double[] centers) => centers.Count(center => ys.Any(y => Math.Abs(y - center) <= close));
        double Off(double[] centers) => centers.Sum(center => ys.Count == 0 ? close : Math.Min(close, ys.Min(y => Math.Abs(y - center))));
        var bestCenters = preset.Centers;
        var hits = Hits(bestCenters);
        var off = Off(bestCenters);
        var bestScale = 0.0;
        for (var scale = 0.70; scale <= 1.02; scale += 0.0025)
        {
            var centers = SixteenNine.Centers.Select(y => anchor + scale * (y - anchor)).ToArray();
            var h = Hits(centers);
            var o = Off(centers);
            // Move off a measured preset only for a clearly better fit.
            if (h < 5 || o >= off - (bestScale == 0 ? close : 0)) continue;
            (bestCenters, hits, off, bestScale) = (centers, h, o, scale);
        }
        if (bestScale == 0) return preset;
        double At(double y) => anchor + bestScale * (y - anchor);
        var wide = SixteenNine;
        return new ScoreboardPreset
        {
            Name = preset.Name,
            HeaderTop = At(wide.HeaderTop),
            HeaderBottom = At(wide.HeaderBottom),
            YourTop = At(wide.YourTop),
            YourBottom = At(wide.YourBottom),
            EnemyTop = At(wide.EnemyTop),
            EnemyBottom = At(wide.EnemyBottom),
            FooterTop = At(wide.FooterTop),
            FooterBottom = At(wide.FooterBottom),
            FooterCenter = At(wide.FooterCenter),
            Step = wide.Step * bestScale,
            YourCenters = bestCenters[..5],
            EnemyCenters = bestCenters[5..],
        };
    }

    /// <summary>
    /// Finds the thin lines at both ends of the name boxes, so names and ranks are looked for where this screen
    /// draws them. A selected row is drawn a little wider and higher than the rest. Keeps the preset when the
    /// lines are not clear.
    /// </summary>
    public static ScoreboardPreset FindBoxes(ScoreboardPreset preset, byte[] rgb, int width, int height)
    {
        const double clear = 12;
        var side = Math.Max(2, (int)Math.Round(width / 640.0));
        double Value(int x, int y)
        {
            var i = (y * width + x) * 3;
            return Math.Max(rgb[i], Math.Max(rgb[i + 1], rgb[i + 2]));
        }
        // A line is brighter than both sides along nearly the whole height of the row.
        double Line(int x, int slot)
        {
            if (x < side || x >= width - side) return 0;
            var marks = new double[13];
            for (var i = 0; i < marks.Length; i++)
            {
                var y = Math.Clamp((int)((preset.Centers[slot] + (i / 12.0 - 0.5) * 0.6 * preset.Step) * height), 0, height - 1);
                marks[i] = Value(x, y) - Math.Max(Value(x - side, y), Value(x + side, y));
            }
            Array.Sort(marks);
            return marks[2];
        }
        int? Shared(double from, double to)
        {
            int Rows(int x) => Enumerable.Range(0, 10).Count(slot => Line(x, slot) >= clear);
            for (var x = (int)(from * width); x <= (int)(to * width); x++)
            {
                if (Rows(x) < 6) continue;
                // The line is a few pixels wide on large screens. Its middle is the clearest.
                return Enumerable.Range(x, side + 1).MaxBy(at => Enumerable.Range(0, 10).Sum(slot => Math.Min(80, Line(at, slot))));
            }
            return null;
        }
        if (Shared(0.235, 0.295) is not int left || Shared(0.465, 0.505) is not int right) return preset;
        var scale = (right - left) / (double)width / BoxWidth;
        if (scale is < 0.88 or > 1.18) return preset;
        bool Has(int slot, double from, double to) =>
            Enumerable.Range((int)(from * width), Math.Max(1, (int)((to - from) * width))).Any(x => Line(x, slot) >= clear);
        var usual = (Left: left / (double)width, Right: right / (double)width);
        var boxes = Enumerable.Repeat(usual, 10).ToArray();
        var centers = preset.Centers;
        for (var slot = 0; slot < 10; slot++)
        {
            if (Has(slot, usual.Left - 0.0015, usual.Left + 0.0015)) continue;
            if (!Has(slot, usual.Left - 0.0075, usual.Left - 0.0025) || !Has(slot, usual.Right + 0.0025, usual.Right + 0.0075)) continue;
            boxes[slot] = (usual.Left - 0.0047, usual.Right + 0.0047);
            centers[slot] -= 0.11 * preset.Step;
        }
        return new ScoreboardPreset
        {
            Name = preset.Name,
            HeaderTop = preset.HeaderTop,
            HeaderBottom = preset.HeaderBottom,
            YourTop = preset.YourTop,
            YourBottom = preset.YourBottom,
            EnemyTop = preset.EnemyTop,
            EnemyBottom = preset.EnemyBottom,
            FooterTop = preset.FooterTop,
            FooterBottom = preset.FooterBottom,
            FooterCenter = preset.FooterCenter,
            Step = preset.Step,
            YourCenters = centers[..5],
            EnemyCenters = centers[5..],
            Boxes = boxes,
        };
    }

    public static double[] BrightProfile(byte[] rgb, int width, int height)
    {
        var profile = new double[Math.Max(1, height)];
        var x0 = Math.Clamp((int)(NameLeft * width), 0, Math.Max(0, width - 1));
        var x1 = Math.Clamp((int)Math.Ceiling(NameRight * width), x0 + 1, width);
        var span = Math.Max(1, x1 - x0);
        for (var y = 0; y < height; y++)
        {
            var bright = 0;
            for (var x = x0; x < x1; x++)
            {
                var i = (y * width + x) * 3;
                var luma = (rgb[i] * 3 + rgb[i + 1] * 6 + rgb[i + 2]) / 10;
                if (luma >= 175) bright++;
            }
            profile[y] = bright / (double)span;
        }
        return profile;
    }

    public static int SlotFor(ScoreboardPreset preset, double y)
    {
        if (y >= preset.YourTop && y <= preset.YourBottom && y < preset.EnemyTop)
            return Nearest(y, preset.YourCenters);
        if (y >= preset.EnemyTop && y <= preset.EnemyBottom)
            return 5 + Nearest(y, preset.EnemyCenters);
        return -1;
    }

    static ScoreboardPreset? FooterPreset(IReadOnlyList<OcrLine>? lines)
    {
        if (lines is null) return null;
        foreach (var line in lines)
        {
            var text = line.Text.ToUpperInvariant();
            if (!text.Contains("MATCH ID") && !text.Contains("CLICK")) continue;
            ScoreboardPreset? best = null;
            var dist = double.MaxValue;
            foreach (var preset in All)
            {
                var next = Math.Abs(line.CenterY - preset.FooterCenter);
                if (next >= dist) continue;
                dist = next;
                best = preset;
            }
            if (best is not null && dist <= 0.03) return best;
        }
        return null;
    }

    static double Score(ScoreboardPreset preset, IReadOnlyList<double> profile, int height)
    {
        var rows = 0.0;
        foreach (var center in preset.Centers)
            rows += Band(profile, height, center - preset.RowHalf, center + preset.RowHalf);
        rows /= 10;
        var gap = Band(profile, height, preset.YourBottom, preset.EnemyTop);
        var above = Band(profile, height, ProfileTop, preset.YourTop);
        var below = Band(profile, height, preset.EnemyBottom, ProfileBottom);
        return rows - 0.65 * gap - 0.40 * (above + below) / 2;
    }

    static double Band(IReadOnlyList<double> profile, int height, double top, double bottom)
    {
        var y0 = Math.Clamp((int)Math.Floor(top * height), 0, height - 1);
        var y1 = Math.Clamp((int)Math.Ceiling(bottom * height), y0 + 1, height);
        var sum = 0.0;
        for (var y = y0; y < y1; y++) sum += profile[y];
        return sum / (y1 - y0);
    }

    static int Nearest(double y, double[] centers)
    {
        var best = 0;
        var dist = double.MaxValue;
        for (var i = 0; i < centers.Length; i++)
        {
            var next = Math.Abs(y - centers[i]);
            if (next >= dist) continue;
            dist = next;
            best = i;
        }
        return best;
    }
}
