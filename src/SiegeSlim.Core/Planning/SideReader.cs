namespace SiegeSlim.Core;

public static class PlanSide
{
    public const string Attack = "attack";
    public const string Defense = "defense";

    public static string? Normalize(string? side) => side is Attack or Defense ? side : null;
    public static string Other(string side) => side == Attack ? Defense : Attack;
}

/// <summary>What one scoreboard says about sides. Null means it could not be read, never a guess.</summary>
public sealed record SideScan(string? Side, string? FirstHalf, int? Round);

/// <summary>
/// Works out whether your team attacks or defends. Two places show it: the icon beside your score at the top
/// of the screen (crossed swords or a castle), and the round track in the scoreboard header, where the label
/// above each half is your team's side.
/// </summary>
public static class SideReader
{
    // Round columns and the labels above each half, as a share of the screen width.
    static readonly double[] QuickColumns = [0.4095, 0.4839, 0.5582, 0.6326, 0.7068];
    static readonly double[] QuickLabels = [0.447, 0.596];
    static readonly double[] RankedColumns = [0.3971, 0.4421, 0.4872, 0.5325, 0.5775, 0.6228, 0.6681, 0.7132, 0.7582];
    static readonly double[] RankedLabels = [0.442, 0.578, 0.668, 0.713, 0.758];
    // Some screens draw the whole scoreboard a little larger, around this point.
    const double Middle = 0.52;

    static double Usual(double x, double scale) => Middle + (x - Middle) / scale;
    static double OnScreen(double x, double scale) => Middle + (x - Middle) * scale;

    /// <summary>The strip that holds the labels above the round track.</summary>
    public static (double Left, double Top, double Right, double Bottom) LabelBand(ScoreboardPreset preset) =>
        (0.38, preset.HeaderTop - 0.005, 0.79, preset.HeaderTop + 0.030);

    public static string? LabelSide(string? text)
    {
        var word = new string((text ?? "").Where(char.IsLetter).ToArray()).ToUpperInvariant();
        return word switch
        {
            "ATK" or "ANG" or "ATT" or "ATQ" or "ATA" => PlanSide.Attack,
            "DEF" or "DÉF" or "VTG" or "DIF" => PlanSide.Defense,
            _ => null,
        };
    }

    /// <summary>Reads "ROUND 3" from the top of the screen. While operators are banned it sits lower.</summary>
    public static int? RoundNumber(IEnumerable<OcrLine> lines)
    {
        foreach (var line in lines)
        {
            if (line.CenterY is not (>= 0.055 and <= 0.115 or >= 0.19 and <= 0.225) || line.CenterX is < 0.45 or > 0.55) continue;
            var parts = line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !parts[0].All(char.IsLetter)) continue;
            if (int.TryParse(parts[^1], out var round) && round is >= 1 and <= 15) return round;
        }
        return null;
    }

    /// <param name="labels">Labels above the track. X is a share of the whole screen.</param>
    /// <param name="scale">How much larger than usual this screen draws the scoreboard.</param>
    public static SideScan FromHeader(IEnumerable<OcrLine> labels, int? round, double scale = 1)
    {
        var read = labels.Select(line => (X: Usual(line.CenterX, scale), Side: LabelSide(line.Text))).Where(label => label.Side is not null).ToList();
        if (read.Count == 0) return new SideScan(null, null, round);
        var ranked = Fit(read, RankedLabels) < Fit(read, QuickLabels);
        var spots = ranked ? RankedLabels : QuickLabels;
        string? At(int index)
        {
            foreach (var label in read)
                if (Math.Abs(label.X - spots[index]) < 0.015) return label.Side;
            return null;
        }
        var first = At(0) ?? (At(1) is string second ? PlanSide.Other(second) : null);
        if (first is null || round is null) return new SideScan(null, first, round);
        var half = ranked ? 3 : 2;
        string? side;
        if (round <= half) side = first;
        else if (round <= half * 2) side = PlanSide.Other(first);
        else if (ranked && round - half * 2 + 1 < spots.Length) side = At(round.Value - half * 2 + 1);
        else side = null;
        // With one label left the two tracks look alike, and they only agree on the side in some rounds.
        if (read.Count == 1 && round is 3 or 5 or 6) side = null;
        return new SideScan(side, first, round);

        static double Fit(List<(double X, string? Side)> read, double[] spots) =>
            read.Take(2).Sum(label => spots.Min(spot => Math.Abs(spot - label.X)));
    }

    /// <summary>
    /// The round in play has a lighter box behind both of its marks. A finished round only has a coloured
    /// tile behind the winner's mark, so both halves have to be lit.
    /// </summary>
    public static int? HighlightedRound(byte[] rgb, int width, int height, ScoreboardPreset preset, IEnumerable<OcrLine> labels)
    {
        var read = labels.Where(line => LabelSide(line.Text) is not null).Select(line => Usual(line.CenterX, preset.BoxScale)).ToList();
        if (read.Count == 0) return null;
        var ranked = read.Take(2).Sum(x => RankedLabels.Min(s => Math.Abs(s - x))) < read.Take(2).Sum(x => QuickLabels.Min(s => Math.Abs(s - x)));
        var columns = (ranked ? RankedColumns : QuickColumns).Select(x => OnScreen(x, preset.BoxScale)).ToArray();
        var span = preset.HeaderBottom - preset.HeaderTop;
        var middle = preset.HeaderTop + 0.61 * span;
        int? best = null;
        var bestStep = 12.0;
        for (var i = 0; i < columns.Length; i++)
        {
            var step = double.MaxValue;
            foreach (var (top, bottom) in new[] { (middle - 0.27 * span, middle - 0.06 * span), (middle + 0.06 * span, middle + 0.27 * span) })
            foreach (var side in new[] { -1, 1 })
            {
                var inside = Luma(rgb, width, height, columns[i] + side * 0.0075, top, bottom);
                var outside = Luma(rgb, width, height, columns[i] + side * 0.0125, top, bottom);
                step = Math.Min(step, inside - outside);
            }
            if (step <= bestStep) continue;
            bestStep = step;
            best = i + 1;
        }
        return best;
    }

    static double Luma(byte[] rgb, int width, int height, double x, double top, double bottom)
    {
        var cx = (int)(x * width);
        double sum = 0;
        var n = 0;
        for (var y = Math.Max(0, (int)(top * height)); y < Math.Min(height, (int)(bottom * height)); y++)
        for (var px = Math.Max(0, cx - 1); px <= Math.Min(width - 1, cx + 1); px++)
        {
            var i = (y * width + px) * 3;
            sum += (rgb[i] * 3 + rgb[i + 1] * 6 + rgb[i + 2]) / 10.0;
            n++;
        }
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>
    /// The white icon beside your score. A castle is solid down its middle; crossed swords are open above and
    /// below the crossing and reach into all four corners.
    /// </summary>
    public static string? FromIcon(byte[] rgb, int width, int height)
    {
        int x0 = (int)(0.4045 * width), x1 = (int)(0.4335 * width), y0 = (int)(0.004 * height), y1 = (int)(0.066 * height);
        int left = x1, right = -1, top = y1, bottom = -1, white = 0;
        for (var y = y0; y < y1; y++)
        for (var x = x0; x < x1; x++)
        {
            if (!White(x, y)) continue;
            white++;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }
        var w = right - left + 1;
        var h = bottom - top + 1;
        if (white < 40 || w < 0.008 * width || h < 0.018 * height || w > 0.026 * width) return null;
        var fill = white / (double)(w * h);
        if (fill is < 0.18 or > 0.92) return null;
        var middle = (Fill(0.38, 0.62, 0.02, 0.24) + Fill(0.38, 0.62, 0.76, 0.98)) / 2;
        var core = Fill(0.38, 0.62, 0.35, 0.65);
        var sides = (Fill(0.0, 0.2, 0.38, 0.62) + Fill(0.8, 1.0, 0.38, 0.62)) / 2;
        if (core < 0.5) return null;
        if (middle > 0.75) return PlanSide.Defense;
        if (middle < 0.35 && sides < 0.45) return PlanSide.Attack;
        return null;

        bool White(int x, int y)
        {
            var i = (y * width + x) * 3;
            return rgb[i] > 185 && rgb[i + 1] > 185 && rgb[i + 2] > 185;
        }

        double Fill(double l, double r, double t, double b)
        {
            int n = 0, on = 0;
            for (var y = top + (int)(t * h); y < top + b * h; y++)
            for (var x = left + (int)(l * w); x < left + r * w; x++)
            {
                n++;
                if (White(x, y)) on++;
            }
            return n == 0 ? 0 : on / (double)n;
        }
    }

    /// <summary>Both sources have to agree when both were read. If they do not, the person picks.</summary>
    public static SideScan Combine(SideScan header, string? icon)
    {
        var side = header.Side is null ? icon : icon is null || icon == header.Side ? header.Side : null;
        // Rounds one and two are in the first half in every mode.
        var first = header.FirstHalf ?? (icon is not null && header.Round is 1 or 2 ? icon : null);
        return new SideScan(side, first, header.Round);
    }
}
