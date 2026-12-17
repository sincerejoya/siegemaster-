using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SiegeSlim.Core;

public sealed class HistoryImportResult
{
    public int Files { get; init; }
    public int Imported { get; init; }
    public int Duplicates { get; init; }
    public int Skipped { get; init; }
    public int Accounts { get; init; }
    public string Folder { get; init; } = "";
    public bool FolderMissing { get; init; }

    public string Summary()
    {
        if (FolderMissing) return "That folder is not on this PC.";
        if (Files == 0) return "No match files were in that folder.";
        var accounts = Accounts == 1 ? "1 account" : Accounts + " accounts";
        return "Imported " + Imported + " matches for " + accounts
            + ". Skipped " + Skipped + " unreadable files. " + Duplicates + " duplicates."
            + " Nothing was uploaded.";
    }
}

/// <summary>
/// Reads stats.cc's local match files. The read stays on this PC: nothing in this type opens a network connection.
/// Accounts are keyed by profile id. An old username on the same id, such as SincereJoya and jumpmaster-, is one account.
/// </summary>
public static partial class StatsCcHistory
{
    public const string Source = "statscc";

    public static string BackupFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "stats.cc-matches-backup");

    public static string OriginalFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "stats.cc", "matches");

    /// <summary>The backup folder when it has files, otherwise the originals folder, otherwise the saved choice.</summary>
    public static string? FolderWithFiles(string? preferred)
    {
        foreach (var folder in new[] { preferred, BackupFolder(), OriginalFolder() })
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            if (CountFiles(folder) > 0) return folder;
        }
        return null;
    }

    public static int CountFiles(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return 0;
            var n = 0;
            foreach (var _ in Directory.EnumerateFiles(folder, "*.json", SearchOption.TopDirectoryOnly)) n++;
            return n;
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    public static HistoryImportResult ImportFolder(string folder, LocalStore store)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return new HistoryImportResult { FolderMissing = true, Folder = folder ?? "" };

        string[] files;
        try
        {
            files = Directory.GetFiles(folder, "*.json", SearchOption.TopDirectoryOnly);
        }
        catch (IOException)
        {
            return new HistoryImportResult { FolderMissing = true, Folder = folder };
        }
        catch (UnauthorizedAccessException)
        {
            return new HistoryImportResult { FolderMissing = true, Folder = folder };
        }

        var best = new Dictionary<string, StoredRoster>(StringComparer.OrdinalIgnoreCase);
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var skipped = 0;
        var dupes = 0;
        foreach (var file in files)
        {
            string json;
            try
            {
                var info = new FileInfo(file);
                if (info.Length == 0 || info.Length > 2_000_000) { skipped++; continue; }
                json = File.ReadAllText(file);
            }
            catch (IOException) { skipped++; continue; }
            catch (UnauthorizedAccessException) { skipped++; continue; }

            if (TryParse(json, Path.GetFileName(file)) is not { } parsed)
            {
                skipped++;
                continue;
            }
            var key = parsed.OwnerId + "\n" + parsed.Roster.MatchKey;
            if (best.TryGetValue(key, out var have))
            {
                dupes++;
                if (Richer(parsed.Roster, have)) best[key] = parsed.Roster;
            }
            else
            {
                best[key] = parsed.Roster;
                owners[key] = parsed.OwnerId;
            }
        }

        var pending = new List<(string, StoredRoster)>();
        foreach (var pair in best)
        {
            var owner = owners[pair.Key];
            if (store.RosterExists(owner, pair.Value.MatchKey)) { dupes++; continue; }
            pending.Add((owner, pair.Value));
        }
        var saved = store.SaveNewRosters(pending);
        return new HistoryImportResult
        {
            Files = files.Length,
            Imported = saved,
            Duplicates = dupes,
            Skipped = skipped,
            Accounts = owners.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Folder = folder,
        };
    }

    public static ParsedHistoryMatch? TryParse(string json, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        JsonObject root;
        try { root = JsonRead.ParseObj(json); }
        catch (FormatException) { return null; }
        catch (System.Text.Json.JsonException) { return null; }

        var local = JsonRead.Obj(Child(root, "localProfile"));
        var owner = ProfileId(JsonRead.Str(local, "id"))
            ?? ProfileId(JsonRead.Str(local, "profileId"))
            ?? ProfileId(JsonRead.Str(local, "profile_id"))
            ?? ProfileId(AsString(Child(root, "localProfileId")));
        if (owner is null) return null;

        var match = JsonRead.Obj(Child(root, "match"));
        var matchId = CleanId(JsonRead.Str(match, "id"))
            ?? CleanId(JsonRead.Str(match, "matchId"))
            ?? CleanId(JsonRead.Str(match, "match_id"))
            ?? MatchIdFromFile(fileName);
        if (matchId is null) return null;

        var players = ReadPlayers(Child(root, "players"), Child(root, "overlayProfiles"), owner);
        if (players.Count == 0 || !players.Any(p => ProfileId(p.ProfileId) is not null)) return null;

        var played = JsonRead.Time(match, "ended_at")
            ?? JsonRead.Time(match, "endedAt")
            ?? JsonRead.Time(match, "started_at")
            ?? JsonRead.Time(match, "startedAt")
            ?? TimeFromFile(fileName)
            ?? JsonRead.Time(root, "startedQueuingAt")
            ?? Time(Child(root, "startedQueuingAt"));

        var withIds = players.Count(p => ProfileId(p.ProfileId) is not null);
        return new ParsedHistoryMatch
        {
            OwnerId = owner,
            Roster = new StoredRoster
            {
                MatchKey = matchId,
                PlayedAt = played,
                Map = Label(match?["map"]),
                Playlist = Label(match?["playlist"]) ?? Label(match?["matchType"]) ?? Label(match?["mode"]) ?? "",
                Score = Score(match, players),
                Source = Source,
                Complete = withIds >= 8,
                Players = players,
            },
        };
    }

    public static bool LooksLikeProfileId(string? value) => ProfileId(value) is not null;

    static List<RosterPlayer> ReadPlayers(JsonNode? node, JsonNode? overlay, string owner)
    {
        var list = new List<RosterPlayer>();
        if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item is JsonObject o) Add(list, o, owner, overlay);
                else if (item is JsonValue v && v.TryGetValue<string>(out var id)) AddId(list, id, owner, overlay);
            }
        }
        else if (node is JsonObject map)
        {
            foreach (var pair in map)
            {
                if (pair.Value is JsonObject o) Add(list, o, owner, overlay, pair.Key);
                else if (pair.Value is JsonValue v && v.TryGetValue<string>(out var id)) AddId(list, id, owner, overlay);
            }
        }
        return list;
    }

    static void Add(List<RosterPlayer> list, JsonObject o, string owner, JsonNode? overlay, string? key = null)
    {
        var nested = JsonRead.Obj(o["profile"]);
        var id = ProfileId(JsonRead.Str(o, "profileId"))
            ?? ProfileId(JsonRead.Str(o, "profile_id"))
            ?? ProfileId(JsonRead.Str(nested, "id"))
            ?? ProfileId(JsonRead.Str(nested, "profileId"))
            ?? ProfileId(JsonRead.Str(o, "id"))
            ?? ProfileId(key);
        var name = FirstText(o, "username", "userName", "name", "displayName", "display_name")
            ?? (nested is null ? null : FirstText(nested, "username", "name"))
            ?? OverlayName(overlay, id);
        if (id is null && string.IsNullOrWhiteSpace(name)) return;
        list.Add(new RosterPlayer
        {
            ProfileId = id,
            Name = name?.Trim() ?? "",
            Self = id is not null && string.Equals(id, owner, StringComparison.OrdinalIgnoreCase),
            Team = TeamOf(o),
        });
    }

    static void AddId(List<RosterPlayer> list, string id, string owner, JsonNode? overlay)
    {
        var profile = ProfileId(id);
        if (profile is null) return;
        list.Add(new RosterPlayer
        {
            ProfileId = profile,
            Name = OverlayName(overlay, profile) ?? "",
            Self = string.Equals(profile, owner, StringComparison.OrdinalIgnoreCase),
        });
    }

    static string? OverlayName(JsonNode? overlay, string? id)
    {
        if (id is null || overlay is not JsonObject o) return null;
        foreach (var pair in o)
        {
            if (!string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase)) continue;
            if (pair.Value is JsonObject profile) return FirstText(profile, "username", "name", "displayName");
            if (pair.Value is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        }
        return null;
    }

    static int? TeamOf(JsonObject o)
    {
        foreach (var name in new[] { "team", "teamIndex", "team_index" })
        {
            var node = o[name];
            if (node is null) continue;
            if (node is JsonValue v)
            {
                if (v.TryGetValue<int>(out var i)) return i;
                if (v.TryGetValue<long>(out var l)) return (int)l;
                if (v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p))
                    return p;
            }
        }
        return null;
    }

    static string Score(JsonObject? match, List<RosterPlayer> players)
    {
        if (match is null) return "";
        var text = JsonRead.Str(match, "score");
        if (!string.IsNullOrWhiteSpace(text) && ScoreText(text) is { } written) return written;
        var scores = JsonRead.Arr(match, "scores") ?? JsonRead.Arr(match, "teamScores");
        if (scores is null || scores.Count < 2) return "";
        var left = NodeInt(scores[0]);
        var right = NodeInt(scores[1]);
        if (left is null || right is null) return "";
        var self = players.FirstOrDefault(p => p.Self);
        if (self?.Team == 1) return right + "-" + left;
        return left + "-" + right;
    }

    static string? ScoreText(string text)
    {
        var trimmed = text.Trim();
        var parts = trimmed.Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && parts.All(p => int.TryParse(p, out _))) return parts[0] + "-" + parts[1];
        return null;
    }

    static int? NodeInt(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<long>(out var l)) return (int)l;
        if (v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p))
            return p;
        return null;
    }

    static string Label(JsonNode? node)
    {
        var raw = node switch
        {
            null => null,
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            JsonObject o => Text(o, "slug") ?? Text(o, "id") ?? Text(o, "name")
                ?? NestedName(o["name"]) ?? NestedName(o["value"]),
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(raw)) return "";
        return raw.Contains(' ') ? raw.Trim() : RankStyle.Humanize(raw);
    }

    static JsonNode? Child(JsonObject o, string name)
    {
        if (o[name] is { } direct) return direct;
        foreach (var pair in o)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                return pair.Value;
        }
        return null;
    }

    static DateTimeOffset? Time(JsonNode? node)
    {
        if (node is not JsonValue v || !v.TryGetValue<string>(out var s)) return null;
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            ? t
            : null;
    }

    static string? AsString(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static string? Text(JsonObject o, string name) =>
        o[name] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;

    static string? NestedName(JsonNode? node)
    {
        if (node is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        if (node is JsonObject o) return JsonRead.Str(o, "value") ?? JsonRead.Str(o, "name");
        return null;
    }

    static string? FirstText(JsonObject o, params string[] names)
    {
        foreach (var name in names)
        {
            var text = JsonRead.Str(o, name);
            if (!string.IsNullOrWhiteSpace(text)) return text;
        }
        return null;
    }

    static string? ProfileId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        if (s.Length is < 32 or > 40) return null;
        foreach (var c in s)
        {
            if (c is not ('-' or (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F')))
                return null;
        }
        return s;
    }

    static string? CleanId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        if (s.Length is 0 or > 80) return null;
        if (s.Any(c => char.IsWhiteSpace(c) || c is '/' or '\\' or ':' )) return null;
        return s;
    }

    static string? MatchIdFromFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var name = Path.GetFileNameWithoutExtension(fileName);
        var split = name.Split("__", 2, StringSplitOptions.None);
        if (split.Length != 2) return null;
        return CleanId(split[1]);
    }

    static DateTimeOffset? TimeFromFile(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var name = Path.GetFileNameWithoutExtension(fileName);
        var stamp = name.Split("__", 2, StringSplitOptions.None)[0];
        var restored = FileStamp().Replace(stamp, "T$1:$2:");
        return DateTimeOffset.TryParse(restored, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            ? t
            : null;
    }

    static bool Richer(StoredRoster candidate, StoredRoster current)
    {
        var next = candidate.Players.Count(p => !string.IsNullOrWhiteSpace(p.ProfileId));
        var prev = current.Players.Count(p => !string.IsNullOrWhiteSpace(p.ProfileId));
        if (next != prev) return next > prev;
        return (candidate.PlayedAt ?? DateTimeOffset.MinValue) >= (current.PlayedAt ?? DateTimeOffset.MinValue);
    }

    [GeneratedRegex(@"T(\d{2})--(\d{2})--")]
    private static partial Regex FileStamp();
}

public sealed class ParsedHistoryMatch
{
    public required string OwnerId { get; init; }
    public required StoredRoster Roster { get; init; }
}
