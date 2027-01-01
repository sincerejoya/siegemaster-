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
    /// <summary>In the order Ubisoft released them, launch operators first.</summary>
    public static IReadOnlyList<string> Attackers { get; } =
    [
        "Sledge", "Thatcher", "Ash", "Thermite", "Twitch", "Montagne", "Glaz", "Fuze", "Blitz", "IQ",
        "Buck", "Blackbeard", "Capitao", "Hibana", "Jackal", "Ying", "Zofia", "Dokkaebi", "Lion", "Finka", "Maverick", "Nomad",
        "Gridlock", "Nokk", "Amaru", "Kali", "Iana", "Ace", "Zero", "Flores", "Osa", "Sens", "Grim", "Brava", "Ram",
        "Deimos", "Striker", "Rauora", "Solid Snake",
    ];

    /// <summary>In the order Ubisoft released them, launch operators first.</summary>
    public static IReadOnlyList<string> Defenders { get; } =
    [
        "Smoke", "Mute", "Castle", "Pulse", "Doc", "Rook", "Kapkan", "Tachanka", "Jager", "Bandit",
        "Frost", "Valkyrie", "Caveira", "Echo", "Mira", "Lesion", "Ela", "Vigil", "Maestro", "Alibi", "Clash", "Kaid",
        "Mozzie", "Warden", "Goyo", "Wamai", "Oryx", "Melusi", "Aruni", "Thunderbird", "Thorn", "Azami", "Solis", "Fenrir", "Tubarao",
        "Sentry", "Skopos", "Denari", "Noor",
    ];
    public static IReadOnlyList<string> For(string side) => side == PlanSide.Attack ? Attackers : Defenders;

    /// <summary>Quick marks for each side: a short id and what it means.</summary>
    public static IReadOnlyList<(string Id, string Name)> Marks(string side) => side == PlanSide.Attack
        ? [("drone", "Drone"), ("breach", "Hard breach"), ("plant", "Defuser"), ("smoke", "Smoke"), ("hold", "Watch here")]
        : [("wall", "Reinforce"), ("hole", "Open a rotate"), ("trap", "Trap"), ("cam", "Camera"), ("hold", "Watch here")];
}
