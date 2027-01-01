using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

public static class StatsParser
{
    public static GameCatalog Catalog(string json)
    {
        var root = JsonRead.ParseObj(json);
        var seasons = ReadList(root["seasons"]);
        string? current = null;
        var windows = new Dictionary<string, (DateTimeOffset Start, DateTimeOffset End)>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in seasons)
        {
            if (s.Current) current = s.Slug;
            if (s.Start is not null && s.End is not null)
                windows[s.Slug] = (s.Start.Value, s.End.Value);
        }
        current ??= seasons.LastOrDefault()?.Slug;

        var ranks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in JsonRead.Items(root["ranks"]))
        {
            var slug = JsonRead.Str(r, "slug") ?? JsonRead.Str(r, "id") ?? "";
            if (slug.Length == 0) continue;
            ranks[slug] = JsonRead.NameOf(r, slug);
        }

        var opNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var opSides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var op in JsonRead.Items(root["operators"]))
        {
            var slug = JsonRead.Str(op, "slug") ?? "";
            if (slug.Length == 0) continue;
            opNames[slug] = JsonRead.NameOf(op, slug);
            var side = JsonRead.Str(op, "side") ?? JsonRead.Str(op["side"] as JsonObject, "slug");
            if (side is not null) opSides[slug] = side.Contains("def", StringComparison.OrdinalIgnoreCase) ? "defense" : side.Contains("att", StringComparison.OrdinalIgnoreCase) ? "attack" : side;
        }

        var mapNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in JsonRead.Items(root["maps"]))
        {
            var slug = JsonRead.Str(m, "slug") ?? "";
            if (slug.Length > 0) mapNames[slug] = JsonRead.NameOf(m, slug);
        }

        var playlistNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var playlists = new List<CatalogEntry>();
        foreach (var p in JsonRead.Items(root["playlists"]))
        {
            var slug = JsonRead.Str(p, "slug") ?? "";
            if (slug.Length == 0) continue;
            var name = JsonRead.NameOf(p, slug);
            playlistNames[slug] = name;
            playlists.Add(new CatalogEntry { Slug = slug, Name = name });
        }

        if (playlists.Count == 0)
        {
            playlists =
            [
                new() { Slug = "", Name = "All" },
                new() { Slug = "ranked", Name = "Ranked Flex" },
                new() { Slug = "ranked-solo", Name = "Ranked Solo/Duo" },
                new() { Slug = "quick-match", Name = "Quick Match" },
                new() { Slug = "arcade", Name = "Arcade" },
            ];
        }
        else if (playlists.All(p => p.Slug != ""))
            playlists.Insert(0, new CatalogEntry { Slug = "", Name = "All" });

        return new GameCatalog
        {
            Seasons = seasons.Select(s => new CatalogEntry { Slug = s.Slug, Name = s.Name }).ToList(),
            CurrentSeason = current,
            Playlists = playlists,
            Maps = mapNames.Select(kv => new CatalogEntry { Slug = kv.Key, Name = kv.Value }).Prepend(new CatalogEntry { Slug = "", Name = "All" }).ToList(),
            Boards = DefaultBoards(),
            RankNames = ranks,
            OperatorNames = opNames,
            OperatorSides = opSides,
            MapNames = mapNames,
            PlaylistNames = playlistNames,
            SeasonWindows = windows,
        };
    }

    public static List<BoardDefinition> DefaultBoards() =>
    [
        new()
        {
            Id = "ranked",
            Label = "Ranked Flex",
            Route = "ranked",
            Stats = [new() { Slug = "rp", Name = "RP" }, new() { Slug = "wins", Name = "Wins" }, new() { Slug = "kills", Name = "Kills" }, new() { Slug = "deaths", Name = "Deaths" }, new() { Slug = "kd", Name = "KD" }],
        },
        new()
        {
            Id = "ranked-solo",
            Label = "Ranked Solo/Duo",
            Route = "playlist",
            Playlist = "ranked-solo",
            Stats = [new() { Slug = "rp", Name = "RP" }, new() { Slug = "wins", Name = "Wins" }, new() { Slug = "kills", Name = "Kills" }],
        },
        new()
        {
            Id = "standard",
            Label = "Standard",
            Route = "standard",
            Stats = [new() { Slug = "wins", Name = "Wins" }, new() { Slug = "kills", Name = "Kills" }, new() { Slug = "kd", Name = "KD" }],
        },
        new()
        {
            Id = "level",
            Label = "Level",
            Route = "level",
            Stats = [new() { Slug = "level", Name = "Level" }],
        },
    ];

    public static PlayerHeader PlayerFromProfileJson(string json, GameCatalog? cat)
    {
        var root = JsonRead.ParseObj(json);
        var body = root["profile"] as JsonObject ?? root["data"] as JsonObject ?? root;
        return Player(body, cat);
    }

    public static PlayerHeader Player(JsonObject o, GameCatalog? cat, string? avatarUrl = null)
    {
        var id = JsonRead.Str(o, "id") ?? JsonRead.Str(o, "profile_id") ?? "";
        var username = JsonRead.Str(o, "username") ?? "Unknown";
        var hidden = JsonRead.Bool(o, "hidden");
        var season = cat?.CurrentSeason;
        var flexRec = SeasonRecord(o, "ranked_season_record") ?? RecordForSeason(o["ranked_season_records"] as JsonObject, season);
        var soloRec = SeasonRecord(o, "ranked_solo_season_record") ?? RecordForSeason(o["ranked_solo_season_records"] as JsonObject, season);
        var bans = Bans(o, username, id);
        return new PlayerHeader
        {
            ProfileId = id,
            UserId = JsonRead.Str(o, "user_id") ?? id,
            Username = hidden ? "Hidden" : username,
            Platform = JsonRead.Str(o, "platform") ?? "pc",
            Level = JsonRead.Int(o, "level"),
            Hidden = hidden,
            AvatarUrl = avatarUrl ?? JsonRead.Str(o, "avatar_url"),
            LastPlayed = JsonRead.Time(o, "last_played_at") ?? JsonRead.Time(o, "updated_at"),
            Bans = bans,
            Flex = Chip(flexRec, cat, max: false),
            Solo = Chip(soloRec, cat, max: false),
            MaxFlex = Chip(flexRec, cat, max: true),
            MaxSolo = Chip(soloRec, cat, max: true),
            Hs = JsonRead.Dbl(o, "hs"),
            Ranked = Rate(o["ranked_season_mode_record"] as JsonObject),
            RankedSolo = Rate(o["ranked_solo_season_mode_record"] as JsonObject),
            SeasonLabel = SeasonLabel(cat, season),
        };
    }

    public static List<SearchHit> Search(string json, GameCatalog? cat)
    {
        var node = JsonNode.Parse(json);
        var arr = node as JsonArray ?? (node as JsonObject)?["results"] as JsonArray ?? (node as JsonObject)?["profiles"] as JsonArray;
        var list = new List<SearchHit>();
        if (arr is null) return list;
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var profile = o["profile"] as JsonObject ?? o;
            var avatar = JsonRead.Str(o, "avatar_url");
            list.Add(new SearchHit
            {
                Player = Player(profile, cat, avatar),
                MatchType = JsonRead.Str(o, "type") ?? "username",
            });
        }
        return list;
    }

    public static RateLine Summary(string json)
    {
        var o = JsonRead.ParseObj(json);
        var line = Rate(o) ?? new RateLine();
        var damage = JsonRead.Dbl(o, "damage") ?? JsonRead.Dbl(o, "damage_dealt");
        var rounds = JsonRead.IntN(o, "rounds");
        if (damage is not null)
        {
            var denom = rounds is > 0 ? rounds.Value : line.Matches;
            line = Copy(line, damage.Value / Math.Max(1, denom));
        }
        return line;
    }

    public static List<OperatorStat> Operators(string json, GameCatalog? cat)
    {
        var node = JsonNode.Parse(json);
        var arr = node as JsonArray ?? (node as JsonObject)?["operators"] as JsonArray ?? new JsonArray();
        var list = new List<OperatorStat>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var slug = JsonRead.Str(o, "operator") ?? JsonRead.Str(o, "slug") ?? "";
            var kills = JsonRead.Int(o, "kills");
            var deaths = JsonRead.Int(o, "deaths");
            var wins = JsonRead.Int(o, "wins");
            var losses = JsonRead.Int(o, "losses");
            var rounds = JsonRead.Int(o, "rounds_played");
            if (rounds == 0) rounds = wins + losses;
            list.Add(new OperatorStat
            {
                Slug = slug,
                Name = cat?.OperatorName(slug) ?? RankStyle.Humanize(slug),
                Side = cat?.OperatorSide(slug) ?? GuessSide(slug),
                Rounds = rounds,
                Kills = kills,
                Deaths = deaths,
                Wins = wins,
                Losses = losses,
                Kd = JsonRead.Dbl(o, "kd") ?? (deaths == 0 ? kills : Math.Round(kills / (double)deaths, 2)),
                Wr = JsonRead.Dbl(o, "wr") ?? (rounds == 0 ? null : Math.Round(100.0 * wins / Math.Max(1, wins + losses), 1)),
            });
        }
        return list.OrderByDescending(x => x.Rounds).ToList();
    }

    public static List<MapStat> Maps(string json, GameCatalog? cat)
    {
        var node = JsonNode.Parse(json);
        var arr = node as JsonArray ?? (node as JsonObject)?["maps"] as JsonArray ?? new JsonArray();
        var list = new List<MapStat>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var slug = JsonRead.Str(o, "map") ?? JsonRead.Str(o, "slug") ?? "";
            var kills = JsonRead.Int(o, "kills");
            var deaths = JsonRead.Int(o, "deaths");
            var wins = JsonRead.Int(o, "wins");
            var losses = JsonRead.Int(o, "losses");
            var matches = JsonRead.Int(o, "matches_played");
            if (matches == 0) matches = JsonRead.Int(o, "matches");
            list.Add(new MapStat
            {
                Slug = slug,
                Name = cat?.MapName(slug) ?? RankStyle.Humanize(slug),
                Matches = matches,
                Kd = JsonRead.Dbl(o, "kd") ?? (deaths == 0 ? kills : Math.Round(kills / (double)Math.Max(1, deaths), 2)),
                Wr = JsonRead.Dbl(o, "wr") ?? (matches == 0 ? null : Math.Round(100.0 * wins / matches, 1)),
            });
        }
        return list.OrderByDescending(x => x.Matches).ToList();
    }

    public static List<MatchListItem> Matches(string json, GameCatalog? cat)
    {
        var node = JsonNode.Parse(json);
        var arr = node as JsonArray ?? (node as JsonObject)?["matches"] as JsonArray ?? new JsonArray();
        var list = new List<MatchListItem>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var summary = o["player_summary"] as JsonObject;
            var kills = JsonRead.Int(summary, "kills");
            var deaths = JsonRead.Int(summary, "deaths");
            var team = JsonRead.Int(summary, "team");
            var scores = JsonRead.Arr(o, "scores");
            var forScore = scores is not null && team < scores.Count ? scores[team]?.GetValue<int>() ?? 0 : 0;
            var against = 0;
            if (scores is not null)
            {
                for (var i = 0; i < scores.Count; i++)
                    if (i != team) against = scores[i]?.GetValue<int>() ?? against;
            }
            var map = JsonRead.Str(o, "map") ?? "";
            var playlist = JsonRead.Str(o, "playlist") ?? "";
            list.Add(new MatchListItem
            {
                Id = JsonRead.Str(o, "id") ?? "",
                Map = cat?.MapName(map) ?? RankStyle.Humanize(map),
                Playlist = cat?.PlaylistName(playlist) ?? RankStyle.Humanize(playlist),
                Mode = JsonRead.Str(o, "mode") ?? "",
                Started = JsonRead.Time(o, "started_at") ?? default,
                Ended = JsonRead.Time(o, "ended_at") ?? default,
                Kills = kills,
                Deaths = deaths,
                Assists = JsonRead.Int(summary, "assists"),
                Kd = deaths == 0 ? kills : Math.Round(kills / (double)deaths, 2),
                Hs = JsonRead.Dbl(summary, "headshot_percentage") ?? JsonRead.Dbl(summary, "hs"),
                Rank = cat?.RankName(JsonRead.Str(summary, "rank")) ?? RankStyle.Humanize(JsonRead.Str(summary, "rank")),
                Operators = OperatorNames(summary),
                Outcome = JsonRead.Str(summary, "outcome") ?? "",
                ScoreFor = forScore,
                ScoreAgainst = against,
                RpDelta = JsonRead.IntN(o, "rank_points_delta") ?? JsonRead.IntN(summary, "rank_points_delta"),
            });
        }
        return list;
    }

    static string OperatorNames(JsonObject? summary)
    {
        if (summary?["operators"] is not JsonArray arr) return "";
        var names = new List<string>();
        foreach (var item in arr)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var text)) names.Add(RankStyle.Humanize(text));
            else if (item is JsonObject o) names.Add(JsonRead.Str(o, "name") ?? JsonRead.Str(o, "operator") ?? "");
        }
        return string.Join(", ", names.Where(name => name.Length > 0));
    }

    public static List<ChartPoint> Sessions(string json, GameCatalog? cat)
    {
        var node = JsonNode.Parse(json);
        var arr = node as JsonArray ?? new JsonArray();
        var list = new List<ChartPoint>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var rank = JsonRead.Str(o, "rank");
            var at = JsonRead.Time(o, "created_at");
            list.Add(new ChartPoint
            {
                Label = cat?.RankName(rank) ?? RankStyle.Humanize(rank),
                Value = JsonRead.Int(o, "rank_points"),
                At = at,
            });
        }
        return list;
    }

    public static List<EncounterRow> Encounters(string json, GameCatalog? cat)
    {
        var node = JsonNode.Parse(json);
        var arr = node as JsonArray ?? new JsonArray();
        var list = new List<EncounterRow>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var profile = o["profile"] as JsonObject;
            if (profile is null) continue;
            list.Add(new EncounterRow
            {
                Player = Player(profile, cat),
                Count = JsonRead.Int(o, "count"),
                LastPlayed = JsonRead.Time(o, "last_played_at"),
            });
        }
        return list;
    }

    public static LeaderboardPage Leaderboard(string json, GameCatalog? cat)
    {
        var root = JsonRead.ParseObj(json);
        var page = root["pagination"] as JsonObject;
        var rows = new List<LeaderboardRow>();
        foreach (var item in JsonRead.Arr(root, "entries") ?? [])
        {
            if (item is not JsonObject o) continue;
            var profile = o["profile"] as JsonObject ?? new JsonObject();
            var record = o["record"] as JsonObject;
            var player = Player(profile, cat);
            rows.Add(new LeaderboardRow
            {
                Position = JsonRead.Int(o, "position"),
                PositionDelta = JsonRead.Int(o, "position_delta"),
                Player = player,
                Wr = JsonRead.Dbl(record, "wr") ?? player.Ranked?.Wr,
                Kd = JsonRead.Dbl(record, "kd") ?? player.Ranked?.Kd,
                Rp = player.Flex?.Rp,
                Value = JsonRead.Dbl(o, "value") ?? 0,
            });
        }
        return new LeaderboardPage
        {
            Rows = rows,
            Page = page is null ? 1 : JsonRead.Int(page, "page", 1),
            TotalPages = page is null ? 1 : JsonRead.Int(page, "total_pages", 1),
            TotalItems = page is null ? rows.Count : JsonRead.Int(page, "total_items", rows.Count),
            Updated = JsonRead.Time(root, "last_updated"),
        };
    }

    public static Distribution Distribution(string json, GameCatalog? cat)
    {
        var root = JsonRead.ParseObj(json);
        var bars = new List<RankBar>();
        foreach (var item in JsonRead.Arr(root, "ranks") ?? [])
        {
            if (item is not JsonObject o) continue;
            var slug = JsonRead.Str(o, "rank") ?? "";
            bars.Add(new RankBar
            {
                RankSlug = slug,
                Name = cat?.RankName(slug) ?? RankStyle.Humanize(slug),
                Color = RankStyle.ColorFor(slug),
                Count = JsonRead.Int(o, "total_profiles"),
            });
        }
        return new Distribution
        {
            Bars = bars,
            Total = JsonRead.Int(root, "total_profiles"),
            Updated = JsonRead.Time(root, "last_updated"),
        };
    }

    public static LiveMatch FromMatch(string json, GameCatalog? cat, string? selfId)
    {
        var root = JsonRead.ParseObj(json);
        var profiles = new Dictionary<string, PlayerHeader>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in JsonRead.Arr(root, "profiles") ?? [])
        {
            if (item is not JsonObject o) continue;
            var p = Player(o, cat);
            if (p.ProfileId.Length > 0) profiles[p.ProfileId] = p;
        }

        var rows = new List<(int Team, LiveRow Row, bool Self)>();
        foreach (var item in JsonRead.Arr(root, "player_summaries") ?? [])
        {
            if (item is not JsonObject o) continue;
            var id = JsonRead.Str(o, "profile_id") ?? "";
            var hidden = JsonRead.Bool(o, "hidden");
            profiles.TryGetValue(id, out var header);
            var name = hidden ? "?" : (JsonRead.Str(o, "username") ?? header?.Username ?? "?");
            var self = selfId is not null && id.Equals(selfId, StringComparison.OrdinalIgnoreCase);
            var ranked = header?.Ranked;
            rows.Add((JsonRead.Int(o, "team"), new LiveRow
            {
                Name = string.IsNullOrWhiteSpace(name) ? "?" : name,
                ProfileId = hidden ? null : id,
                Unknown = hidden || header is null && string.IsNullOrWhiteSpace(JsonRead.Str(o, "username")),
                IsSelf = self,
                Level = header is null || hidden ? "?" : header.Level.ToString(),
                Flex = header?.Flex?.Name ?? "?",
                FlexColor = header?.Flex?.Color ?? "#8b8d93",
                Solo = header?.Solo?.Name ?? "?",
                SoloColor = header?.Solo?.Color ?? "#8b8d93",
                MaxRank = header?.MaxFlex?.Name ?? "?",
                MaxColor = header?.MaxFlex?.Color ?? "#8b8d93",
                Matches = ranked is null ? "?" : ranked.Matches.ToString(),
                Wr = Fmt.Wr(ranked?.Wr ?? (header is null ? null : header.Ranked?.Wr)),
                Kd = Fmt.Kd(ranked?.Kd),
                Kpm = Fmt.Num(ranked?.Kpm, "0.00"),
                Hs = Fmt.Wr(ranked?.Hs ?? header?.Hs),
                Kills = JsonRead.Int(o, "kills").ToString(),
                Deaths = JsonRead.Int(o, "deaths").ToString(),
                Assists = JsonRead.Int(o, "assists").ToString(),
                UbisoftBan = header?.Bans.UbisoftActive == true,
                ReputationBan = header?.Bans.ReputationListed == true,
                ReputationUrl = header?.Bans.ReputationProfileUrl ?? ReputationLinks.Profile(name, id),
                KdValue = ranked?.Kd,
                WrValue = ranked?.Wr,
                KpmValue = ranked?.Kpm,
                MatchesValue = ranked?.Matches,
                Team = JsonRead.Int(o, "team"),
            }, self));
        }

        var yourTeam = rows.FirstOrDefault(r => r.Self).Team;
        var teamA = rows.Where(r => r.Team == yourTeam).Select(r => r.Row).ToList();
        var teamB = rows.Where(r => r.Team != yourTeam).Select(r => r.Row).ToList();
        if (teamA.Count == 0 && teamB.Count > 0)
        {
            teamA = rows.Where(r => r.Team == 0).Select(r => r.Row).ToList();
            teamB = rows.Where(r => r.Team != 0).Select(r => r.Row).ToList();
        }

        var rounds = new List<RoundMark>();
        var index = 1;
        foreach (var item in JsonRead.Arr(root, "rounds") ?? [])
        {
            if (item is not JsonObject o) continue;
            var winner = JsonRead.IntN(o, "winning_team") ?? JsonRead.IntN(o, "winner");
            var side = JsonRead.Str(o, "side") ?? JsonRead.Str(o, "local_side") ?? "";
            var result = winner is null ? "" : winner == yourTeam ? "W" : "L";
            if (side.Contains("att", StringComparison.OrdinalIgnoreCase)) side = "ATK";
            else if (side.Contains("def", StringComparison.OrdinalIgnoreCase)) side = "DEF";
            rounds.Add(new RoundMark { Index = index++, Side = side.ToUpperInvariant(), Result = result });
        }

        var map = JsonRead.Str(root, "map");
        var playlist = JsonRead.Str(root, "playlist");
        return Finish(new LiveMatch
        {
            MatchId = JsonRead.Str(root, "id"),
            Map = cat?.MapName(map) ?? RankStyle.Humanize(map),
            Playlist = cat?.PlaylistName(playlist) ?? RankStyle.Humanize(playlist),
            Source = "latest-match",
            YourTeam = yourTeam,
            TeamA = Pad(teamA),
            TeamB = Pad(teamB),
            Rounds = rounds,
            EndedAt = JsonRead.Time(root, "ended_at"),
            InMatch = false,
        });
    }

    public static LiveMatch FromNames(IReadOnlyList<LiveRow> rows, string source, string status)
    {
        var teamA = rows.Take(5).Where(row => !string.IsNullOrWhiteSpace(row.Name) && row.Name != "?").ToList();
        var teamB = rows.Skip(5).Take(5).Where(row => !string.IsNullOrWhiteSpace(row.Name) && row.Name != "?").ToList();
        return Finish(new LiveMatch
        {
            Source = source,
            StatusText = status,
            TeamA = teamA,
            TeamB = teamB,
        });
    }

    public static LiveRow RowFromProfile(PlayerHeader? header, string name, bool unknown, IReadOnlyList<OperatorStat>? ops = null, string? playlist = null)
    {
        if (unknown || header is null || header.Hidden)
        {
            return new LiveRow
            {
                Name = string.IsNullOrWhiteSpace(name) ? "?" : name,
                Unknown = true,
                Level = "?",
                Flex = "?",
                Solo = "?",
                MaxRank = "?",
                Matches = "?",
                Wr = "?",
                Kd = "?",
                Kpm = "?",
                Hs = "?",
                ReputationUrl = "https://reputation.gg/",
            };
        }
        var ranked = header.RatesFor(playlist);
        var atk = (ops ?? []).Where(o => o.Side == "attack").Take(2).ToList();
        var def = (ops ?? []).Where(o => o.Side == "defense").Take(2).ToList();
        return new LiveRow
        {
            Name = header.Username,
            ProfileId = header.ProfileId,
            Level = header.Level > 0 ? header.Level.ToString() : "?",
            Flex = RankLabel(header.Flex),
            FlexColor = header.Flex?.Color ?? "#8b8d93",
            Solo = RankLabel(header.Solo),
            SoloColor = header.Solo?.Color ?? "#8b8d93",
            MaxRank = PeakLabel(header.MaxFlex),
            MaxColor = header.MaxFlex?.Color ?? "#8b8d93",
            MaxTip = PeakTip(header.MaxFlex),
            Matches = ranked is null ? "?" : ranked.Matches.ToString(),
            Wr = ranked?.Wr is null ? "?" : Fmt.Wr(ranked.Wr),
            Kd = ranked?.Kd is null ? "?" : Fmt.Kd(ranked.Kd),
            Kpm = ranked?.Kpm is null ? "—" : Fmt.Num(ranked.Kpm, "0.00"),
            Hs = HsLabel(ranked?.Hs ?? header.Hs),
            Atk1 = atk.Count > 0 ? atk[0].Name : "—",
            Atk2 = atk.Count > 1 ? atk[1].Name : "—",
            Def1 = def.Count > 0 ? def[0].Name : "—",
            Def2 = def.Count > 1 ? def[1].Name : "—",
            UbisoftBan = header.Bans.UbisoftActive,
            ReputationBan = header.Bans.ReputationListed,
            ReputationUrl = header.Bans.ReputationProfileUrl,
            KdValue = ranked?.Kd,
            WrValue = ranked?.Wr,
            KpmValue = ranked?.Kpm,
            MatchesValue = ranked?.Matches,
        };
    }

    public static string PeakLabel(RankChip? chip)
    {
        if (chip is null || string.IsNullOrWhiteSpace(chip.Name) || chip.Name == "—") return "—";
        if (chip.Unknown || chip.Name.Contains("Unranked", StringComparison.OrdinalIgnoreCase)) return "Unranked";
        return chip.Rp is > 0 ? chip.Name + " · " + chip.Rp.Value.ToString("N0") : chip.Name;
    }

    public static string PeakTip(RankChip? chip)
    {
        if (chip is null || chip.Unknown) return "Peak rank is unavailable.";
        var rp = chip.Rp is > 0 ? " · " + chip.Rp.Value.ToString("N0") + " RP" : "";
        return (chip.Lifetime ? "Lifetime peak: " : "Peak this season: ") + chip.Name + rp;
    }

    static string RankLabel(RankChip? chip)
    {
        if (chip is null || string.IsNullOrWhiteSpace(chip.Name) || chip.Name == "—") return "—";
        if (chip.Unknown || chip.Name.Contains("Unranked", StringComparison.OrdinalIgnoreCase)) return "Unranked";
        return chip.Rp is > 0 ? chip.Name + " · " + chip.Rp.Value.ToString("N0") : chip.Name;
    }

    static string HsLabel(double? hs)
    {
        if (hs is null) return "—";
        var pct = hs.Value <= 1 ? hs.Value * 100 : hs.Value;
        return pct.ToString("0") + "%";
    }

    public static List<SeasonRow> SeasonRows(JsonObject profile, GameCatalog? cat)
    {
        var flex = profile["ranked_season_records"] as JsonObject;
        var solo = profile["ranked_solo_season_records"] as JsonObject;
        var slugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (flex is not null) foreach (var k in flex) slugs.Add(k.Key);
        if (solo is not null) foreach (var k in solo) slugs.Add(k.Key);
        return slugs.Select(slug => new SeasonRow
        {
            Season = slug,
            SeasonName = cat?.Seasons.FirstOrDefault(s => s.Slug == slug)?.Name ?? RankStyle.Humanize(slug),
            Flex = Chip(flex?[slug] as JsonObject, cat, false),
            Solo = Chip(solo?[slug] as JsonObject, cat, false),
        }).ToList();
    }

    public static LiveMatch Finish(LiveMatch match)
    {
        match.AverageA = Average(match.TeamA);
        match.AverageB = Average(match.TeamB);
        return match;
    }

    public static TeamAverage Average(IReadOnlyList<LiveRow> rows)
    {
        var known = rows.Where(r => !r.Unknown && r.MatchesValue is not null).ToList();
        if (known.Count == 0) return new TeamAverage();
        double? Avg(Func<LiveRow, double?> sel)
        {
            var vals = known.Select(sel).Where(v => v is not null).Select(v => v!.Value).ToList();
            return vals.Count == 0 ? null : vals.Average();
        }
        return new TeamAverage
        {
            Matches = Avg(r => r.MatchesValue)?.ToString("0") ?? "—",
            Kd = Fmt.Kd(Avg(r => r.KdValue)),
            Kpm = Fmt.Num(Avg(r => r.KpmValue), "0.00"),
            Wr = Fmt.Wr(Avg(r => r.WrValue)),
        };
    }

    static List<LiveRow> Pad(List<LiveRow> rows)
    {
        while (rows.Count < 5)
            rows.Add(new LiveRow { Name = "?", Unknown = true });
        return rows.Take(5).ToList();
    }

    static string GuessSide(string slug) => "unknown";

    static BanInfo Bans(JsonObject o, string username, string id)
    {
        var now = DateTimeOffset.UtcNow;
        string? reason = null;
        var active = JsonRead.Bool(o, "is_cheating_banned");
        foreach (var ban in JsonRead.Arr(o, "bans") ?? [])
        {
            if (ban is not JsonObject b) continue;
            var exp = JsonRead.Time(b, "expired_at");
            if (exp is null || exp > now)
            {
                active = true;
                reason ??= JsonRead.Str(b, "reason");
            }
        }
        var rep = false;
        string? repReason = null;
        string? repUrl = null;
        foreach (var ban in JsonRead.Arr(o, "external_bans") ?? [])
        {
            if (ban is not JsonObject b) continue;
            var provider = JsonRead.Str(b, "provider") ?? "";
            if (!provider.Contains("reputation", StringComparison.OrdinalIgnoreCase)) continue;
            rep = true;
            repReason ??= JsonRead.Str(b, "reason");
            repUrl ??= JsonRead.Str(b, "source");
        }
        return new BanInfo
        {
            UbisoftActive = active,
            UbisoftReason = reason,
            ReputationListed = rep,
            ReputationReason = repReason,
            ReputationReportUrl = repUrl,
            ReputationProfileUrl = ReputationLinks.Profile(username, id),
        };
    }

    static string SeasonLabel(GameCatalog? cat, string? season)
    {
        if (string.IsNullOrWhiteSpace(season)) return "This season";
        var name = cat?.Seasons.FirstOrDefault(s => s.Slug.Equals(season, StringComparison.OrdinalIgnoreCase))?.Name;
        return string.IsNullOrWhiteSpace(name) ? RankStyle.Humanize(season) : name;
    }

    static JsonObject? SeasonRecord(JsonObject o, string name) => o[name] as JsonObject;

    static JsonObject? RecordForSeason(JsonObject? map, string? season)
    {
        if (map is null || map.Count == 0) return null;
        if (season is not null && map[season] is JsonObject hit) return hit;
        return map.Last().Value as JsonObject;
    }

    static RankChip? Chip(JsonObject? record, GameCatalog? cat, bool max)
    {
        if (record is null) return null;
        var slug = JsonRead.Str(record, max ? "max_rank" : "rank");
        if (string.IsNullOrWhiteSpace(slug)) return null;
        var rp = JsonRead.IntN(record, max ? "max_rank_points" : "rank_points");
        return new RankChip
        {
            Slug = slug,
            Name = cat?.RankName(slug) ?? RankStyle.Humanize(slug),
            Rp = rp,
            Color = RankStyle.ColorFor(slug),
        };
    }

    public static RateLine? Rate(JsonObject? o)
    {
        if (o is null) return null;
        var kills = JsonRead.Int(o, "kills");
        var deaths = JsonRead.Int(o, "deaths");
        var wins = JsonRead.Int(o, "wins");
        var losses = JsonRead.Int(o, "losses");
        var matches = JsonRead.Int(o, "matches");
        if (matches == 0) matches = wins + losses + JsonRead.Int(o, "abandons") + JsonRead.Int(o, "draws");
        var kd = JsonRead.Dbl(o, "kd") ?? (deaths == 0 ? (matches == 0 && kills == 0 ? (double?)null : kills) : Math.Round(kills / (double)deaths, 2));
        var wr = JsonRead.Dbl(o, "wr") ?? (matches == 0 ? null : Math.Round(100.0 * wins / matches, 2));
        return new RateLine
        {
            Matches = matches,
            Wins = wins,
            Losses = losses,
            Kills = kills,
            Deaths = deaths,
            Kd = kd,
            Wr = wr,
            Hs = JsonRead.Dbl(o, "hs"),
            Kpm = JsonRead.Dbl(o, "kpm"),
            RankPointsDelta = JsonRead.IntN(o, "rank_points_delta"),
            Streak = JsonRead.IntN(o, "streak"),
            Rounds = JsonRead.IntN(o, "rounds"),
        };
    }

    static RateLine Copy(RateLine line, double dpr) => new()
    {
        Matches = line.Matches,
        Wins = line.Wins,
        Losses = line.Losses,
        Kills = line.Kills,
        Deaths = line.Deaths,
        Rounds = line.Rounds,
        Kd = line.Kd,
        Wr = line.Wr,
        Hs = line.Hs,
        Kpm = line.Kpm,
        RankPointsDelta = line.RankPointsDelta,
        Streak = line.Streak,
        DamagePerRound = dpr,
    };

    sealed class Named
    {
        public string Slug { get; init; } = "";
        public string Name { get; init; } = "";
        public bool Current { get; init; }
        public DateTimeOffset? Start { get; init; }
        public DateTimeOffset? End { get; init; }
    }

    static List<Named> ReadList(JsonNode? node)
    {
        var list = new List<Named>();
        foreach (var o in JsonRead.Items(node))
        {
            var slug = JsonRead.Str(o, "slug") ?? JsonRead.Str(o, "id") ?? "";
            if (slug.Length == 0) continue;
            list.Add(new Named
            {
                Slug = slug,
                Name = JsonRead.NameOf(o, slug),
                Current = JsonRead.Bool(o, "current") || JsonRead.Bool(o, "is_current") || JsonRead.Bool(o, "active"),
                Start = JsonRead.Time(o, "start_date") ?? JsonRead.Time(o, "starts_at") ?? JsonRead.Time(o, "started_at"),
                End = JsonRead.Time(o, "end_date") ?? JsonRead.Time(o, "ends_at") ?? JsonRead.Time(o, "ended_at"),
            });
        }
        return list;
    }
}
