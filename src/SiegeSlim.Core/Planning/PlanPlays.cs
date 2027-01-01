using System.Text.Json;

namespace SiegeSlim.Core;

/// <summary>A saved plan for one map and side, over all of its floors.</summary>
public sealed record PlanPlay
{
    public const int MaxItems = 200;
    public const int MaxName = 40;

    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Board { get; init; } = "";
    public List<PlanItem> Items { get; init; } = [];

    public bool IsValid => Id is { Length: > 0 and <= 40 } && CleanName(Name) == Name && MapOf(Board) is not null
        && Items is { Count: > 0 and <= MaxItems } && Items.All(item => Fits(item, Board));

    public static bool Fits(PlanItem? item, string board) => item is { IsValid: true, Gone: false } && item.Kind != PlanItem.Pick && item.Board == board;

    public static string CleanName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > MaxName) clean = clean[..MaxName].Trim();
        return clean.Length == 0 ? "Play" : clean;
    }

    public static string? MapOf(string? board) => board?.Split('|') is [var map, PlanSide.Attack or PlanSide.Defense] ? PlanMaps.Names.FirstOrDefault(name => MapThumbnails.Key(name) == map) : null;
    public static string SideOf(string board) => board.EndsWith("|" + PlanSide.Defense, StringComparison.Ordinal) ? PlanSide.Defense : PlanSide.Attack;

    /// <summary>What is on the board now, without names, jobs or who drew what.</summary>
    public static PlanPlay? From(PlanBoard board, string key, string name)
    {
        var items = board.On(key).Where(item => item.Kind != PlanItem.Pick).Take(MaxItems)
            .Select((item, i) => item with { Id = "s" + i, Clock = 1, Author = "saved" }).ToList();
        var play = new PlanPlay { Id = Guid.NewGuid().ToString("N"), Name = CleanName(name), Board = key, Items = items };
        return play.IsValid ? play : null;
    }
}

/// <summary>Your saved plays, kept in one file on this PC. Without a path they only last until the app closes.</summary>
public sealed class PlanPlays
{
    readonly string? _path;
    readonly List<PlanPlay> _all = [];

    public PlanPlays(string? path = null)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        try
        {
            _all.AddRange((JsonSerializer.Deserialize<List<PlanPlay>>(File.ReadAllText(path)) ?? []).Where(play => play is { IsValid: true }));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the unreadable file, so the next save does not write over it.
            try { File.Copy(path, path + ".broken", overwrite: true); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { _path = null; }
        }
    }

    public IReadOnlyList<PlanPlay> On(string board) => _all.Where(play => play.Board == board).OrderBy(play => play.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Adds a play. A name that is taken gets a number, so nothing is replaced.</summary>
    public PlanPlay Add(PlanPlay play)
    {
        var name = play.Name;
        for (var n = 2; _all.Any(other => other.Board == play.Board && string.Equals(other.Name, name, StringComparison.CurrentCultureIgnoreCase)); n++)
        {
            var end = " " + n;
            name = play.Name[..Math.Min(play.Name.Length, PlanPlay.MaxName - end.Length)].TrimEnd() + end;
        }
        var added = play with { Name = name };
        _all.Add(added);
        try { Save(); }
        catch { _all.Remove(added); throw; }
        return added;
    }

    public void Remove(string id)
    {
        var at = _all.FindIndex(play => play.Id == id);
        if (at < 0) return;
        var gone = _all[at];
        _all.RemoveAt(at);
        try { Save(); }
        catch { _all.Insert(at, gone); throw; }
    }

    void Save()
    {
        if (_path is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path + ".new", JsonSerializer.Serialize(_all));
        File.Move(_path + ".new", _path, overwrite: true);
    }
}

/// <summary>A play someone suggested, while the team votes on it.</summary>
public sealed class PlanVote
{
    public required PlanPlay Play { get; init; }
    /// <summary>The connection that suggested it, or null when it was you.</summary>
    public string? From { get; init; }
    public required string FromName { get; init; }
    public required DateTime Started { get; init; }
    public bool? Mine { get; internal set; }
    public int Yes { get; internal set; }
    public int No { get; internal set; }
    public int Total { get; internal set; }
    internal int Expected { get; init; }
    internal int Arrived { get; set; }
    internal HashSet<string> Voters { get; init; } = [];
    internal Dictionary<string, bool> Votes { get; } = new(StringComparer.Ordinal);
    public bool Ready => From is null || Arrived >= Expected;
}