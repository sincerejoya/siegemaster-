namespace SiegeSlim.Core;

/// <summary>
/// Maps a Siege map name or stats slug to a bundled thumbnail file.
/// </summary>
public static class MapThumbnails
{
    static readonly Dictionary<string, string> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bank"] = "bank",
        ["border"] = "border",
        ["calypsocasino"] = "calypso",
        ["calypso"] = "calypso",
        ["chalet"] = "chalet",
        ["closequarter"] = "closequarter",
        ["clubhouse"] = "clubhouse",
        ["club"] = "clubhouse",
        ["coastline"] = "coastline",
        ["coast"] = "coastline",
        ["consulate"] = "consulate",
        ["emeraldplains"] = "emerald",
        ["emerald"] = "emerald",
        ["favela"] = "favela",
        ["fortress"] = "fortress",
        ["herefordbase"] = "hereford",
        ["hereford"] = "hereford",
        ["house"] = "house",
        ["kafedostoyevsky"] = "kafe",
        ["kafe"] = "kafe",
        ["dostoyevsky"] = "kafe",
        ["cafedostoyevsky"] = "kafe",
        ["cafe"] = "kafe",
        ["kanal"] = "kanal",
        ["lair"] = "lair",
        ["nighthavenlabs"] = "nighthaven",
        ["nighthaven"] = "nighthaven",
        ["oregon"] = "oregon",
        ["outback"] = "outback",
        ["presidentialplane"] = "plane",
        ["plane"] = "plane",
        ["skyscraper"] = "skyscraper",
        ["skycraper"] = "skyscraper",
        ["stadiumalpha"] = "stadiumalpha",
        ["stadiumbravo"] = "stadium",
        ["stadium"] = "stadium",
        ["themepark"] = "themepark",
        ["tower"] = "tower",
        ["villa"] = "villa",
        ["yacht"] = "yacht",
    };

    public static IReadOnlyCollection<string> Files { get; } =
        Keys.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToArray();

    public static string? Key(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var compact = new string(name.Where(char.IsLetterOrDigit).ToArray());
        if (compact.Length == 0) return null;
        if (Keys.TryGetValue(compact, out var key)) return key;
        foreach (var pair in Keys)
        {
            if (pair.Key.Length >= 5 && compact.StartsWith(pair.Key, StringComparison.OrdinalIgnoreCase))
                return pair.Value;
        }
        return null;
    }
}
