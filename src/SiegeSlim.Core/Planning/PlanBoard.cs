namespace SiegeSlim.Core;

/// <summary>
/// One thing on a plan. Positions are 0..1 across the floor picture, so they land on the same spot whatever
/// the window size. The newest edit wins, by <see cref="Clock"/> and then <see cref="Author"/>.
/// </summary>
public sealed record PlanItem
{
    public const string Operator = "op";
    public const string Arrow = "arrow";
    public const string Pen = "pen";
    public const string Label = "text";
    public const string Mark = "mark";
    public const string Pick = "pick";

    public string Id { get; init; } = "";
    public string Board { get; init; } = "";
    public string Kind { get; init; } = "";
    public int Floor { get; init; }
    public double[] Points { get; init; } = [];
    public string Text { get; init; } = "";
    /// <summary>Whose pick this is, for a pick. The scoreboard slot colour, for everything else.</summary>
    public string Who { get; init; } = "";
    public bool Gone { get; init; }
    public long Clock { get; init; }
    public string Author { get; init; } = "";

    public bool IsNewerThan(PlanItem other) =>
        Clock != other.Clock ? Clock > other.Clock : string.CompareOrdinal(Author, other.Author) > 0;

    /// <summary>Items also arrive from other people's apps, so nothing oversized or unknown gets in.</summary>
    public bool IsValid =>
        Id.Length is > 0 and <= 80 && Board.Length is > 0 and <= 40 && Author.Length is > 0 and <= 40
        && Kind is Operator or Arrow or Pen or Label or Mark or Pick
        && Text is { Length: <= 120 } && Who is { Length: <= 40 } && Floor is >= 0 and < 8 && Clock is > 0 and < long.MaxValue / 2
        && Points is { Length: <= 400 } && Points.Length % 2 == 0
        && Points.All(p => double.IsFinite(p) && p is >= -0.05 and <= 1.05)
        && (Gone || Points.Length >= Kind switch { Pick => 0, Arrow or Pen => 4, _ => 2 });
}

/// <summary>Every plan of this match. Merging two copies gives the same result in any order.</summary>
public sealed class PlanBoard(string author)
{
    public const int MaxItems = 600;
    readonly Dictionary<string, PlanItem> _items = new(StringComparer.Ordinal);
    readonly List<PlanItem> _undo = [];
    long _clock;
    int _next;

    public string Author { get; } = author;
    public IReadOnlyCollection<PlanItem> All => _items.Values;

    public static string Key(string? map, string side) => (MapThumbnails.Key(map) ?? "any") + "|" + side;

    public IEnumerable<PlanItem> On(string board, int? floor = null) =>
        _items.Values.Where(item => !item.Gone && item.Board == board && (floor is null || item.Kind == PlanItem.Pick || item.Floor == floor))
            .OrderBy(item => item.Clock).ThenBy(item => item.Author, StringComparer.Ordinal);

    public string NewId() => Author + "-" + ++_next;

    /// <summary>Your own edit. Returns the stamped item to send, or null when it is not allowed.</summary>
    public PlanItem? Put(PlanItem item, bool undoable = true)
    {
        var stamped = item with { Clock = _clock + 1, Author = Author };
        if (!stamped.IsValid || (!_items.ContainsKey(item.Id) && _items.Count >= MaxItems)) return null;
        if (undoable) _undo.Add(_items.TryGetValue(item.Id, out var before) ? before : stamped with { Gone = true });
        _clock++;
        _items[stamped.Id] = stamped;
        return stamped;
    }

    public PlanItem? Remove(string id) =>
        _items.TryGetValue(id, out var item) && !item.Gone ? Put(item with { Gone = true }) : null;

    public bool CanUndo => _undo.Count > 0;

    /// <summary>Takes back your own last edit. Nobody else's work is touched.</summary>
    public PlanItem? Undo()
    {
        while (_undo.Count > 0)
        {
            var before = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            if (_items.TryGetValue(before.Id, out var now) && now.Author != Author) continue;
            return Put(before, undoable: false);
        }
        return null;
    }

    public bool Merge(PlanItem item)
    {
        if (!item.IsValid) return false;
        if (_items.TryGetValue(item.Id, out var mine))
        {
            if (!item.IsNewerThan(mine)) return false;
        }
        else if (_items.Count >= MaxItems) return false;
        _items[item.Id] = item;
        _clock = Math.Max(_clock, item.Clock);
        return true;
    }

    public void Clear()
    {
        _items.Clear();
        _undo.Clear();
    }
}
