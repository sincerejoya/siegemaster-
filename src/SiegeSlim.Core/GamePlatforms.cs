namespace SiegeSlim.Core;

public static class GamePlatforms
{
    public static readonly string[] Keys = ["pc", "xbl", "psn"];

    public static string Normalize(string? value)
    {
        var text = (value ?? "").Trim().ToLowerInvariant();
        return text switch
        {
            "pc" or "uplay" or "windows" => "pc",
            "xbl" or "xbox" or "xb" or "xb1" or "xsx" => "xbl",
            "psn" or "ps" or "ps4" or "ps5" or "playstation" => "psn",
            "all" => "all",
            _ => text.Length == 0 ? "pc" : text,
        };
    }

    public static string Label(string? value) => Normalize(value) switch
    {
        "xbl" => "Xbox",
        "psn" => "PSN",
        "all" => "All",
        _ => "PC",
    };

    public static string StatsSlug(string? value) => Normalize(value) switch
    {
        "xbl" => "xbl",
        "psn" => "psn",
        _ => "pc",
    };

    public static string Missing(string? value) =>
        "No " + Label(value) + " stats are linked to this account.";
}
