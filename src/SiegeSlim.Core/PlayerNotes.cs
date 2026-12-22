using System.Text.Json;

namespace SiegeSlim.Core;

public sealed class SeenName
{
    public string Name { get; set; } = "";
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public bool FromMatch { get; set; }
}

public sealed class PlayerNote
{
    public string ProfileId { get; set; } = "";
    public string Username { get; set; } = "";
    public List<SeenName> Names { get; set; } = [];
    public List<string> Reactions { get; set; } = [];
    public string? Custom { get; set; }
}

public sealed class NameChange
{
    public bool Changed { get; init; }
    public string Badge { get; init; } = "";
    public string Tip { get; init; } = "";
}

/// <summary>Local names and emoji reactions, keyed by profile id with a username fallback.</summary>
public sealed class PlayerNotesStore
{
    readonly string _path;
    readonly object _gate = new();
    readonly Dictionary<string, PlayerNote> _byId = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, PlayerNote> _byName = new(StringComparer.OrdinalIgnoreCase);

    public static readonly (string Id, string Label)[] Presets =
    [
        ("toxic", "🤬 Toxic"),
        ("annoying", "🤡 Annoying"),
        ("sucks", "💩 Sucks ass"),
        ("good", "🐐 Good tm8"),
        ("cracked", "🎯 Cracked"),
        ("sus", "🤖 Sus"),
        ("baiter", "😴 Baiter"),
        ("earrape", "🔊 Ear-rape"),
    ];

    public PlayerNotesStore(string path)
    {
        _path = path;
        Load();
    }

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiegeMaster", "player-notes.json");

    public void Record(string? profileId, string? username, DateTimeOffset? at = null) =>
        Remember(profileId, username, at, fromMatch: false);

    public void RecordMatch(string? profileId, string? username, DateTimeOffset? at = null) =>
        Remember(profileId, username, at, fromMatch: true);

    void Remember(string? profileId, string? username, DateTimeOffset? at, bool fromMatch)
    {
        var name = (username ?? "").Trim();
        if (name.Length == 0 || name is "?" or "—") return;
        var when = at ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            var note = Find(profileId, name) ?? new PlayerNote();
            if (!string.IsNullOrWhiteSpace(profileId)) note.ProfileId = profileId.Trim();
            note.Username = name;
            var seen = note.Names.FirstOrDefault(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (seen is null)
                note.Names.Add(new SeenName { Name = name, FirstSeen = when, LastSeen = when, FromMatch = fromMatch });
            else
            {
                seen.LastSeen = when;
                if (fromMatch) seen.FromMatch = true;
            }
            Index(note);
            Save();
        }
    }

    public NameChange Change(string? profileId, string? username)
    {
        lock (_gate)
        {
            var note = Find(profileId, username);
            var matchNames = note?.Names.Where(n => n.FromMatch).ToList() ?? [];
            if (note is null || matchNames.Count == 0) return new NameChange();
            var current = (username ?? note.Username).Trim();
            var previous = matchNames
                .Where(n => !n.Name.Equals(current, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(n => n.LastSeen)
                .FirstOrDefault();
            if (previous is null) return new NameChange();
            return new NameChange
            {
                Changed = true,
                Badge = "Changed name · aka " + previous.Name,
                Tip = "Played as " + previous.Name + " · Last played " + previous.LastSeen.ToLocalTime().ToString("MMM d, yyyy"),
            };
        }
    }

    public IReadOnlyList<string> Reactions(string? profileId, string? username)
    {
        lock (_gate)
        {
            var note = Find(profileId, username);
            if (note is null) return [];
            var list = note.Reactions.ToList();
            if (!string.IsNullOrWhiteSpace(note.Custom)) list.Add(note.Custom!);
            return list;
        }
    }

    public string Chips(string? profileId, string? username)
    {
        var labels = Reactions(profileId, username).Select(Label).Where(s => s.Length > 0);
        return string.Join(" ", labels);
    }

    public string Tip(string? profileId, string? username) =>
        string.Join(", ", Reactions(profileId, username).Select(FullLabel));

    public static string FullLabel(string id)
    {
        var preset = Presets.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        return preset.Id is null ? id : preset.Label;
    }

    public static string TipLabel(string id)
    {
        var preset = Presets.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (preset.Id is null) return id;
        var space = preset.Label.IndexOf(' ');
        return space < 0 ? preset.Label : preset.Label[(space + 1)..];
    }

    public void Toggle(string? profileId, string? username, string reaction)
    {
        if (string.IsNullOrWhiteSpace(reaction)) return;
        lock (_gate)
        {
            var note = Touch(profileId, username);
            if (note.Reactions.Contains(reaction, StringComparer.OrdinalIgnoreCase))
                note.Reactions.RemoveAll(r => r.Equals(reaction, StringComparison.OrdinalIgnoreCase));
            else
                note.Reactions.Add(reaction);
            Save();
        }
    }

    public bool Has(string? profileId, string? username, string reaction) =>
        Reactions(profileId, username).Contains(reaction, StringComparer.OrdinalIgnoreCase);

    public void Clear(string? profileId, string? username)
    {
        lock (_gate)
        {
            var note = Find(profileId, username);
            if (note is null) return;
            note.Reactions.Clear();
            note.Custom = null;
            Save();
        }
    }

    public void SetCustom(string? profileId, string? username, string? custom)
    {
        lock (_gate)
        {
            var note = Touch(profileId, username);
            note.Custom = string.IsNullOrWhiteSpace(custom) ? null : custom.Trim();
            Save();
        }
    }

    public static string Label(string id)
    {
        var preset = Presets.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (preset.Id is not null) return preset.Label.Split(' ')[0];
        return id;
    }

    PlayerNote Touch(string? profileId, string? username)
    {
        var name = (username ?? "").Trim();
        var note = Find(profileId, name) ?? new PlayerNote { Username = name, ProfileId = profileId?.Trim() ?? "" };
        if (!string.IsNullOrWhiteSpace(profileId)) note.ProfileId = profileId.Trim();
        if (name.Length > 0) note.Username = name;
        Index(note);
        return note;
    }

    PlayerNote? Find(string? profileId, string? username)
    {
        if (!string.IsNullOrWhiteSpace(profileId) && _byId.TryGetValue(profileId.Trim(), out var byId)) return byId;
        if (!string.IsNullOrWhiteSpace(username) && _byName.TryGetValue(username.Trim(), out var byName)) return byName;
        return null;
    }

    void Index(PlayerNote note)
    {
        if (!string.IsNullOrWhiteSpace(note.ProfileId)) _byId[note.ProfileId] = note;
        if (!string.IsNullOrWhiteSpace(note.Username)) _byName[note.Username] = note;
        foreach (var seen in note.Names)
            _byName[seen.Name] = note;
    }

    void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            var notes = JsonSerializer.Deserialize<List<PlayerNote>>(File.ReadAllText(_path)) ?? [];
            foreach (var note in notes) Index(note);
        }
        catch (Exception ex) when (ex is IOException or JsonException) { /* start empty if the file is unreadable */ }
    }

    void Save()
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        var notes = _byId.Values.Concat(_byName.Values).Distinct().ToList();
        File.WriteAllText(_path, JsonSerializer.Serialize(notes));
    }
}
