namespace SiegeSlim.Core;

public static class PlanMaps
{
    public static IReadOnlyList<string> Names { get; } =
    [
        "Bank", "Border", "Calypso Casino", "Chalet", "Close Quarter", "Clubhouse", "Coastline", "Consulate", "Emerald Plains", "Favela",
        "Fortress", "Hereford Base", "House", "Kafe Dostoyevsky", "Kanal", "Lair", "Nighthaven Labs", "Oregon", "Outback",
        "Presidential Plane", "Skyscraper", "Stadium Alpha", "Stadium Bravo", "Theme Park", "Tower", "Villa", "Yacht",
    ];

    /// <summary>The floor name in a picture's file name: "2-1f.png" is 1F and "1-sub-basement.png" is Sub basement.</summary>
    public static string FloorName(string path)
    {
        var name = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(path), @"^\s*\d+[-_ ]+", "").Replace('-', ' ').Replace('_', ' ').Trim();
        if (name.Length == 0) return "Floor";
        if (name.Length > 24) name = name[..24];
        return System.Text.RegularExpressions.Regex.IsMatch(name, @"^\d+[fF]$") ? name.ToUpperInvariant() : char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>The name in <see cref="Names"/> for whatever the scoreboard said, or null.</summary>
    public static string? Find(string? map)
    {
        var key = MapThumbnails.Key(map);
        return key is null ? null : Names.FirstOrDefault(name => MapThumbnails.Key(name) == key);
    }
}

public static class PlanOperators
{
    public static IReadOnlyList<string> Attackers { get; } =
    [
        "Ace", "Amaru", "Ash", "Blackbeard", "Blitz", "Brava", "Buck", "Capitao", "Deimos", "Dokkaebi", "Finka", "Flores", "Fuze", "Glaz",
        "Gridlock", "Grim", "Hibana", "Iana", "IQ", "Jackal", "Kali", "Lion", "Maverick", "Montagne", "Nokk", "Nomad", "Osa", "Ram",
        "Rauora", "Sens", "Sledge", "Striker", "Thatcher", "Thermite", "Twitch", "Ying", "Zero", "Zofia",
    ];

    public static IReadOnlyList<string> Defenders { get; } =
    [
        "Alibi", "Aruni", "Azami", "Bandit", "Castle", "Caveira", "Clash", "Denari", "Doc", "Echo", "Ela", "Fenrir", "Frost", "Goyo",
        "Jager", "Kaid", "Kapkan", "Lesion", "Maestro", "Melusi", "Mira", "Mozzie", "Mute", "Oryx", "Pulse", "Rook", "Sentry", "Skopos",
        "Smoke", "Solis", "Tachanka", "Thorn", "Thunderbird", "Tubarao", "Valkyrie", "Vigil", "Wamai", "Warden",
    ];

    public static IReadOnlyList<string> For(string side) => side == PlanSide.Attack ? Attackers : Defenders;

    /// <summary>Quick marks for each side: a short id and what it means.</summary>
    public static IReadOnlyList<(string Id, string Name)> Marks(string side) => side == PlanSide.Attack
        ? [("breach", "Hard breach"), ("drone", "Drone"), ("plant", "Plant spot"), ("smoke", "Smoke"), ("hold", "Watch here")]
        : [("wall", "Reinforce"), ("hole", "Open a rotate"), ("trap", "Trap"), ("cam", "Camera"), ("hold", "Watch here")];
}
