using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SiegeSlim.Core;

public sealed class LocalStore : IDisposable
{
    readonly SqliteConnection _db;
    readonly object _gate = new();

    public LocalStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _db = new SqliteConnection("Data Source=" + path);
        _db.Open();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS snapshots (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              profile_id TEXT NOT NULL,
              at TEXT NOT NULL,
              rank_slug TEXT,
              rank_points INTEGER,
              kd REAL,
              wr REAL,
              level INTEGER
            );
            CREATE TABLE IF NOT EXISTS settings (
              key TEXT PRIMARY KEY,
              value TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_snap ON snapshots(profile_id, at);
            CREATE TABLE IF NOT EXISTS rank_samples (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              profile_id TEXT NOT NULL,
              at TEXT NOT NULL,
              rp INTEGER,
              wins INTEGER NOT NULL,
              losses INTEGER NOT NULL,
              matches INTEGER NOT NULL,
              latest_match_id TEXT,
              recent_ids TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS rosters (
              profile_id TEXT NOT NULL,
              match_key TEXT NOT NULL,
              played_at TEXT,
              map TEXT,
              playlist TEXT,
              score TEXT,
              source TEXT,
              complete INTEGER NOT NULL,
              players TEXT NOT NULL,
              PRIMARY KEY (profile_id, match_key)
            );
            CREATE TABLE IF NOT EXISTS rollbacks (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              profile_id TEXT NOT NULL,
              at TEXT NOT NULL,
              certainty TEXT NOT NULL,
              headline TEXT NOT NULL,
              detail TEXT NOT NULL,
              player_id TEXT,
              player_name TEXT,
              match_label TEXT
            );
            CREATE TABLE IF NOT EXISTS opponent_flags (
              profile_id TEXT NOT NULL,
              opponent_id TEXT NOT NULL,
              PRIMARY KEY (profile_id, opponent_id)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SiegeSlim");

    public static string DefaultDbPath() => Path.Combine(DefaultDirectory(), "siege.db");

    public void Remember(string profileId, PlayerHeader header)
    {
        using var _held = new StoreLock(_gate);
        var last = History(profileId).LastOrDefault();
        if (last is not null && DateTimeOffset.UtcNow - last.At < TimeSpan.FromMinutes(30)) return;
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO snapshots(profile_id, at, rank_slug, rank_points, kd, wr, level)
            VALUES ($id, $at, $rank, $rp, $kd, $wr, $level)
            """;
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$rank", (object?)header.Flex?.Slug ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$rp", (object?)header.Flex?.Rp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$kd", (object?)header.Ranked?.Kd ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$wr", (object?)header.Ranked?.Wr ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$level", header.Level);
        cmd.ExecuteNonQuery();
    }

    public List<ProgressPoint> History(string profileId)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT at, rank_slug, rank_points, kd, wr, level FROM snapshots WHERE profile_id = $id ORDER BY at";
        cmd.Parameters.AddWithValue("$id", profileId);
        var list = new List<ProgressPoint>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ProgressPoint
            {
                At = DateTimeOffset.Parse(reader.GetString(0)),
                RankSlug = reader.IsDBNull(1) ? null : reader.GetString(1),
                RankPoints = reader.IsDBNull(2) ? null : reader.GetInt32(2),
                Kd = reader.IsDBNull(3) ? null : reader.GetDouble(3),
                Wr = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                Level = reader.IsDBNull(5) ? null : reader.GetInt32(5),
            });
        }
        return list;
    }

    public string? Get(string key)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void Set(string key, string? value)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        if (value is null)
        {
            cmd.CommandText = "DELETE FROM settings WHERE key = $k";
            cmd.Parameters.AddWithValue("$k", key);
        }
        else
        {
            cmd.CommandText = "INSERT INTO settings(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = $v";
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
        }
        cmd.ExecuteNonQuery();
    }

    public void SaveSample(string profileId, RankSample sample)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO rank_samples(profile_id, at, rp, wins, losses, matches, latest_match_id, recent_ids)
            VALUES ($id, $at, $rp, $wins, $losses, $matches, $latest, $ids)
            """;
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$at", sample.At.ToString("O"));
        cmd.Parameters.AddWithValue("$rp", (object?)sample.Rp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$wins", sample.Wins);
        cmd.Parameters.AddWithValue("$losses", sample.Losses);
        cmd.Parameters.AddWithValue("$matches", sample.Matches);
        cmd.Parameters.AddWithValue("$latest", (object?)sample.LatestMatchId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$ids", string.Join('\n', sample.RecentMatchIds));
        cmd.ExecuteNonQuery();
    }

    public RankSample? LatestSample(string profileId)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT at, rp, wins, losses, matches, latest_match_id, recent_ids
            FROM rank_samples WHERE profile_id = $id ORDER BY id DESC LIMIT 1
            """;
        cmd.Parameters.AddWithValue("$id", profileId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return new RankSample
        {
            At = DateTimeOffset.Parse(reader.GetString(0)),
            Rp = reader.IsDBNull(1) ? null : reader.GetInt32(1),
            Wins = reader.GetInt32(2),
            Losses = reader.GetInt32(3),
            Matches = reader.GetInt32(4),
            LatestMatchId = reader.IsDBNull(5) ? null : reader.GetString(5),
            RecentMatchIds = reader.GetString(6).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList(),
        };
    }

    public bool RosterExists(string profileId, string matchKey)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM rosters WHERE profile_id = $id AND match_key = $key";
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$key", matchKey);
        return cmd.ExecuteScalar() is not null;
    }

    /// <summary>Inserts rosters that are not already stored. Existing match ids are left as they are.</summary>
    public int SaveNewRosters(IReadOnlyList<(string ProfileId, StoredRoster Roster)> rows)
    {
        using var _held = new StoreLock(_gate);
        using var tx = _db.BeginTransaction();
        var saved = 0;
        foreach (var (profileId, roster) in rows)
        {
            using var exists = _db.CreateCommand();
            exists.Transaction = tx;
            exists.CommandText = "SELECT 1 FROM rosters WHERE profile_id = $id AND match_key = $key";
            exists.Parameters.AddWithValue("$id", profileId);
            exists.Parameters.AddWithValue("$key", roster.MatchKey);
            if (exists.ExecuteScalar() is not null) continue;
            using var cmd = _db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO rosters(profile_id, match_key, played_at, map, playlist, score, source, complete, players)
                VALUES ($id, $key, $at, $map, $playlist, $score, $source, $complete, $players)
                """;
            BindRoster(cmd, profileId, roster);
            cmd.ExecuteNonQuery();
            saved++;
        }
        tx.Commit();
        return saved;
    }

    public void SaveRoster(string profileId, StoredRoster roster)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO rosters(profile_id, match_key, played_at, map, playlist, score, source, complete, players)
            VALUES ($id, $key, $at, $map, $playlist, $score, $source, $complete, $players)
            ON CONFLICT(profile_id, match_key) DO UPDATE SET
              played_at = $at, map = $map, playlist = $playlist, score = $score,
              source = $source, complete = $complete, players = $players
            """;
        BindRoster(cmd, profileId, roster);
        cmd.ExecuteNonQuery();
    }

    static void BindRoster(SqliteCommand cmd, string profileId, StoredRoster roster)
    {
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$key", roster.MatchKey);
        cmd.Parameters.AddWithValue("$at", roster.PlayedAt?.ToString("O") ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$map", roster.Map);
        cmd.Parameters.AddWithValue("$playlist", roster.Playlist);
        cmd.Parameters.AddWithValue("$score", roster.Score);
        cmd.Parameters.AddWithValue("$source", roster.Source);
        cmd.Parameters.AddWithValue("$complete", roster.Complete ? 1 : 0);
        cmd.Parameters.AddWithValue("$players", JsonSerializer.Serialize(roster.Players));
    }

    public List<RosterPlayer> AllPlayers()
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT players FROM rosters";
        var list = new List<RosterPlayer>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (reader.IsDBNull(0)) continue;
            var players = JsonSerializer.Deserialize<List<RosterPlayer>>(reader.GetString(0));
            if (players is not null) list.AddRange(players);
        }
        return list;
    }

    public List<StoredRoster> Rosters(string profileId)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT match_key, played_at, map, playlist, score, source, complete, players FROM rosters WHERE profile_id = $id";
        cmd.Parameters.AddWithValue("$id", profileId);
        var list = new List<StoredRoster>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new StoredRoster
            {
                MatchKey = reader.GetString(0),
                PlayedAt = reader.IsDBNull(1) ? null : DateTimeOffset.Parse(reader.GetString(1)),
                Map = reader.IsDBNull(2) ? "" : reader.GetString(2),
                Playlist = reader.IsDBNull(3) ? "" : reader.GetString(3),
                Score = reader.IsDBNull(4) ? "" : reader.GetString(4),
                Source = reader.IsDBNull(5) ? "" : reader.GetString(5),
                Complete = reader.GetInt32(6) == 1,
                Players = JsonSerializer.Deserialize<List<RosterPlayer>>(reader.GetString(7)) ?? [],
            });
        }
        return list;
    }

    public void AddRollback(string profileId, DateTimeOffset at, RollbackFinding finding)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO rollbacks(profile_id, at, certainty, headline, detail, player_id, player_name, match_label)
            VALUES ($id, $at, $certainty, $headline, $detail, $player, $name, $match)
            """;
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$at", at.ToString("O"));
        cmd.Parameters.AddWithValue("$certainty", finding.Certainty.ToString().ToLowerInvariant());
        cmd.Parameters.AddWithValue("$headline", finding.Headline);
        cmd.Parameters.AddWithValue("$detail", finding.Detail);
        cmd.Parameters.AddWithValue("$player", (object?)finding.PlayerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$name", (object?)finding.PlayerName ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$match", (object?)finding.MatchLabel ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public List<(DateTimeOffset At, RollbackFinding Finding)> Rollbacks(string profileId)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT at, certainty, headline, detail, player_id, player_name, match_label
            FROM rollbacks WHERE profile_id = $id ORDER BY id DESC LIMIT 100
            """;
        cmd.Parameters.AddWithValue("$id", profileId);
        var list = new List<(DateTimeOffset, RollbackFinding)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            Enum.TryParse<AttributionCertainty>(reader.GetString(1), true, out var certainty);
            list.Add((DateTimeOffset.Parse(reader.GetString(0)), new RollbackFinding
            {
                Certainty = certainty,
                Headline = reader.GetString(2),
                Detail = reader.GetString(3),
                PlayerId = reader.IsDBNull(4) ? null : reader.GetString(4),
                PlayerName = reader.IsDBNull(5) ? null : reader.GetString(5),
                MatchLabel = reader.IsDBNull(6) ? null : reader.GetString(6),
            }));
        }
        return list;
    }

    public bool OpponentFlagged(string profileId, string opponentId)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM opponent_flags WHERE profile_id = $id AND opponent_id = $opp";
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$opp", opponentId);
        return cmd.ExecuteScalar() is not null;
    }

    public void FlagOpponent(string profileId, string opponentId)
    {
        using var _held = new StoreLock(_gate);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO opponent_flags(profile_id, opponent_id) VALUES ($id, $opp) ON CONFLICT DO NOTHING";
        cmd.Parameters.AddWithValue("$id", profileId);
        cmd.Parameters.AddWithValue("$opp", opponentId);
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        lock (_gate) _db.Dispose();
    }

    readonly struct StoreLock : IDisposable
    {
        readonly object _gate;
        public StoreLock(object gate)
        {
            _gate = gate;
            Monitor.Enter(gate);
        }
        public void Dispose() => Monitor.Exit(_gate);
    }
}
