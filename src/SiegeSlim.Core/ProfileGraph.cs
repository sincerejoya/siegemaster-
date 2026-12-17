namespace SiegeSlim.Core;

public sealed class GraphSample
{
    public DateTimeOffset At { get; init; }
    public string Season { get; init; } = "";
    public double Rp { get; init; }
    public double Kd { get; init; }
    public double Wr { get; init; }
    public double Hs { get; init; }
    public double Kpm { get; init; }
    public double Matches { get; init; }
    public bool HasRp { get; init; }
    public bool HasKd { get; init; }
    public bool HasWr { get; init; }
    public bool HasHs { get; init; }
    public bool HasKpm { get; init; }
    public bool HasMatches { get; init; }

    public bool Has(string metric) => metric switch
    {
        "kd" => HasKd,
        "wr" => HasWr,
        "hs" => HasHs,
        "kpm" => HasKpm,
        "matches" => HasMatches,
        _ => HasRp,
    };

    public double Value(string metric) => metric switch
    {
        "kd" => Kd,
        "wr" => Wr,
        "hs" => Hs,
        "kpm" => Kpm,
        "matches" => Matches,
        _ => Rp,
    };
}

public static class ProfileGraph
{
    public static readonly string[] KnownSeasons = ["High Stakes", "Daybreak", "Deadly Omen", "Commanding Force", "Heavy Mettle"];

    public static string NormalizeMetric(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "kd" or "k/d" => "kd",
        "wr" or "winrate" or "win rate" => "wr",
        "hs" or "hs%" or "headshot" => "hs",
        "kpm" => "kpm",
        "matches" or "matches played" => "matches",
        _ => "rp",
    };

    public static string NormalizeRange(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "30d" or "month" => "30d",
        "1y" or "year" => "1y",
        "season" => "season",
        _ => "7d",
    };

    public static string MetricLabel(string? metric) => NormalizeMetric(metric) switch
    {
        "kd" => "K/D",
        "wr" => "Win Rate",
        "hs" => "Headshot %",
        "kpm" => "KPM",
        "matches" => "Matches",
        _ => "RP",
    };

    public static List<string> SeasonChoices(IEnumerable<GraphSample> samples)
    {
        var list = new List<string> { "All Seasons" };
        foreach (var name in samples.Select(s => s.Season).Where(s => !string.IsNullOrWhiteSpace(s)).Concat(KnownSeasons))
        {
            if (!list.Contains(name, StringComparer.OrdinalIgnoreCase)) list.Add(name);
        }
        return list;
    }

    public static List<ChartPoint> Filter(IEnumerable<GraphSample> samples, string? metric, string? range, string? season, DateTimeOffset now)
    {
        var key = NormalizeMetric(metric);
        var window = NormalizeRange(range);
        var seasonName = string.IsNullOrWhiteSpace(season) || season.Equals("All Seasons", StringComparison.OrdinalIgnoreCase)
            ? ""
            : season.Trim();
        var source = samples.ToList();
        IEnumerable<GraphSample> rows = source;
        if (window == "season")
        {
            var chosen = seasonName.Length > 0
                ? seasonName
                : source.OrderByDescending(s => s.At).Select(s => s.Season).FirstOrDefault(s => s.Length > 0) ?? "";
            if (chosen.Length > 0)
                rows = source.Where(s => s.Season.Equals(chosen, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            var start = window switch
            {
                "30d" => now.AddDays(-30),
                "1y" => now.AddDays(-365),
                _ => now.AddDays(-7),
            };
            rows = source.Where(s => s.At >= start && s.At <= now.AddMinutes(1));
            if (seasonName.Length > 0)
                rows = rows.Where(s => s.Season.Equals(seasonName, StringComparison.OrdinalIgnoreCase));
        }
        var format = window == "1y" ? "MMM" : "M/d";
        return rows.Where(s => s.Has(key)).OrderBy(s => s.At).Select(s => new ChartPoint
        {
            Label = s.At.ToLocalTime().ToString(format),
            Value = s.Value(key),
            At = s.At,
        }).ToList();
    }

    public static string Readout(IReadOnlyList<ChartPoint> points, string? metric)
    {
        if (points.Count == 0) return "No points in this range";
        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        var avg = points.Average(p => p.Value);
        var delta = points[^1].Value - points[0].Value;
        var unit = Unit(metric);
        return "min " + Text(min, metric) + unit
            + "   max " + Text(max, metric) + unit
            + "   avg " + Text(avg, metric) + unit
            + "   Δ " + Signed(delta, metric) + unit;
    }

    public static List<GraphSample> From(IEnumerable<ChartPoint> sessions, IEnumerable<MatchListItem> matches, string? season)
    {
        var name = season ?? "";
        var list = new List<GraphSample>();
        foreach (var point in sessions)
        {
            list.Add(new GraphSample
            {
                At = point.At ?? DateTimeOffset.UnixEpoch,
                Season = name,
                Rp = point.Value,
                HasRp = point.At is not null,
            });
        }
        foreach (var match in matches)
        {
            var at = match.Ended == default ? match.Started : match.Ended;
            if (at == default) continue;
            var win = !(match.Outcome.Equals("loss", StringComparison.OrdinalIgnoreCase) || match.Outcome == "L");
            list.Add(new GraphSample
            {
                At = at,
                Season = name,
                Kd = match.Kd ?? 0,
                Wr = win ? 100 : 0,
                Hs = match.Hs is null ? 0 : match.Hs.Value <= 1 ? match.Hs.Value * 100 : match.Hs.Value,
                Matches = 1,
                Rp = match.RpDelta ?? 0,
                HasKd = match.Kd is not null,
                HasWr = true,
                HasHs = match.Hs is not null,
                HasMatches = true,
                HasRp = match.RpDelta is not null,
            });
        }
        return list;
    }

    static string Unit(string? metric) => NormalizeMetric(metric) switch
    {
        "wr" or "hs" => "%",
        _ => "",
    };

    static string Text(double value, string? metric) => NormalizeMetric(metric) is "kd" or "kpm"
        ? value.ToString("0.00")
        : value.ToString("0.##");

    static string Signed(double value, string? metric)
    {
        var body = Text(Math.Abs(value), metric);
        return value >= 0 ? "+" + body : "-" + body;
    }
}
