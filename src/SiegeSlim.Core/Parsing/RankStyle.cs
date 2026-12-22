namespace SiegeSlim.Core;

public static class RankStyle
{
    public static string Humanize(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug)) return "—";
        var parts = slug.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1 && parts[0].Length <= 3 && parts[0][0] is 'v' or 'V' && char.IsDigit(parts[0][^1]))
            parts = parts[1..];
        return string.Join(' ', parts.Select(Pretty));
    }

    static string Pretty(string token) => token.ToLowerInvariant() switch
    {
        "i" => "I",
        "ii" => "II",
        "iii" => "III",
        "iv" => "IV",
        "v" => "V",
        "vi" => "VI",
        _ => char.ToUpperInvariant(token[0]) + token[1..],
    };

    public static string ColorFor(string? slug)
    {
        var s = slug?.ToLowerInvariant() ?? "";
        if (s.Contains("legend")) return "#38D9D9";
        if (s.Contains("champion")) return "#e23d5a";
        if (s.Contains("diamond")) return "#b48cff";
        if (s.Contains("emerald")) return "#3ecf8e";
        if (s.Contains("platinum")) return "#4fd2c4";
        if (s.Contains("gold")) return "#e0b84a";
        if (s.Contains("silver")) return "#c5c8ce";
        if (s.Contains("bronze")) return "#c4895a";
        if (s.Contains("copper")) return "#b15a3c";
        if (s.Contains("unranked") || s.Contains("unranked")) return "#8b8d93";
        return "#8b8d93";
    }
}

public static class Fmt
{
    public static string Kd(double? v) => v is null ? "—" : v.Value.ToString("0.00");
    public static string Wr(double? v) => v is null ? "—" : v.Value.ToString("0") + "%";
    public static string Num(double? v, string format = "0.00") => v is null ? "—" : v.Value.ToString(format);
    public static string Int(int? v) => v is null ? "?" : v.Value.ToString("N0");
    public static string Int(int v) => v.ToString("N0");

    public static string CompareCount(int current, int? previous)
    {
        if (previous is null || previous == 0) return "";
        var pct = 100.0 * (current - previous.Value) / previous.Value;
        var arrow = pct >= 0 ? "↑" : "↓";
        return $"{arrow} {Math.Abs(pct):0}% vs last season";
    }

    public static string CompareRatio(double? current, double? previous, bool percentPoints)
    {
        if (current is null || previous is null) return "";
        var delta = current.Value - previous.Value;
        var arrow = delta >= 0 ? "↑" : "↓";
        var body = percentPoints ? $"{Math.Abs(delta):0.0} pts" : Math.Abs(delta).ToString("0.00");
        return $"{arrow} {body} vs last season";
    }

    public static bool Up(double? current, double? previous) =>
        current is not null && previous is not null && current >= previous;
}
