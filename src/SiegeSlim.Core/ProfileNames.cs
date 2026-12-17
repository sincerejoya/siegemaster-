using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SiegeSlim.Core;

/// <summary>
/// Maps a local Siege profile id to the Ubisoft username, using only this PC's files and a small cache.
/// File reads are capped and never write outside the cache.
/// </summary>
public static partial class ProfileNames
{
    const string CacheKey = "profile-names";
    const int MaxFileBytes = 2_000_000;
    const int MaxStatsFiles = 400;
    const int MaxLogFiles = 12;

    public static string LauncherRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ubisoft Game Launcher");

    public static string UnknownLabel(string profileId)
    {
        var text = profileId.Trim();
        var head = text.Length >= 4 ? text[..4] : text;
        var tail = text.Length >= 4 ? text[^4..] : "";
        return "Unknown profile (" + head + "…" + tail + ")";
    }

    public static string Display(string profileId, string? username) =>
        IsAccountName(username) ? username!.Trim() : UnknownLabel(profileId);

    public static bool IsAccountName(string? value)
    {
        if (!GameProfiles.TryUsername(value, out var name)) return false;
        return !name.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("Hidden", StringComparison.OrdinalIgnoreCase);
    }

    public static string? Canonical(string? value)
    {
        if (!Guid.TryParse(value, out var id)) return null;
        return id.ToString("D");
    }

    public static bool Add(IDictionary<string, string> into, string? profileId, string? username)
    {
        var id = Canonical(profileId);
        if (id is null || into.ContainsKey(id) || !IsAccountName(username)) return false;
        into[id] = username!.Trim();
        return true;
    }

    public static Dictionary<string, string> Load(LocalStore store)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var raw = store.Get(CacheKey);
        if (string.IsNullOrWhiteSpace(raw)) return map;
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(raw);
            if (parsed is null) return map;
            foreach (var pair in parsed) Add(map, pair.Key, pair.Value);
        }
        catch (JsonException) { /* ignore a damaged cache */ }
        return map;
    }

    public static void Save(LocalStore store, IReadOnlyDictionary<string, string> names)
    {
        var clean = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in names)
        {
            var id = Canonical(pair.Key);
            if (id is not null && IsAccountName(pair.Value)) clean[id] = pair.Value.Trim();
        }
        store.Set(CacheKey, JsonSerializer.Serialize(clean));
    }

    public static void CollectPlayers(IEnumerable<RosterPlayer> players, IDictionary<string, string> into)
    {
        foreach (var player in players) Add(into, player.ProfileId, player.Name);
    }

    public static void CollectStatsCcFolder(string? folder, IDictionary<string, string> into, IReadOnlyCollection<string>? wanted = null)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(folder, "*.json", SearchOption.TopDirectoryOnly); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }

        var seen = 0;
        foreach (var file in files)
        {
            if (seen++ >= MaxStatsFiles || WantedSatisfied(into, wanted)) return;
            try
            {
                var info = new FileInfo(file);
                if (info.Length == 0 || info.Length > MaxFileBytes) continue;
                CollectStatsCcJson(File.ReadAllText(file), into);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Text.Json.JsonException) { }
        }
    }

    public static void CollectStatsCcJson(string json, IDictionary<string, string> into)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        JsonObject root;
        try { root = JsonRead.ParseObj(json); }
        catch (FormatException) { return; }
        catch (System.Text.Json.JsonException) { return; }

        NoteObject(into, root["localProfile"] as JsonObject);
        if (root["players"] is JsonArray players)
        {
            foreach (var item in players)
                if (item is JsonObject player) NoteObject(into, player);
        }
        if (root["overlayProfiles"] is JsonObject overlay)
        {
            foreach (var pair in overlay)
            {
                if (pair.Value is JsonObject profile)
                    Add(into, pair.Key, JsonRead.Str(profile, "username") ?? JsonRead.Str(profile, "name") ?? JsonRead.Str(profile, "displayName"));
                else if (pair.Value is JsonValue value && value.TryGetValue<string>(out var name))
                    Add(into, pair.Key, name);
            }
        }
    }

    public static void CollectLauncher(string? root, IDictionary<string, string> into, IReadOnlyCollection<string>? wanted = null)
    {
        if (WantedSatisfied(into, wanted)) return;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;
        var fullRoot = Path.GetFullPath(root);
        ScanFile(Path.Combine(fullRoot, "users.dat"), fullRoot, into, loose: true);
        foreach (var name in new[] { "settings.yml", "settings.yaml", "settings.json", "users.json", "user.json" })
        {
            if (WantedSatisfied(into, wanted)) return;
            ScanFile(Path.Combine(fullRoot, name), fullRoot, into, loose: false);
        }
        var logs = Path.Combine(fullRoot, "logs");
        if (!Directory.Exists(logs)) return;
        IEnumerable<FileInfo> files;
        try
        {
            files = Directory.EnumerateFiles(logs)
                .Select(path => new FileInfo(path))
                .Where(file => file.Length > 0 && file.Length <= MaxFileBytes)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .Take(MaxLogFiles);
        }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        foreach (var file in files)
        {
            if (WantedSatisfied(into, wanted)) return;
            ScanFile(file.FullName, fullRoot, into, loose: false);
        }
    }

    public static void CollectText(string text, IDictionary<string, string> into, bool loose)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (Match match in KeyedPair().Matches(text))
            Add(into, match.Groups["id"].Value, match.Groups["name"].Value);
        foreach (Match match in KeyedPairReversed().Matches(text))
            Add(into, match.Groups["id"].Value, match.Groups["name"].Value);
        if (!loose) return;
        foreach (Match match in LoosePair().Matches(text))
            Add(into, match.Groups["id"].Value, match.Groups["name"].Value);
    }

    static void NoteObject(IDictionary<string, string> into, JsonObject? o)
    {
        if (o is null) return;
        var nested = o["profile"] as JsonObject;
        var id = Canonical(JsonRead.Str(o, "profileId"))
            ?? Canonical(JsonRead.Str(o, "profile_id"))
            ?? Canonical(JsonRead.Str(o, "userId"))
            ?? Canonical(JsonRead.Str(o, "id"))
            ?? Canonical(JsonRead.Str(nested, "profileId"))
            ?? Canonical(JsonRead.Str(nested, "id"));
        var name = JsonRead.Str(o, "username")
            ?? JsonRead.Str(o, "userName")
            ?? JsonRead.Str(o, "nameOnPlatform")
            ?? JsonRead.Str(o, "displayName")
            ?? JsonRead.Str(o, "name")
            ?? JsonRead.Str(nested, "username")
            ?? JsonRead.Str(nested, "nameOnPlatform")
            ?? JsonRead.Str(nested, "name");
        Add(into, id, name);
    }

    static void ScanFile(string path, string root, IDictionary<string, string> into, bool loose)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return;
            var info = new FileInfo(full);
            if (info.Length == 0 || info.Length > MaxFileBytes) return;
            var bytes = File.ReadAllBytes(full);
            CollectText(Decode(bytes), into, loose);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes);
        var sample = Math.Min(bytes.Length, 240);
        var zeros = 0;
        for (var i = 1; i < sample; i += 2)
            if (bytes[i] == 0) zeros++;
        if (sample > 16 && zeros > sample / 5)
            return Encoding.Unicode.GetString(bytes);
        return Encoding.UTF8.GetString(bytes);
    }

    static bool WantedSatisfied(IDictionary<string, string> into, IReadOnlyCollection<string>? wanted)
    {
        if (wanted is null || wanted.Count == 0) return false;
        foreach (var id in wanted)
        {
            var key = Canonical(id) ?? id;
            if (!into.ContainsKey(key)) return false;
        }
        return true;
    }

    [GeneratedRegex("""(?ix)(?:profileId|profile_id|userId|accountId)"?\s*[:=]\s*"?(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})"?.{0,80}?(?:nameOnPlatform|username|userName|displayName)"?\s*[:=]\s*"?(?<name>[A-Za-z0-9._-]{2,24})""")]
    private static partial Regex KeyedPair();

    [GeneratedRegex("""(?ix)(?:nameOnPlatform|username|userName|displayName)"?\s*[:=]\s*"?(?<name>[A-Za-z0-9._-]{2,24})"?.{0,80}?(?:profileId|profile_id|userId|accountId)"?\s*[:=]\s*"?(?<id>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})""")]
    private static partial Regex KeyedPairReversed();

    [GeneratedRegex(@"(?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})[^\w]{0,16}(?<name>[A-Za-z][A-Za-z0-9._-]{1,23})")]
    private static partial Regex LoosePair();
}
