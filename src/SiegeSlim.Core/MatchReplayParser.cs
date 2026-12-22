using System.Text;
using ZstdSharp;

namespace SiegeSlim.Core;

public sealed class ReplayPlayer
{
    public string Username { get; init; } = "";
    public string? ProfileId { get; init; }
    public int TeamIndex { get; init; }
    public string Operator { get; init; } = "";
    public string Kills { get; init; } = "";
    public string Deaths { get; init; } = "";
    public string Assists { get; init; } = "";
    public string Score { get; init; } = "";
}

public sealed class ReplayLobby
{
    public string MatchId { get; init; } = "";
    public string Map { get; init; } = "";
    public string Playlist { get; init; } = "";
    public int TeamScore0 { get; init; }
    public int TeamScore1 { get; init; }
    public int RecordingTeam { get; init; }
    public List<ReplayPlayer> Players { get; init; } = [];
}

/// <summary>
/// Reads the local MatchReplay .rec header Siege writes after each round.
/// This only opens files already on disk. It does not touch the game process.
/// </summary>
public static class MatchReplayParser
{
    static readonly byte[] ZstdMagic = [0x28, 0xB5, 0x2F, 0xFD];
    static readonly byte[] DissectMagic = "dissect"u8.ToArray();
    static readonly byte[] StringSep = [0, 0, 0, 0, 0, 0, 0];

    public static ReplayLobby? TryRead(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            return TryParse(bytes);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (InvalidDataException) { return null; }
    }

    public static ReplayLobby? TryParse(byte[] file)
    {
        if (file.Length < 16) return null;
        if (StartsWith(file, DissectMagic))
            return ReadClassic(file) ?? ReadMetadata(file);
        if (StartsWith(file, ZstdMagic))
        {
            var raw = Decompress(file);
            return raw is null ? null : ReadClassic(raw) ?? ReadMetadata(raw) ?? ScanPlayers(raw);
        }
        var body = DecompressChunked(file);
        return ReadClassic(file) ?? ReadMetadata(file) ?? (body is null ? null : ScanPlayers(body));
    }

    static ReplayLobby? ReadClassic(byte[] data)
    {
        var offset = 0;
        if (!StartsWith(data, DissectMagic)) return null;
        offset = 7;
        var zeros = 0;
        var runs = 0;
        while (offset < data.Length && runs < 2)
        {
            if (data[offset] == 0)
            {
                zeros++;
                if (zeros == 7) { zeros = 0; runs++; }
            }
            else zeros = 0;
            offset++;
        }
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var players = new List<ReplayPlayer>();
        string? name = null;
        string? profile = null;
        var team = 0;
        var op = "";
        var inPlayer = false;
        while (offset < data.Length)
        {
            if (!TryString(data, ref offset, out var key) || !TryString(data, ref offset, out var value))
                break;
            if (key.Equals("playerid", StringComparison.OrdinalIgnoreCase))
            {
                if (inPlayer && !string.IsNullOrWhiteSpace(name))
                    players.Add(new ReplayPlayer { Username = name!, ProfileId = profile, TeamIndex = team, Operator = op });
                inPlayer = true;
                name = null;
                profile = null;
                team = 0;
                op = "";
            }
            if (!inPlayer) props[key] = value;
            else
            {
                switch (key.ToLowerInvariant())
                {
                    case "playername": name = value; break;
                    case "profileid": profile = value; break;
                    case "team": int.TryParse(value, out team); break;
                    case "rolename": op = value; break;
                }
            }
            if (props.ContainsKey("teamscore1") && players.Count >= 10) break;
        }
        if (inPlayer && !string.IsNullOrWhiteSpace(name))
            players.Add(new ReplayPlayer { Username = name!, ProfileId = profile, TeamIndex = team, Operator = op });
        if (players.Count == 0) return null;
        return Finish(props, players);
    }

    static ReplayLobby? ReadMetadata(byte[] data)
    {
        var text = Encoding.UTF8.GetString(data);
        if (!text.Contains("playername", StringComparison.OrdinalIgnoreCase)) return null;
        return ScanPlayers(data);
    }

    static ReplayLobby? ScanPlayers(byte[] data)
    {
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var players = new List<ReplayPlayer>();
        var offset = 0;
        string? pendingName = null;
        string? pendingProfile = null;
        var team = 0;
        while (offset < data.Length - 8)
        {
            if (!TryString(data, ref offset, out var key))
            {
                offset++;
                continue;
            }
            if (!TryString(data, ref offset, out var value)) break;
            if (key.Equals("playername", StringComparison.OrdinalIgnoreCase) && ScoreboardText.IsName(value))
            {
                if (pendingName is not null)
                    players.Add(new ReplayPlayer { Username = pendingName, ProfileId = pendingProfile, TeamIndex = team });
                pendingName = value;
                pendingProfile = null;
            }
            else if (key.Equals("profileid", StringComparison.OrdinalIgnoreCase)) pendingProfile = value;
            else if (key.Equals("team", StringComparison.OrdinalIgnoreCase)) int.TryParse(value, out team);
            else props[key] = value;
        }
        if (pendingName is not null)
            players.Add(new ReplayPlayer { Username = pendingName, ProfileId = pendingProfile, TeamIndex = team });
        return players.Count == 0 ? null : Finish(props, players);
    }

    static ReplayLobby Finish(Dictionary<string, string> props, List<ReplayPlayer> players)
    {
        props.TryGetValue("recordingplayerid", out var recording);
        var recordingTeam = 0;
        if (ulong.TryParse(recording, out var recordingId))
        {
            // team is stored per player; recording team is resolved by caller if needed
        }
        int.TryParse(props.GetValueOrDefault("teamscore0"), out var score0);
        int.TryParse(props.GetValueOrDefault("teamscore1"), out var score1);
        long.TryParse(props.GetValueOrDefault("worldid"), out var world);
        int.TryParse(props.GetValueOrDefault("matchtype"), out var matchType);
        return new ReplayLobby
        {
            MatchId = props.GetValueOrDefault("id") ?? "",
            Map = MapName(world),
            Playlist = PlaylistName(matchType),
            TeamScore0 = score0,
            TeamScore1 = score1,
            RecordingTeam = recordingTeam,
            Players = players.Where(p => ScoreboardText.IsName(p.Username)).Take(10).ToList(),
        };
    }

    static bool TryString(byte[] data, ref int offset, out string value)
    {
        value = "";
        if (offset >= data.Length) return false;
        var len = data[offset];
        if (len == 0 || offset + 8 + len > data.Length) return false;
        for (var i = 0; i < 7; i++)
            if (data[offset + 1 + i] != 0) return false;
        value = Encoding.UTF8.GetString(data, offset + 8, len);
        offset += 8 + len;
        return true;
    }

    static byte[]? Decompress(byte[] file)
    {
        try
        {
            using var decompressor = new Decompressor();
            return decompressor.Unwrap(file).ToArray();
        }
        catch (Exception) { return null; }
    }

    static byte[]? DecompressChunked(byte[] file)
    {
        try
        {
            using var output = new MemoryStream();
            var i = 0;
            while (i <= file.Length - 4)
            {
                if (file[i] == ZstdMagic[0] && file[i + 1] == ZstdMagic[1] && file[i + 2] == ZstdMagic[2] && file[i + 3] == ZstdMagic[3])
                {
                    using var input = new MemoryStream(file, i, file.Length - i, writable: false);
                    using var stream = new DecompressionStream(input);
                    stream.CopyTo(output);
                    i += Math.Max(4, (int)input.Position);
                    continue;
                }
                i++;
            }
            return output.Length == 0 ? null : output.ToArray();
        }
        catch (Exception) { return null; }
    }

    static bool StartsWith(byte[] data, byte[] prefix)
    {
        if (data.Length < prefix.Length) return false;
        for (var i = 0; i < prefix.Length; i++)
            if (data[i] != prefix[i]) return false;
        return true;
    }

    static string PlaylistName(int matchType) => matchType switch
    {
        1 => "Quick Match",
        2 => "Ranked",
        3 or 4 => "Custom Game",
        8 => "Standard",
        9 => "Unranked",
        _ => "",
    };

    static string MapName(long worldId) => worldId switch
    {
        837214085 => "Clubhouse",
        1378191338 => "Kafe Dostoyevsky",
        1460220617 => "Kanal",
        1767965020 => "Yacht",
        2609218856 => "Plane",
        42090092951 => "Coastline",
        53627213396 => "Tower",
        88107330328 => "Villa",
        126196841359 => "Fortress",
        127951053400 => "Hereford",
        199824623654 => "Theme Park",
        231702797556 => "Oregon",
        237873412352 => "House",
        259816839773 => "Chalet",
        276279025182 => "Skyscraper",
        305979357167 => "Border",
        329867321446 => "Favela",
        355496559878 => "Bank",
        362605108559 => "Outback",
        365284490964 => "Emerald Plains",
        378595635123 => "Nighthaven Labs",
        379218689149 => "Consulate",
        388073319671 => "Lair",
        _ => "",
    };
}
