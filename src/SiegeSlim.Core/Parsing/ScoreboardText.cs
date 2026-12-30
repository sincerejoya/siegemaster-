namespace SiegeSlim.Core;

public static class ScoreboardText
{
    static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase)
    {
        "attack", "attacker", "attackers", "defense", "defence", "defender", "defenders",
        "atk", "def", "round", "rounds", "match", "point", "overtime", "preparation",
        "ranked", "unranked", "casual", "quick", "standard", "arcade", "deathmatch",
        "playlist", "scoreboard", "career", "operator", "operators", "kills", "deaths",
        "assists", "ping", "team", "blue", "orange", "your", "enemy", "enemies",
        "victory", "defeat", "draw", "mvp", "ace", "clutch", "plant", "defuse",
        "reinforcement", "drone", "menu", "settings", "report", "mute", "vote",
        "surrender", "friendly", "fire", "bomb", "secure", "hostage", "rank", "level",
        "area", "favela", "bank", "border", "chalet", "clubhouse", "coastline", "consulate",
        "oregon", "kanal", "kafe", "house", "plane", "skyscraper", "villa", "theme",
        "interact", "click", "matchid", "yourteam", "enemyteam",
        "free", "1st", "2nd", "3rd", "4th", "5th", "6th", "7th", "8th", "9th", "10th",
        "copper", "bronze", "silver", "gold", "platinum", "emerald", "diamond", "champion",
        "flex", "solo", "duo", "kd", "kpm", "hs", "wr", "rp", "pc", "psn", "xbox",
        "loaded", "loading", "ready", "score", "all", "opponents", "yourteam",
    };

    public static IReadOnlyList<string> ParsePasted(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var parts = text.Split([',', '\n', '\r', '\t', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Dedupe(parts.Select(Clean));
    }

    public static string? PlayerName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var cleaned = StripPlacement(StripGlyphs(raw));
        var tokens = cleaned.Split([' ', '\t', '|', '·'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Clean)
            .Where(IsName)
            .ToList();
        if (tokens.Count == 0) return null;
        return tokens.OrderByDescending(token => token.Length).First();
    }

    public static string StripPlacement(string text)
    {
        var tokens = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        while (tokens.Count > 0 && IsPlacement(tokens[0]))
            tokens.RemoveAt(0);
        return string.Join(' ', tokens);
    }

    static bool IsPlacement(string token)
    {
        var value = token.Trim().TrimEnd('.').ToLowerInvariant();
        return value is "1st" or "2nd" or "3rd" or "4th" or "5th" or "6th" or "7th" or "8th" or "9th" or "10th";
    }

    public static string StripGlyphs(string text)
    {
        var start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start]) && text[start] is not '.' and not '_' and not '-')
            start++;
        return text[start..].Trim();
    }

    public static IReadOnlyList<string> OcrVariants(string? name)
    {
        var source = (name ?? "").Trim();
        if (source.Length == 0) return [];
        var variants = new HashSet<string>(StringComparer.Ordinal) { source };
        void Flip(char from, char to)
        {
            foreach (var current in variants.ToList())
            {
                if (variants.Count >= 16) return;
                if (!current.Contains(from)) continue;
                variants.Add(current.Replace(from, to));
            }
        }
        Flip('0', 'O');
        Flip('O', '0');
        Flip('o', '0');
        Flip('1', 'I');
        Flip('1', 'l');
        Flip('I', '1');
        Flip('l', '1');
        Flip('i', '1');
        return variants.ToList();
    }

    public static IReadOnlyList<string> ExtractNames(string? ocr)
    {
        if (string.IsNullOrWhiteSpace(ocr)) return [];
        var alone = new List<string>();
        var extra = new List<string>();
        foreach (var rawLine in ocr.Split('\n'))
        {
            var line = StripGlyphs(rawLine.Trim());
            if (line.Length == 0) continue;
            var tokens = line.Split([' ', '\t', '|', '·'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Clean)
                .Where(IsName)
                .ToList();
            if (tokens.Count == 1) alone.Add(tokens[0]);
            else extra.AddRange(tokens);
        }
        return Dedupe(alone.Concat(extra)).Take(10).ToList();
    }

    /// <summary>
    /// Picks one stored or searched name for an OCR token.
    /// A tie between two different close names returns no match.
    /// </summary>
    public static bool TryMatch(string observed, IReadOnlyList<(string Name, string? ProfileId)> known, out string name, out string? profileId, out bool fuzzy)
    {
        name = observed;
        profileId = null;
        fuzzy = false;
        var bestDist = int.MaxValue;
        string? bestName = null;
        string? bestId = null;
        var contenders = 0;
        foreach (var (candidate, id) in known)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var dist = NameDistance(observed, candidate);
            var limit = MatchLimit(observed, candidate);
            if (dist < 0 || dist > limit) continue;
            if (bestName is not null && candidate.Equals(bestName, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(bestId) && !string.IsNullOrWhiteSpace(id)) bestId = id;
                continue;
            }
            if (dist < bestDist)
            {
                bestDist = dist;
                bestName = candidate;
                bestId = id;
                contenders = 1;
            }
            else if (dist == bestDist)
            {
                contenders++;
            }
        }
        if (bestName is null || (contenders > 1 && bestDist > 0)) return false;
        name = bestName;
        profileId = string.IsNullOrWhiteSpace(bestId) ? null : bestId;
        fuzzy = bestDist > 0;
        return true;
    }

    public static int NameDistance(string observed, string candidate)
    {
        var left = Normalize(observed);
        var right = Normalize(candidate);
        if (left.Length == 0 || right.Length == 0) return -1;
        if (left == right) return 0;
        return Levenshtein(left, right);
    }

    public static string Normalize(string name)
    {
        var buffer = new System.Text.StringBuilder(name.Length);
        foreach (var c in name.Trim().ToLowerInvariant())
        {
            var mapped = c switch
            {
                '0' => 'o',
                '1' or '|' or '!' => 'l',
                _ => c,
            };
            if (char.IsLetterOrDigit(mapped) || mapped is '.' or '_' or '-') buffer.Append(mapped);
        }
        return buffer.ToString();
    }

    static int MatchLimit(string observed, string candidate)
    {
        var length = Math.Max(Normalize(observed).Length, Normalize(candidate).Length);
        return length <= 5 ? 1 : 2;
    }

    static int Levenshtein(string left, string right)
    {
        var rows = left.Length + 1;
        var cols = right.Length + 1;
        var prev = new int[cols];
        var curr = new int[cols];
        for (var x = 0; x < cols; x++) prev[x] = x;
        for (var y = 1; y < rows; y++)
        {
            curr[0] = y;
            for (var x = 1; x < cols; x++)
            {
                var cost = left[y - 1] == right[x - 1] ? 0 : 1;
                curr[x] = Math.Min(Math.Min(curr[x - 1] + 1, prev[x] + 1), prev[x - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }
        return prev[cols - 1];
    }

    public static string Clean(string token)
    {
        token = token.Trim().Trim('"', '\'', '[', ']', '(', ')', '{', '}', ',', '.', ':', ';');
        while (token.Length > 0 && char.IsDigit(token[0]) && token.Contains('.'))
            return "";
        return token;
    }

    public static bool IsName(string name)
    {
        if (name.Length is < 3 or > 16) return false;
        if (Noise.Contains(name)) return false;
        if (name.All(char.IsDigit)) return false;
        if (double.TryParse(name, out _)) return false;
        var letters = 0;
        foreach (var c in name)
        {
            if (char.IsLetter(c)) letters++;
            else if (char.IsDigit(c) || c is '.' or '_' or '-') continue;
            else return false;
        }
        return letters >= 1;
    }

    /// <summary>Names that are safe to send in a namesOnPlatform batch. Placeholders such as ? are dropped.</summary>
    public static bool IsLookupName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var clean = name.Trim();
        if (clean is "?" or "—" or "-" or "–") return false;
        if (clean.Length < 3 || clean.Length > 20) return false;
        return IsName(clean);
    }

    public static List<string> CommonOcrSwaps(IEnumerable<string> names)
    {
        var swaps = new List<string>();
        foreach (var name in names)
        {
            // A speck can look like a final dot.
            if (name.EndsWith('.')) swaps.Add(name.TrimEnd('.'));
            foreach (var (one, other) in new[] { ('S', '5'), ('B', '8'), ('Z', '2') })
            {
                if (name.Contains(one)) swaps.Add(name.Replace(one, other));
                if (name.Contains(other)) swaps.Add(name.Replace(other, one));
            }
            if (name.Contains('0')) swaps.Add(name.Replace('0', 'O'));
            if (name.Contains('O')) swaps.Add(name.Replace('O', '0'));
            if (name.Contains('o')) swaps.Add(name.Replace('o', '0'));
            if (name.Contains('1'))
            {
                swaps.Add(name.Replace('1', 'I'));
                swaps.Add(name.Replace('1', 'l'));
            }
            if (name.Contains('I')) swaps.Add(name.Replace('I', '1'));
            if (name.Contains('l')) swaps.Add(name.Replace('l', '1'));
        }
        return LookupNames(swaps);
    }

    public static List<string> LookupNames(IEnumerable<string?> names)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in names)
        {
            if (!IsLookupName(raw)) continue;
            var clean = raw!.Trim();
            if (!seen.Add(clean)) continue;
            list.Add(clean);
        }
        return list;
    }

    static List<string> Dedupe(IEnumerable<string> names)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name)) continue;
            list.Add(name);
        }
        return list;
    }
}
