namespace SiegeSlim.Core;

public readonly record struct OcrLine(string Text, double X, double Y, double Width, double Height)
{
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;
}

public sealed class ScoreboardScan
{
    public IReadOnlyList<string> Names { get; init; } = [];
    public string Map { get; init; } = "";
    public string Mode { get; init; } = "";
    public string Playlist { get; init; } = "";
    public bool FreeForAll { get; init; }
    public bool LooksLikeScoreboard { get; init; } = true;
    public IReadOnlyList<string?> Ranks { get; init; } = [];
    public string Layout { get; init; } = "16:9";
    public string HeaderBadge =>
        string.IsNullOrWhiteSpace(Playlist) && string.IsNullOrWhiteSpace(Map) ? ""
        : string.IsNullOrWhiteSpace(Map) ? Playlist
        : string.IsNullOrWhiteSpace(Playlist) ? Map
        : Playlist + " · " + Map;
}

/// <summary>
/// Buckets scoreboard OCR lines into the 5+5 Siege rows and keeps map/mode header junk out of player names.
/// 16:9, 3:2, and 4:3 each have their own vertical bands. Username X stays 0.326..0.485.
/// </summary>
public static class ScoreboardLayout
{
    public const double HeaderTop = 0.145;
    public const double HeaderBottom = 0.265;
    public const double YourTop = 0.295;
    public const double YourBottom = 0.535;
    public const double EnemyTop = 0.555;
    public const double EnemyBottom = 0.795;
    public const double FooterTop = 0.805;
    public const double NameLeft = ScoreboardLayouts.NameLeft;
    public const double NameRight = ScoreboardLayouts.NameRight;
    public const double DetectTop = 0.14;
    public const double DetectBottom = 0.33;
    public const double FfaHeaderTop = 0.235;
    public const double FfaHeaderBottom = 0.325;
    public const double FfaTop = 0.348;
    public const double FfaBottom = 0.705;
    public const double FfaFooterTop = 0.715;
    public const double FfaNameLeft = 0.24;
    public const double FfaNameRight = 0.52;

    public static readonly double[] YourCenters = ScoreboardLayouts.SixteenNine.YourCenters;
    public static readonly double[] EnemyCenters = ScoreboardLayouts.SixteenNine.EnemyCenters;
    public static readonly double[] FfaCenters = [0.366, 0.400, 0.435, 0.472, 0.507, 0.541, 0.578, 0.611, 0.646, 0.684];

    public static ScoreboardScan Read(IReadOnlyList<OcrLine> lines) =>
        Read(lines, ScoreboardLayouts.DetectFromLines(lines));

    public static ScoreboardScan Read(IReadOnlyList<OcrLine> lines, ScoreboardPreset preset)
    {
        var detect = lines.Where(line => InBand(line.CenterY, DetectTop, DetectBottom) || InBand(line.CenterY, preset.HeaderTop, preset.HeaderBottom)).Select(line => line.Text).ToList();
        var freeForAll = IsFreeForAll(lines, detect);
        var header = freeForAll
            ? lines.Where(line => InBand(line.CenterY, FfaHeaderTop, FfaHeaderBottom)).Select(line => line.Text).Concat(detect).ToList()
            : lines.Where(line => InBand(line.CenterY, preset.HeaderTop, preset.HeaderBottom)).Select(line => line.Text).ToList();
        var (mode, map, playlist) = ParseHeader(header);
        if (freeForAll)
        {
            mode = string.IsNullOrWhiteSpace(mode) ? "Free For All" : mode;
            playlist = "Free For All";
        }
        var slots = new string[10];
        foreach (var line in lines)
        {
            var y = line.CenterY;
            if (freeForAll)
            {
                if (y < FfaTop || y > FfaBottom || y >= FfaFooterTop) continue;
                if (line.CenterX < FfaNameLeft || line.CenterX > FfaNameRight) continue;
            }
            else
            {
                if (y < preset.YourTop || y > preset.EnemyBottom || y >= preset.FooterTop) continue;
                if (line.CenterX < NameLeft || line.CenterX > NameRight) continue;
            }
            var name = ScoreboardText.PlayerName(line.Text);
            if (name is null) continue;
            var slot = freeForAll ? FfaSlotFor(y) : ScoreboardLayouts.SlotFor(preset, y);
            if (slot < 0) continue;
            if (string.IsNullOrWhiteSpace(slots[slot])) slots[slot] = name;
        }

        if (slots.All(string.IsNullOrWhiteSpace))
        {
            var fallback = ScoreboardText.ExtractNames(string.Join('\n', lines.Select(l => l.Text)));
            for (var i = 0; i < Math.Min(10, fallback.Count); i++)
                slots[i] = fallback[i];
        }

        var names = slots.Select(name => string.IsNullOrWhiteSpace(name) ? "?" : name).ToList();
        return new ScoreboardScan
        {
            Names = names,
            Map = map,
            Mode = mode,
            Playlist = playlist,
            FreeForAll = freeForAll,
            LooksLikeScoreboard = LooksLikeScoreboard(lines, names),
            Layout = preset.Name,
        };
    }

    public static bool LooksLikeScoreboard(IReadOnlyList<OcrLine> lines, IReadOnlyList<string>? names = null)
    {
        var blob = string.Join(' ', lines.Select(line => line.Text)).ToUpperInvariant();
        string[] keys = ["SCORE", "KILLS", "DEATHS", "ASSISTS", "PING", "ROUND", "YOUR TEAM", "ENEMY TEAM", "OPPONENTS", "MATCH", "MATCH ID", "CLICK", "OUTBACK", "HOSTAGE"];
        if (keys.Any(key => blob.Contains(key, StringComparison.Ordinal))) return true;
        foreach (var preset in ScoreboardLayouts.All)
        {
            var header = lines.Any(line => InBand(line.CenterY, preset.HeaderTop, preset.HeaderBottom));
            var footer = lines.Any(line => InBand(line.CenterY, preset.FooterTop, preset.FooterBottom)
                && (line.Text.Contains("MATCH", StringComparison.OrdinalIgnoreCase) || line.Text.Contains("CLICK", StringComparison.OrdinalIgnoreCase)));
            if (header && footer) return true;
            var rows = lines.Count(line =>
                line.CenterX >= NameLeft && line.CenterX <= NameRight
                && ScoreboardLayouts.SlotFor(preset, line.CenterY) >= 0
                && ScoreboardText.PlayerName(line.Text) is not null);
            if (rows >= 2) return true;
        }
        var named = names?.Count(name => name is not ("?" or "" or null)) ?? 0;
        return named >= 4;
    }

    public static ScoreboardScan ReadText(string? ocr)
    {
        var names = ScoreboardText.ExtractNames(ocr);
        var padded = names.Concat(Enumerable.Repeat("?", 10)).Take(10).ToList();
        var (mode, map, playlist) = ParseHeader((ocr ?? "").Split('\n'));
        var freeForAll = IsFreeForAllText(ocr);
        if (freeForAll)
        {
            playlist = "Free For All";
            if (string.IsNullOrWhiteSpace(mode)) mode = "Free For All";
        }
        var scan = new ScoreboardScan { Names = padded, Map = map, Mode = mode, Playlist = playlist, FreeForAll = freeForAll };
        return new ScoreboardScan
        {
            Names = padded,
            Map = map,
            Mode = mode,
            Playlist = playlist,
            FreeForAll = freeForAll,
            LooksLikeScoreboard = LooksLikeScoreboard([], padded) || padded.Count(name => name != "?") >= 4,
            Layout = "16:9",
        };
    }

    public static bool IsFreeForAll(IReadOnlyList<OcrLine> lines, IEnumerable<string>? header = null)
    {
        var blob = string.Join(' ', header ?? lines.Where(line => InBand(line.CenterY, DetectTop, DetectBottom)).Select(line => line.Text));
        if (IsFreeForAllText(blob)) return true;
        var labels = lines.Where(line => line.CenterX < 0.24).Select(line => line.Text);
        var text = string.Join(' ', labels).ToUpperInvariant();
        var placements = text.Contains("1ST") || text.Contains("2ND") || text.Contains("3RD") || text.Contains("4TH");
        var teams = text.Contains("YOUR TEAM") || text.Contains("ENEMY TEAM");
        return placements && !teams;
    }

    public static bool IsFreeForAllText(string? text)
    {
        var blob = (text ?? "").ToUpperInvariant();
        return blob.Contains("FREE FOR ALL") || blob.Contains("DEATHMATCH");
    }

    public static int FfaSlotFor(double y)
    {
        if (!InBand(y, FfaTop, FfaBottom)) return -1;
        return Nearest(y, FfaCenters);
    }

    public static int SlotFor(double y) => ScoreboardLayouts.SlotFor(ScoreboardLayouts.SixteenNine, y);

    public static int SlotFor(double y, ScoreboardPreset preset) => ScoreboardLayouts.SlotFor(preset, y);

    public static bool NeedsRowFallback(ScoreboardScan scan)
    {
        if (scan.FreeForAll) return false;
        var yours = scan.Names.Take(5).Count(KnownName);
        var enemy = scan.Names.Skip(5).Take(5).Count(KnownName);
        return yours < 5 || enemy < 5;
    }

    public static IReadOnlyList<int> MissingSlots(IReadOnlyList<string> names)
    {
        var missing = new List<int>();
        for (var i = 0; i < 10; i++)
        {
            if (i >= names.Count || !KnownName(names[i])) missing.Add(i);
        }
        return missing;
    }

    public static (double Left, double Top, double Right, double Bottom) RowBand(int slot) =>
        RowBand(slot, ScoreboardLayouts.SixteenNine);

    public static (double Left, double Top, double Right, double Bottom) RowBand(int slot, ScoreboardPreset preset) =>
        preset.RowBand(slot);

    public static ScoreboardScan WithSlot(ScoreboardScan scan, int slot, string? name)
    {
        if (slot is < 0 or > 9 || !KnownName(name)) return scan;
        var names = scan.Names.Concat(Enumerable.Repeat("?", 10)).Take(10).ToList();
        if (KnownName(names[slot])) return scan;
        names[slot] = name!.Trim();
        return new ScoreboardScan
        {
            Names = names,
            Map = scan.Map,
            Mode = scan.Mode,
            Playlist = scan.Playlist,
            FreeForAll = scan.FreeForAll,
            LooksLikeScoreboard = scan.LooksLikeScoreboard || names.Count(KnownName) >= 4,
            Ranks = scan.Ranks,
            Layout = scan.Layout,
        };
    }

    static bool KnownName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name is not ("?" or "—" or "-" or "–");

    public static (string Mode, string Map, string Playlist) ParseHeader(IEnumerable<string> lines)
    {
        var blob = string.Join(' ', lines).ToUpperInvariant();
        var mode = "";
        if (blob.Contains("SECURE")) mode = "Secure Area";
        else if (blob.Contains("HOSTAGE")) mode = "Hostage";
        else if (blob.Contains("BOMB")) mode = "Bomb";
        else if (blob.Contains("FREE FOR ALL")) mode = "Free For All";
        else if (blob.Contains("DEATHMATCH")) mode = "Deathmatch";

        var playlist = "";
        if (blob.Contains("RANKED") && !blob.Contains("UNRANKED")) playlist = "Ranked";
        else if (blob.Contains("UNRANKED") || blob.Contains("STANDARD")) playlist = "Unranked";
        else if (blob.Contains("QUICK") || blob.Contains("CASUAL")) playlist = "Quick Match";
        else if (blob.Contains("ARCADE") || blob.Contains("DEATHMATCH") || blob.Contains("FREE FOR ALL")) playlist = "Arcade";
        else if (!string.IsNullOrWhiteSpace(mode)) playlist = "Quick Match";

        var map = "";
        // Whole lines first, so "CLUB HOUSE" is not taken for House.
        foreach (var line in lines)
        {
            if (MapThumbnails.Key(line) is null) continue;
            map = PrettyMap(line);
            break;
        }
        if (string.IsNullOrWhiteSpace(map)) foreach (var token in blob.Split([' ', '\n', '\t', '|', '·', '-', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (MapThumbnails.Key(token) is not null)
            {
                map = PrettyMap(token);
                break;
            }
        }
        return (mode, map, playlist);
    }

    static bool InBand(double y, double top, double bottom) => y >= top && y <= bottom;

    static int Nearest(double y, double[] centers)
    {
        var best = 0;
        var dist = double.MaxValue;
        for (var i = 0; i < centers.Length; i++)
        {
            var next = Math.Abs(y - centers[i]);
            if (next >= dist) continue;
            dist = next;
            best = i;
        }
        return best;
    }

    static string PrettyMap(string raw)
    {
        var key = MapThumbnails.Key(raw);
        return key switch
        {
            "clubhouse" => "Clubhouse",
            "kafe" => "Kafe Dostoyevsky",
            "hereford" => "Hereford Base",
            "emerald" => "Emerald Plains",
            "nighthaven" => "Nighthaven Labs",
            "plane" => "Presidential Plane",
            "calypso" => "Calypso Casino",
            "closequarter" => "Close Quarter",
            "themepark" => "Theme Park",
            null => raw.Trim(),
            _ => char.ToUpperInvariant(key[0]) + key[1..],
        };
    }
}
