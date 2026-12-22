using System.Net;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class HotkeyTests
{
    [Fact]
    public void Default_main_hotkey_is_alt_x()
    {
        Assert.True(HotkeyChord.TryParse("Alt+X", out var chord));
        Assert.Equal(HotkeyChord.Alt, chord.Mods);
        Assert.Equal((uint)'X', chord.VirtualKey);
        Assert.Equal("Alt+X", chord.Canonical);
    }

    [Fact]
    public void Backtick_is_the_scoreboard_key()
    {
        Assert.True(HotkeyChord.TryParse("`", out var chord));
        Assert.Equal(0xC0u, chord.VirtualKey);
        Assert.Equal("`", chord.Canonical);
    }
}

public class ScoreboardTextTests
{
    [Fact]
    public void Paste_splits_names_and_drops_duplicates()
    {
        var names = ScoreboardText.ParsePasted("Alpha\nBravo, Alpha\n");
        Assert.Equal(["Alpha", "Bravo"], names);
    }

    [Fact]
    public void Ocr_keeps_player_names_and_drops_ui_words()
    {
        var text = "ROUND 3\nATTACK\njumpmaster-\n1.49\nGold\nfauc\nDEFENSE\nmajorGoose\n";
        var names = ScoreboardText.ExtractNames(text);
        Assert.Contains("jumpmaster-", names);
        Assert.Contains("fauc", names);
        Assert.Contains("majorGoose", names);
        Assert.DoesNotContain("ATTACK", names);
        Assert.DoesNotContain("Gold", names);
    }

    [Fact]
    public void Fuzzy_match_accepts_a_close_spelling_and_rejects_a_tie()
    {
        var known = new List<(string Name, string? ProfileId)>
        {
            ("jumpmaster-", "11111111-1111-1111-1111-111111111111"),
            ("mira.k", "22222222-2222-2222-2222-222222222222"),
        };
        Assert.True(ScoreboardText.TryMatch("jumpmasfer-", known, out var name, out var id, out var fuzzy));
        Assert.Equal("jumpmaster-", name);
        Assert.Equal("11111111-1111-1111-1111-111111111111", id);
        Assert.True(fuzzy);

        Assert.True(ScoreboardText.TryMatch("mira.k", known, out name, out id, out fuzzy));
        Assert.Equal("mira.k", name);
        Assert.False(fuzzy);

        Assert.False(ScoreboardText.TryMatch("zzzzqq", known, out _, out _, out _));
        var tied = new List<(string Name, string? ProfileId)> { ("ab", "1"), ("ac", "2") };
        Assert.False(ScoreboardText.TryMatch("aa", tied, out _, out _, out _));
    }

    [Fact]
    public void Ocr_keeps_at_most_ten_names()
    {
        var lines = Enumerable.Range(0, 12).Select(i => "player" + i);
        var names = ScoreboardText.ExtractNames(string.Join('\n', lines));
        Assert.Equal(10, names.Count);
    }
}

public class LocalEncounterTests
{
    [Fact]
    public void Encounters_count_stored_opponents_and_skip_the_owner()
    {
        const string owner = "11111111-1111-1111-1111-111111111111";
        var rosters = new[]
        {
            new StoredRoster
            {
                PlayedAt = DateTimeOffset.Parse("2026-12-01T00:00:00Z"),
                Map = "Bank",
                Players =
                [
                    new RosterPlayer { ProfileId = owner, Name = "jumpmaster-", Self = true },
                    new RosterPlayer { ProfileId = "22222222-2222-2222-2222-222222222222", Name = "mira.k" },
                    new RosterPlayer { Name = "SincereJoya" },
                ],
            },
            new StoredRoster
            {
                PlayedAt = DateTimeOffset.Parse("2026-12-16T00:00:00Z"),
                Map = "Kanal",
                Players =
                [
                    new RosterPlayer { ProfileId = owner, Name = "jumpmaster-" },
                    new RosterPlayer { ProfileId = "22222222-2222-2222-2222-222222222222", Name = "mira.k" },
                ],
            },
        };
        var met = LocalEncounters.FromRosters(owner, rosters);
        Assert.Equal(2, met.Count);
        Assert.Equal("mira.k", met[0].Name);
        Assert.Equal(2, met[0].Matches);
        Assert.Equal("Kanal", met[0].LastMap);
        Assert.Equal("SincereJoya", met[1].Name);
        Assert.Equal(1, met[1].Matches);
    }
}

public class ReputationTests
{
    [Fact]
    public void Profile_link_uses_the_public_player_page()
    {
        var url = ReputationLinks.Profile("jumpmaster-", "f67508fb-fd32-414e-8c8c-e1dff7b2eb92");
        Assert.Equal("https://reputation.gg/players/jumpmaster-/f67508fb-fd32-414e-8c8c-e1dff7b2eb92", url);
    }

    [Fact]
    public void Stats_cc_link_uses_the_id_when_it_is_known()
    {
        Assert.Equal(
            "https://stats.cc/siege/jumpmaster-/f67508fb-fd32-414e-8c8c-e1dff7b2eb92",
            StatsCcLinks.Profile("jumpmaster-", "f67508fb-fd32-414e-8c8c-e1dff7b2eb92"));
        Assert.Equal("https://stats.cc/siege/jumpmaster-", StatsCcLinks.Profile("jumpmaster-", "  "));
        Assert.Equal("https://stats.cc/siege", StatsCcLinks.Profile("  ", null));
    }
}

public class PresenceTests
{
    [Theory]
    [InlineData("LOOKING FOR RANKED", "queue")]
    [InlineData("QUICK MATCH - ROUND 3/4", "match")]
    [InlineData("IN MENU", "menu")]
    [InlineData("DEATHMATCH", "match")]
    public void Classifies_activity_text(string text, string phase) =>
        Assert.Equal(phase, PresenceText.Phase(text));
}

public class ParserTests
{
    const string Profile = """
    {
      "id": "f67508fb-fd32-414e-8c8c-e1dff7b2eb92",
      "username": "Nordwind",
      "platform": "pc",
      "level": 412,
      "hs": 48.1,
      "is_cheating_banned": false,
      "bans": [{"created_at": "2025-05-20T08:30:00Z", "expired_at": "2020-01-01T00:00:00Z", "reason": "old"}],
      "external_bans": [{"provider": "reputation", "reason": "cheating", "source": "https://reputation.gg/reports/x/y"}],
      "ranked_season_record": {"rank": "v7-gold-ii", "rank_points": 3612, "max_rank": "v7-platinum-iii", "max_rank_points": 4200, "season": "now"},
      "ranked_solo_season_record": {"rank": "v7-silver-i", "rank_points": 2400, "max_rank": "v7-gold-i", "max_rank_points": 3000, "season": "now"},
      "ranked_season_mode_record": {"matches": 14, "wins": 7, "losses": 7, "kills": 40, "deaths": 28, "kd": 1.43, "wr": 50, "hs": 49, "kpm": 0.8, "season": "now"}
    }
    """;

    [Fact]
    public void Profile_reads_ranks_and_reputation_ban()
    {
        var player = StatsParser.Player(JsonRead.ParseObj(Profile), null);
        Assert.Equal("Gold II", player.Flex!.Name);
        Assert.Equal(3612, player.Flex.Rp);
        Assert.Equal("Silver I", player.Solo!.Name);
        Assert.False(player.Bans.UbisoftActive);
        Assert.True(player.Bans.ReputationListed);
        Assert.Contains("reputation.gg/players/Nordwind/", player.Bans.ReputationProfileUrl);
        Assert.Equal(1.43, player.Ranked!.Kd);
        var wrapped = StatsParser.PlayerFromProfileJson("""{"profile":{"id":"abc","username":"jumpmaster-"}}""", null);
        Assert.Equal("abc", wrapped.ProfileId);
        Assert.Equal("jumpmaster-", wrapped.Username);
    }

    [Fact]
    public void Match_splits_teams_and_marks_unknown()
    {
        const string json = """
        {
          "id": "m1", "map": "club-house", "playlist": "ranked",
          "started_at": "2025-07-14T18:20:31Z", "ended_at": "2025-07-14T18:42:10Z",
          "scores": [4, 2],
          "profiles": [],
          "player_summaries": [
            {"profile_id": "p1", "username": "Alpha", "team": 0, "kills": 6, "deaths": 4, "hidden": false},
            {"profile_id": "p2", "username": "Secret", "team": 1, "kills": 1, "deaths": 5, "hidden": true}
          ],
          "rounds": [{"winner": 0, "side": "attack"}]
        }
        """;
        var match = StatsParser.FromMatch(json, null, "p1");
        Assert.Equal("Alpha", match.TeamA[0].Name);
        Assert.True(match.TeamA[0].IsSelf);
        Assert.Equal("?", match.TeamB[0].Name);
        Assert.True(match.TeamB[0].Unknown);
        Assert.Equal("W", match.Rounds[0].Result);
        Assert.Equal("ATK", match.Rounds[0].Side);
        Assert.Equal("6", match.TeamA[0].Kills);
    }
}

public class GameProfileTests
{
    [Fact]
    public void Discover_reads_uuid_folders_and_copy_backs_up_the_target()
    {
        var root = Path.Combine(Path.GetTempPath(), "siegeslim-test-" + Guid.NewGuid().ToString("N"));
        var sourceId = Guid.NewGuid().ToString();
        var targetId = Guid.NewGuid().ToString();
        var sourceDir = Path.Combine(root, sourceId);
        var targetDir = Path.Combine(root, targetId);
        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(targetDir);
        File.WriteAllText(Path.Combine(sourceDir, "GameSettings.ini"), "[DISPLAY]\nBrightness=50\n");
        File.WriteAllText(Path.Combine(targetDir, "GameSettings.ini"), "[DISPLAY]\nBrightness=10\n");
        try
        {
            var found = GameProfiles.Discover(root);
            Assert.Equal(2, found.Count);
            Assert.Contains(found, p => p.Id == sourceId.ToLowerInvariant() && p.HasIni);
            GameProfiles.CopyIni(Path.Combine(sourceDir, "GameSettings.ini"), targetDir);
            Assert.Contains("Brightness=50", File.ReadAllText(Path.Combine(targetDir, "GameSettings.ini")));
            Assert.NotEmpty(Directory.GetFiles(targetDir, "GameSettings.ini.bak-*"));
            Assert.True(GameProfiles.IsInsideRoot(root, targetDir));
            Assert.False(GameProfiles.IsInsideRoot(root, Path.GetTempPath()));
            Assert.Equal("jumpmaster-", GameProfiles.ButtonLabel(" jumpmaster- ", null));
            Assert.Equal("Account", GameProfiles.ButtonLabel("  ", null));
            Assert.Equal("11111111…", GameProfiles.ButtonLabel(null, "11111111-1111-1111-1111-111111111111"));
            Assert.True(GameProfiles.TryUsername("mira.k", out var username));
            Assert.Equal("mira.k", username);
            Assert.False(GameProfiles.TryUsername("a", out _));
            Assert.False(GameProfiles.TryUsername("me@ubi.com", out _));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

public class RollbackTests
{
    static RankSample Sample(int? rp, int wins, int losses, int matches, params string[] ids) => new()
    {
        At = DateTimeOffset.Parse("2026-12-01T00:00:00Z"),
        Rp = rp,
        Wins = wins,
        Losses = losses,
        Matches = matches,
        LatestMatchId = ids.FirstOrDefault(),
        RecentMatchIds = [.. ids],
    };

    [Fact]
    public void A_new_win_is_not_a_rollback()
    {
        var signal = RollbackDetect.Compare(Sample(3200, 10, 8, 18, "a"), Sample(3240, 11, 8, 19, "b", "a"));
        Assert.Null(signal);
    }

    [Fact]
    public void Rp_restored_without_a_new_match_is_a_rollback()
    {
        var signal = RollbackDetect.Compare(Sample(3200, 10, 8, 18, "a"), Sample(3275, 10, 8, 18, "a"));
        Assert.NotNull(signal);
        Assert.Equal(75, signal!.RpDelta);
        Assert.Empty(signal.MissingMatchIds);
    }

    [Fact]
    public void A_missing_match_and_a_reversed_loss_is_a_rollback()
    {
        var signal = RollbackDetect.Compare(Sample(3100, 10, 9, 19, "b", "a"), Sample(3148, 10, 8, 18, "a"));
        Assert.NotNull(signal);
        Assert.Contains("b", signal!.MissingMatchIds);
        Assert.Equal(-1, signal.LossesDelta);
        Assert.Equal(48, signal.RpDelta);
    }

    [Fact]
    public void Confirmed_when_one_banned_player_is_on_a_complete_api_roster_that_disappeared()
    {
        var signal = RollbackDetect.Compare(Sample(3100, 10, 9, 19, "b"), Sample(3148, 10, 8, 18))!;
        var roster = new StoredRoster
        {
            MatchKey = "b",
            Map = "Bank",
            Playlist = "Ranked",
            Score = "7-5",
            Source = "api",
            Complete = true,
            PlayedAt = DateTimeOffset.Parse("2026-12-12T18:00:00Z"),
            Players = [new RosterPlayer { Name = "me", Self = true }, new RosterPlayer { Name = "mira.k", ProfileId = "p-mira" }],
        };
        var finding = RollbackExplain.Explain(signal, [roster], [new BanSnapshot { Name = "mira.k", ProfileId = "p-mira", UbisoftBanned = true }]);
        Assert.Equal(AttributionCertainty.Confirmed, finding.Certainty);
        Assert.Contains("mira.k", finding.Headline);
        Assert.Contains("Bank", finding.Headline);
        Assert.Equal("p-mira", finding.PlayerId);
    }

    [Fact]
    public void Incomplete_roster_is_labeled_likely()
    {
        var signal = RollbackDetect.Compare(Sample(3100, 10, 9, 19, "b"), Sample(3148, 10, 8, 18))!;
        var roster = new StoredRoster
        {
            MatchKey = "b",
            Map = "Bank",
            Source = "ocr",
            Complete = false,
            PlayedAt = DateTimeOffset.Parse("2026-12-12T18:00:00Z"),
            Players = [new RosterPlayer { Name = "mira.k", ProfileId = "p-mira" }],
        };
        var finding = RollbackExplain.Explain(signal, [roster], [new BanSnapshot { Name = "mira.k", ProfileId = "p-mira", ReputationListed = true }]);
        Assert.Equal(AttributionCertainty.Likely, finding.Certainty);
        Assert.StartsWith("Likely", finding.Headline);
    }

    [Fact]
    public void No_banned_account_stays_unknown()
    {
        var signal = RollbackDetect.Compare(Sample(3000, 4, 4, 8, "a"), Sample(3040, 4, 4, 8, "a"))!;
        var finding = RollbackExplain.Explain(signal, [], []);
        Assert.Equal(AttributionCertainty.Unknown, finding.Certainty);
        Assert.Contains("No stored roster", finding.Headline);
    }

    [Fact]
    public void Avatar_url_uses_the_profile_id()
    {
        var url = AvatarUrls.ForProfile("0b95544b-0228-49a7-b338-6d15cfbc3d6a");
        Assert.Equal("https://ubisoft-avatars.akamaized.net/0b95544b-0228-49a7-b338-6d15cfbc3d6a/default_146_146.png", url);
        Assert.Null(AvatarUrls.ForProfile("not-a-guid"));
    }

    [Fact]
    public void Absence_of_a_reputation_entry_is_not_called_clean()
    {
        Assert.Equal("No active Ubisoft ban", BanLabels.Profile(new BanInfo()));
        Assert.Equal("", BanLabels.Row(false, false));
        Assert.Equal("Rep", BanLabels.Row(false, true));
    }
}

public class HistoryTests
{
    [Fact]
    public void Snapshots_are_stored_locally()
    {
        var path = Path.Combine(Path.GetTempPath(), "siegeslim-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(path);
        store.Remember("p1", new PlayerHeader
        {
            ProfileId = "p1",
            Username = "Me",
            Level = 40,
            Flex = new RankChip { Slug = "gold", Name = "Gold", Rp = 3000 },
            Ranked = new RateLine { Kd = 1.2, Wr = 55, Matches = 10 },
        });
        var rows = store.History("p1");
        Assert.Single(rows);
        Assert.Equal(3000, rows[0].RankPoints);
        Assert.Equal(1.2, rows[0].Kd);
    }
}

public class StatsCcHistoryTests
{
    const string Jump = "11111111-1111-1111-1111-111111111111";
    const string Bleed = "22222222-2222-2222-2222-222222222222";
    const string Mira = "44444444-4444-4444-4444-444444444444";
    const string Match = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1";

    [Fact]
    public void Old_username_stays_on_the_profile_id()
    {
        var parsed = StatsCcHistory.TryParse(Sample(Jump, "jumpmaster-", "SincereJoya", Match, team: 1), "ignored.json");
        Assert.NotNull(parsed);
        Assert.Equal(Jump, parsed!.OwnerId);
        Assert.Equal("Bank", parsed.Roster.Map);
        Assert.Equal("Ranked", parsed.Roster.Playlist);
        Assert.Equal("7-4", parsed.Roster.Score);
        Assert.Equal(Match, parsed.Roster.MatchKey);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 22, 40, 34, 653, TimeSpan.Zero), parsed.Roster.PlayedAt);
        var self = Assert.Single(parsed.Roster.Players, p => p.Self);
        Assert.Equal(Jump, self.ProfileId);
        Assert.Equal("SincereJoya", self.Name);
        Assert.Equal(1, self.Team);
        var enemy = Assert.Single(parsed.Roster.Players, p => !p.Self);
        Assert.Equal(Mira, enemy.ProfileId);
        Assert.Equal(0, enemy.Team);
    }

    [Fact]
    public void Filename_supplies_the_date_and_match_id()
    {
        var json = """
        {
          "localProfile": { "id": "11111111-1111-1111-1111-111111111111", "username": "jumpmaster-" },
          "match": { "map": { "name": { "value": "Club House" } }, "playlist": "ranked" },
          "players": [ { "profileId": "11111111-1111-1111-1111-111111111111", "username": "jumpmaster-", "team": "0" } ]
        }
        """;
        var parsed = StatsCcHistory.TryParse(json, "2026-03-27T01--02--03.000Z__bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2.json");
        Assert.NotNull(parsed);
        Assert.Equal("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2", parsed!.Roster.MatchKey);
        Assert.Equal("Club House", parsed.Roster.Map);
        Assert.Equal(new DateTimeOffset(2026, 3, 27, 1, 2, 3, TimeSpan.Zero), parsed.Roster.PlayedAt);
    }

    [Fact]
    public void Malformed_empty_and_duplicate_files_are_skipped()
    {
        var dir = Path.Combine(Path.GetTempPath(), "siegeslim-hist-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "siege.db");
        try
        {
            File.WriteAllText(Path.Combine(dir, "2026-12-16T22--40--34.653Z__" + Match + ".json"), Sample(Jump, "jumpmaster-", "SincereJoya", Match, team: 1));
            File.WriteAllText(Path.Combine(dir, "again.json"), Sample(Jump, "SincereJoya", "jumpmaster-", Match, team: 1, extra: false));
            File.WriteAllText(Path.Combine(dir, "bleed.json"), Sample(Bleed, "bleedchan", "bleedchan", "cccccccc-cccc-cccc-cccc-ccccccccccc3", team: 0));
            File.WriteAllText(Path.Combine(dir, "empty.json"), "");
            File.WriteAllText(Path.Combine(dir, "broken.json"), "{");
            File.WriteAllText(Path.Combine(dir, "nobody.json"), """{"status":"ended","localProfile":{"username":"jumpmaster-"}}""");
            using (var store = new LocalStore(db))
            {
                var result = StatsCcHistory.ImportFolder(dir, store);
                Assert.Equal(6, result.Files);
                Assert.Equal(2, result.Imported);
                Assert.Equal(1, result.Duplicates);
                Assert.Equal(3, result.Skipped);
                Assert.Equal(2, result.Accounts);
                Assert.Contains("Nothing was uploaded", result.Summary());
                var jump = store.Rosters(Jump);
                Assert.Single(jump);
                Assert.Equal("statscc", jump[0].Source);
                Assert.Equal("SincereJoya", jump[0].Players.Single(p => p.Self).Name);
                Assert.Single(store.Rosters(Bleed));
                Assert.Empty(store.Rosters("SincereJoya"));
                Assert.Empty(store.Rosters("jumpmaster-"));
            }
            using (var store = new LocalStore(db))
            {
                var again = StatsCcHistory.ImportFolder(dir, store);
                Assert.Equal(0, again.Imported);
                Assert.Equal(3, again.Duplicates);
                Assert.Single(store.Rosters(Jump));
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Imported_roster_can_name_a_banned_opponent_without_calling_it_confirmed()
    {
        var roster = StatsCcHistory.TryParse(Sample(Jump, "jumpmaster-", "jumpmaster-", Match, team: 0, full: true), "x.json")!.Roster;
        Assert.True(roster.Complete);
        var signal = new RollbackSignal
        {
            RpDelta = 48,
            MissingMatchIds = [Match],
            Reason = "A ranked match disappeared from the recent history SiegeMaster had stored.",
        };
        var bans = new List<BanSnapshot> { new() { ProfileId = Mira, Name = "mira.k", UbisoftBanned = true } };
        var finding = RollbackExplain.Explain(signal, [roster], bans);
        Assert.Equal(AttributionCertainty.Likely, finding.Certainty);
        Assert.Equal(Mira, finding.PlayerId);
        Assert.Contains("mira.k", finding.Headline);
    }

    static string Sample(string owner, string profileName, string playerName, string match, int team, bool extra = true, bool full = false)
    {
        var players = new List<string>
        {
            $$"""{ "profileId": "{{owner}}", "username": "{{playerName}}", "team": {{team}} }""",
        };
        if (extra)
            players.Add($$"""{ "profileId": "{{Mira}}", "username": "mira.k", "team": {{(team == 0 ? 1 : 0)}} }""");
        if (full)
        {
            for (var i = 0; i < 8; i++)
                players.Add($$"""{ "profileId": "55555555-5555-5555-5555-55555555555{{i}}", "username": "p{{i}}", "team": {{i % 2}} }""");
        }
        return $$"""
        {
          "status": "ended",
          "localProfileId": "{{owner}}",
          "localProfile": {
            "id": "{{owner}}",
            "username": "{{profileName}}",
            "platform": "uplay",
            "level": 200,
            "username_history": ["SincereJoya", "{{profileName}}"]
          },
          "startedQueuingAt": "2026-12-16T22:30:00.000Z",
          "match": {
            "id": "{{match}}",
            "map": "bank",
            "playlist": "ranked",
            "scores": [4, 7],
            "ended_at": "2026-12-16T22:40:34.653Z"
          },
          "players": [ {{string.Join(", ", players)}} ],
          "activeOperatorBans": [],
          "overlayProfiles": {},
          "squadIds": []
        }
        """;
    }
}

public class ProfileNameTests
{
    const string Jump = "da282ee4-f1d0-4525-946e-99b1cf4811ee";
    const string Bleed = "c9261399-d33d-463a-866b-bd61e488a62b";

    [Fact]
    public void Unknown_profile_hides_the_full_id()
    {
        Assert.Equal("Unknown profile (da28…11ee)", ProfileNames.UnknownLabel(Jump));
        Assert.Equal("jumpmaster-", ProfileNames.Display(Jump, "jumpmaster-"));
        Assert.Equal("Unknown profile (da28…11ee)", ProfileNames.Display(Jump, "not a name"));
    }

    [Fact]
    public void First_known_name_wins_and_stats_cc_json_maps_both_players()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Assert.True(ProfileNames.Add(names, Jump, "jumpmaster-"));
        Assert.False(ProfileNames.Add(names, Jump, "bleedchan"));
        Assert.Equal("jumpmaster-", names[Jump]);

        ProfileNames.CollectStatsCcJson($$"""
        {
          "localProfile": { "id": "{{Jump}}", "username": "other" },
          "players": [ { "profileId": "{{Bleed}}", "username": "bleedchan" } ]
        }
        """, names);
        Assert.Equal("jumpmaster-", names[Jump]);
        Assert.Equal("bleedchan", names[Bleed]);
    }

    [Fact]
    public void Local_files_map_ids_to_names_and_the_cache_remembers_them()
    {
        var root = Path.Combine(Path.GetTempPath(), "siege-names-" + Guid.NewGuid().ToString("N"));
        var stats = Path.Combine(root, "stats");
        var launcher = Path.Combine(root, "launcher");
        Directory.CreateDirectory(stats);
        Directory.CreateDirectory(launcher);
        File.WriteAllText(Path.Combine(stats, "match.json"), $$"""
        { "localProfile": { "id": "{{Jump}}", "username": "jumpmaster-" } }
        """);
        File.WriteAllText(Path.Combine(launcher, "users.dat"),
            "{\"userId\":\"" + Bleed + "\",\"nameOnPlatform\":\"bleedchan\"}");
        var db = Path.Combine(root, "siege.db");
        try
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ProfileNames.CollectStatsCcFolder(stats, names);
            ProfileNames.CollectLauncher(launcher, names);
            Assert.Equal("jumpmaster-", names[Jump]);
            Assert.Equal("bleedchan", names[Bleed]);

            using var store = new LocalStore(db);
            ProfileNames.Save(store, names);
            var loaded = ProfileNames.Load(store);
            Assert.Equal("jumpmaster-", loaded[Jump]);
            Assert.Equal("bleedchan", loaded[Bleed]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Users_dat_pairs_a_guid_with_the_following_name()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        ProfileNames.CollectText(Jump + " jumpmaster-", names, loose: true);
        Assert.Equal("jumpmaster-", names[Jump]);
    }
}

public class UbiLoginTests
{
    [Fact]
    public void Failure_messages_do_not_ask_for_a_code()
    {
        Assert.Equal("Invalid credentials (HTTP 401, error 1100)",
            UbiClient.LoginFailureMessage(401, """{"message":"Invalid credentials","errorCode":1100}"""));
        Assert.Equal("Malformed request (HTTP 400, error 10)",
            UbiClient.LoginFailureMessage(400, """{"message":"Malformed request","errorCode":10}"""));
        var captcha = UbiClient.LoginFailureMessage(403, """{"message":"Captcha required","errorCode":1200}""");
        Assert.Contains("captcha", captcha, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("HTTP 403", captcha);
        var refused = UbiClient.LoginFailureMessage(403, """{"message":"Forbidden","errorCode":1}""");
        Assert.Equal("Forbidden (HTTP 403, error 1)", refused);
        Assert.Contains("Too many requests", UbiClient.LoginFailureMessage(429, ""));
    }

    [Fact]
    public void Connect_pc_client_ids_replace_the_blocked_web_app()
    {
        Assert.Equal("f68a4bb5-608a-4ff2-8123-be8ef797e0a6", UbiClient.MainAppId);
        Assert.Equal("UbiServices_SDK_2022.Release.39_PC64_ansi_static", UbiClient.SessionUserAgent);
        Assert.NotEqual("4391c956-8943-48eb-8859-07b0778f47b9", UbiClient.MainAppId);
    }

    [Fact]
    public async Task Step_one_with_a_ticket_and_no_session_asks_for_the_code()
    {
        var handler = new RecordingHandler(_ => JsonResponse("""
            {"ticket":null,"twoFactorAuthenticationTicket":"abc-ticket","sessionId":null,"codeGenerationPreference":"GoogleAuthenticator"}
            """));
        using var client = new UbiClient(handler);
        var session = await client.LoginAsync("player@example.com", "secret", CancellationToken.None);
        Assert.True(session.NeedsTwoFactor);
        Assert.Null(session.Ticket);
        Assert.Equal("abc-ticket", session.TwoFactorTicket);
        Assert.Equal("GoogleAuthenticator", session.CodePreference);
        Assert.Equal(UbiClient.SessionUserAgent, handler.Requests[0].Headers.UserAgent.ToString());
        var auth = handler.Requests[0].Headers.GetValues("Authorization").Single();
        Assert.StartsWith("Basic ", auth);
        Assert.Equal("uplay", handler.Requests[0].Headers.GetValues("Ubi-RequestedPlatformType").Single());
        Assert.Equal(UbiClient.MainAppId, handler.Requests[0].Headers.GetValues("Ubi-AppId").Single());
        Assert.Equal("f68a4bb5-608a-4ff2-8123-be8ef797e0a6", handler.Requests[0].Headers.GetValues("Ubi-AppId").Single());
    }

    [Fact]
    public async Task Step_two_sends_the_ticket_and_the_code()
    {
        var handler = new RecordingHandler(_ => JsonResponse("""
            {"ticket":"session-ticket","sessionId":"sid","rememberMeTicket":"remember-1","userId":"uid","nameOnPlatform":"jumpmaster-"}
            """));
        using var client = new UbiClient(handler);
        var session = await client.CompleteTwoFactorAsync("abc-ticket", "12 34-56", CancellationToken.None);
        Assert.False(session.NeedsTwoFactor);
        Assert.Equal("jumpmaster-", session.Name);
        Assert.Equal("session-ticket", session.Ticket);
        Assert.Equal("sid", session.SessionId);
        Assert.Equal("remember-1", session.RememberTicket);
        Assert.Equal("ubi_2fa_v1 t=abc-ticket", handler.Requests[0].Headers.GetValues("Authorization").Single());
        Assert.Equal("123456", handler.Requests[0].Headers.GetValues("Ubi-2faCode").Single());
        Assert.Equal(UbiClient.MainAppId, handler.Requests[0].Headers.GetValues("Ubi-AppId").Single());
        Assert.Equal(UbiClient.SessionUserAgent, handler.Requests[0].Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Invalid_two_factor_keeps_the_pending_ticket()
    {
        var calls = 0;
        var handler = new RecordingHandler(_ =>
        {
            calls++;
            if (calls == 1)
                return JsonResponse("""{"ticket":null,"twoFactorAuthenticationTicket":"abc-ticket","sessionId":null}""");
            return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("""{"message":"Invalid 2FA code","errorCode":1201}""", System.Text.Encoding.UTF8, "application/json"),
            };
        });
        using var client = new UbiClient(handler);
        var storePath = Path.Combine(Path.GetTempPath(), "siege-2fa-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(storePath);
        var data = new SiegeData(new StatsCcClient(() => null), client, store, new MemorySecretStore(), new ArenyzeClient(() => null));
        await data.SignInAsync("player@example.com", "secret", CancellationToken.None);
        Assert.True(data.NeedsTwoFactor);
        var ex = await Assert.ThrowsAsync<ApiException>(() => data.CompleteTwoFactorAsync("000000", CancellationToken.None));
        Assert.Contains("Invalid 2FA code", ex.Message);
        Assert.Contains("HTTP 401", ex.Message);
        Assert.True(data.NeedsTwoFactor);
    }

    [Fact]
    public async Task Remember_me_refresh_uses_rm_v1()
    {
        var handler = new RecordingHandler(_ => JsonResponse("""
            {"ticket":"fresh-ticket","sessionId":"sid-2","rememberMeTicket":"remember-2","userId":"uid","nameOnPlatform":"jumpmaster-"}
            """));
        using var client = new UbiClient(handler);
        var session = await client.RememberAsync("remember-1", CancellationToken.None);
        Assert.Equal("fresh-ticket", session.Ticket);
        Assert.Equal("rm_v1 t=remember-1", handler.Requests[0].Headers.GetValues("Authorization").Single());
        Assert.Equal(UbiClient.MainAppId, handler.Requests[0].Headers.GetValues("Ubi-AppId").Single());
        Assert.Equal(UbiClient.SessionUserAgent, handler.Requests[0].Headers.UserAgent.ToString());
    }

    static HttpResponseMessage JsonResponse(string json) =>
        new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    sealed class RecordingHandler : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public List<HttpRequestMessage> Requests { get; } = [];
        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var copy = new HttpRequestMessage(request.Method, request.RequestUri);
            foreach (var header in request.Headers)
                copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
            Requests.Add(copy);
            return Task.FromResult(_respond(request));
        }
    }
}

public class RankEmblemTests
{
    [Theory]
    [InlineData("Copper V", "copper-v")]
    [InlineData("Copper I", "copper-i")]
    [InlineData("Bronze IV", "bronze-iv")]
    [InlineData("Silver III", "silver-iii")]
    [InlineData("Gold II", "gold-ii")]
    [InlineData("Platinum I", "platinum-i")]
    [InlineData("Emerald V", "emerald-v")]
    [InlineData("Diamond I", "diamond-i")]
    [InlineData("Unranked", "unranked")]
    [InlineData("Legend", "legend")]
    [InlineData("Champion V", "champion-v")]
    [InlineData("Champion", "champion-i")]
    [InlineData("Legend IV", "legend")]
    public void Tier_and_division_pick_an_emblem(string label, string file)
    {
        var mark = RankEmblems.Parse(label);
        Assert.Equal(file, mark.File);
        Assert.Null(mark.Place);
    }

    [Theory]
    [InlineData("Champion #1", 1)]
    [InlineData("Champion #142", 142)]
    public void Champion_keeps_the_leaderboard_number(string label, int place)
    {
        var mark = RankEmblems.Parse(label);
        Assert.Equal("champion-i", mark.File);
        Assert.Equal(place, mark.Place);
    }

    [Fact]
    public void Legend_uses_the_single_crest_and_keeps_its_place()
    {
        var mark = RankEmblems.Parse("Legend II #8");
        Assert.Equal("legend", mark.File);
        Assert.Equal(8, mark.Place);
        Assert.Equal("#38D9D9", RankStyle.ColorFor("legend"));
    }

    [Fact]
    public void Every_tier_resolves_to_a_bundled_transparent_png()
    {
        Assert.Equal(42, RankEmblems.Files.Count);
        var dir = RankDirectory();
        foreach (var file in RankEmblems.Files)
        {
            var path = Path.Combine(dir, file + ".png");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 1500, file);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes[..4]);
            var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
            var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
            Assert.True(width >= 128 && height >= 128 && width == height, file);
            Assert.Equal(6, bytes[25]);
        }
    }

    static string RankDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "SiegeSlim", "Assets", "ranks");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Assets/ranks");
    }
}

public class MatchScanTests
{
    static DateTimeOffset T(int ms) => DateTimeOffset.UnixEpoch.AddMilliseconds(ms);

    static MatchScanController Ready(int foregroundMs = 1000)
    {
        var scan = new MatchScanController();
        scan.SetGameRunning(true);
        scan.ObserveMatch("Match-2026-12-17_01-00-00");
        var now = T(foregroundMs);
        scan.NoteModifiers(false, T(0));
        scan.NoteForeground(true, T(0));
        return scan;
    }

    [Fact]
    public void New_match_arms_one_tab_scan_and_a_second_tab_does_not()
    {
        var scan = Ready();
        Assert.Equal("In match — press Tab to scan", scan.Status);
        Assert.True(scan.TryConsumeTab(T(1000)));
        Assert.Equal("Match scanned", scan.Status);
        Assert.False(scan.TryConsumeTab(T(1500)));
    }

    [Fact]
    public void Manual_arm_scans_when_match_detection_missed()
    {
        var scan = new MatchScanController();
        scan.SetGameRunning(true);
        Assert.Equal("Siege running — waiting for match", scan.Status);
        scan.ArmNextTab();
        scan.NoteForeground(true, T(0));
        Assert.Equal("In match — press Tab to scan", scan.Status);
        Assert.True(scan.TryConsumeTab(T(800)));
        Assert.False(scan.TryConsumeTab(T(2000)));
    }

    [Fact]
    public void Alt_tab_and_a_fresh_foreground_never_scan()
    {
        var scan = new MatchScanController();
        scan.SetGameRunning(true);
        scan.ArmNextTab();
        var pressed = T(5000);
        scan.NoteForeground(true, pressed - TimeSpan.FromSeconds(5));
        scan.NoteModifiers(true, pressed);
        Assert.False(scan.TryConsumeTab(pressed));
        scan.NoteModifiers(false, pressed);
        Assert.False(scan.TryConsumeTab(pressed.AddMilliseconds(200)));
        scan.NoteForeground(false, pressed);
        scan.NoteForeground(true, pressed.AddMilliseconds(400));
        scan.NoteModifiers(false, pressed);
        Assert.False(scan.TryConsumeTab(pressed.AddMilliseconds(800)));
        Assert.True(scan.TryConsumeTab(pressed.AddMilliseconds(400 + 700)));
    }

    [Theory]
    [InlineData("lifetime", "lifetime")]
    [InlineData("match", "match")]
    [InlineData("MATCH", "match")]
    [InlineData("", "lifetime")]
    public void Live_stats_mode_is_lifetime_or_this_match(string raw, string mode) =>
        Assert.Equal(mode, LiveStatsMode.Normalize(raw));

    [Fact]
    public void Idle_until_siege_is_running()
    {
        var scan = new MatchScanController();
        Assert.Equal("Idle", scan.Status);
        scan.SetAutoScan(false);
        scan.ObserveMatch("Match-2026-12-17_01-00-00");
        Assert.False(scan.Armed);
    }
}

public class PlatformSwitchTests
{
    [Theory]
    [InlineData("pc", "pc", "PC")]
    [InlineData("Xbox", "xbl", "Xbox")]
    [InlineData("PS5", "psn", "PSN")]
    [InlineData("uplay", "pc", "PC")]
    public void Platform_names_map_to_stats_cc_slugs(string raw, string key, string label)
    {
        Assert.Equal(key, GamePlatforms.Normalize(raw));
        Assert.Equal(label, GamePlatforms.Label(raw));
        Assert.Contains("linked", GamePlatforms.Missing(raw));
    }
}

public class MatchHistoryTests
{
    [Fact]
    public void Match_links_fall_back_to_the_profile_without_an_id()
    {
        Assert.Equal("https://stats.cc/siege/matches/match-bank-441", StatsCcLinks.Match("match-bank-441"));
        Assert.Equal("https://stats.cc/siege/matches/match-bank-441", StatsCcLinks.ForMatch("match-bank-441", "jumpmaster-", "sample"));
        Assert.Equal("https://stats.cc/siege/jumpmaster-/sample", StatsCcLinks.ForMatch("", "jumpmaster-", "sample"));
        Assert.Equal("+28 RP", StatsCcLinks.Rp(28));
        Assert.Equal("-19 RP", StatsCcLinks.Rp(-19));
    }

    [Fact]
    public void Expanding_one_match_closes_the_other_and_keeps_the_scoreboard()
    {
        var open = new HistoryMatch
        {
            Id = "m1",
            StatsUrl = StatsCcLinks.ForMatch("m1", "a", "b"),
            TeamA = [new(), new(), new(), new(), new()],
            TeamB = [new(), new(), new(), new(), new()],
        };
        var other = new HistoryMatch { StatsUrl = StatsCcLinks.ForMatch(null, "jump", "id") };
        var rows = new List<HistoryMatch> { open, other };
        HistoryMatch.Toggle(rows, open);
        Assert.True(open.Expanded);
        Assert.Equal(10, open.TeamA.Count + open.TeamB.Count);
        Assert.StartsWith("https://stats.cc/siege/matches/", open.StatsUrl);
        HistoryMatch.Toggle(rows, other);
        Assert.False(open.Expanded);
        Assert.True(other.Expanded);
        Assert.Equal("https://stats.cc/siege/jump/id", other.StatsUrl);
    }
}

public class ProfileGraphTests
{
    static DateTimeOffset Now => new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    static GraphSample Sample(int days, string season, double rp, double kd) => new()
    {
        At = Now.AddDays(-days), Season = season, Rp = rp, Kd = kd,
        HasRp = true, HasKd = true,
    };

    [Fact]
    public void Graph_filters_metric_timeframe_and_season()
    {
        var samples = new[]
        {
            Sample(1, "High Stakes", 5400, 1.5),
            Sample(6, "High Stakes", 5200, 1.2),
            Sample(20, "Daybreak", 4700, 1.1),
            Sample(40, "Deadly Omen", 4400, 1.0),
            Sample(400, "Heavy Mettle", 2900, 0.9),
        };
        var week = ProfileGraph.Filter(samples, "rp", "7d", "All Seasons", Now);
        Assert.Equal(2, week.Count);
        Assert.Equal(5400, week[^1].Value);
        var monthKd = ProfileGraph.Filter(samples, "kd", "30d", "Daybreak", Now);
        Assert.Single(monthKd);
        Assert.Equal(1.1, monthKd[0].Value);
        var season = ProfileGraph.Filter(samples, "rp", "season", "Deadly Omen", Now);
        Assert.Single(season);
        Assert.Equal(4400, season[0].Value);
        var year = ProfileGraph.Filter(samples, "matches", "1y", "All Seasons", Now);
        Assert.Empty(year);
        Assert.Contains("Δ", ProfileGraph.Readout(week, "rp"));
        Assert.Contains("High Stakes", ProfileGraph.SeasonChoices(samples));
        Assert.Contains("All Seasons", ProfileGraph.SeasonChoices(samples));
    }
}

public class StatsCacheTests
{
    sealed class SlowHandler : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            await Task.Delay(40, cancellationToken);
            return Json("""{"shared":true}""");
        }
    }

    sealed class CountingHandler : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public int Calls { get; private set; }
        public CountingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_respond(request));
        }
    }

    static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK, TimeSpan? retry = null)
    {
        var response = new HttpResponseMessage(code) { Content = new StringContent(body) };
        if (retry is not null) response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(retry.Value);
        return response;
    }

    [Fact]
    public async Task Repeated_browses_reuse_the_cache()
    {
        var handler = new CountingHandler(_ => Json("""{"ok":true}"""));
        using var client = new StatsCcClient(() => "key", handler) { };
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        for (var i = 0; i < 20; i++)
        {
            await client.GetConfigAsync(CancellationToken.None);
            await client.ProfileAsync("profile-1", CancellationToken.None);
            await client.MatchesAsync("profile-1", null, null, null, 20, CancellationToken.None);
            await client.OperatorsAsync("profile-1", null, null, null, CancellationToken.None);
            await client.MapsAsync("profile-1", null, null, CancellationToken.None);
        }
        Assert.Equal(5, handler.Calls);
    }

    [Fact]
    public async Task Concurrent_reads_share_one_request()
    {
        var handler = new SlowHandler();
        using var client = new StatsCcClient(() => "key", handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var first = client.ProfileAsync("same", CancellationToken.None);
        var second = client.ProfileAsync("same", CancellationToken.None);
        await Task.WhenAll(first, second);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task A_429_serves_stale_data_and_then_stops()
    {
        var calls = 0;
        var handler = new CountingHandler(_ =>
        {
            calls++;
            return calls == 1
                ? Json("""{"players":[]}""")
                : Json("""{"message":"Too many requests"}""", HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(20));
        });
        var dir = Path.Combine(Path.GetTempPath(), "siege-cache-" + Guid.NewGuid().ToString("N"));
        using var client = new StatsCcClient(() => "key", handler, dir);
        var now = DateTimeOffset.UtcNow;
        client.Cache.Clock = () => now;
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var first = await client.ProfileAsync("p", CancellationToken.None);
        now = now.AddHours(1);
        var second = await client.ProfileAsync("p", CancellationToken.None);
        var third = await client.ProfileAsync("p", CancellationToken.None);
        Assert.Equal(first, second);
        Assert.Equal(first, third);
        Assert.Equal(2, handler.Calls);
        Assert.Contains("retry in 20s", client.Notice);
        Directory.Delete(dir, true);
    }
}

public class SkinMathTests
{
    [Theory]
    [InlineData(0, 255, 0, 0)]
    [InlineData(120, 0, 255, 0)]
    [InlineData(240, 0, 0, 255)]
    public void Pure_hues_land_on_the_primary(double hue, byte r, byte g, byte b)
    {
        var color = SkinMath.Hsl(hue, 1, 0.5);
        Assert.Equal(r, color.R);
        Assert.Equal(g, color.G);
        Assert.Equal(b, color.B);
    }

    [Fact]
    public void Violet_accent_stays_in_the_purple_family()
    {
        var color = SkinMath.Hsl(270, 0.78, 0.55);
        Assert.True(color.B > color.R && color.R > color.G);
    }
}

public class MapThumbnailTests
{
    [Theory]
    [InlineData("Bank", "bank")]
    [InlineData("Border", "border")]
    [InlineData("Chalet", "chalet")]
    [InlineData("Clubhouse", "clubhouse")]
    [InlineData("club-house", "clubhouse")]
    [InlineData("Coastline", "coastline")]
    [InlineData("Consulate", "consulate")]
    [InlineData("Emerald Plains", "emerald")]
    [InlineData("Favela", "favela")]
    [InlineData("Fortress", "fortress")]
    [InlineData("Hereford Base", "hereford")]
    [InlineData("House", "house")]
    [InlineData("Kafe Dostoyevsky", "kafe")]
    [InlineData("Kanal", "kanal")]
    [InlineData("Lair", "lair")]
    [InlineData("Nighthaven Labs", "nighthaven")]
    [InlineData("Oregon", "oregon")]
    [InlineData("Outback", "outback")]
    [InlineData("Presidential Plane", "plane")]
    [InlineData("Skyscraper", "skyscraper")]
    [InlineData("Stadium Bravo", "stadium")]
    [InlineData("Theme Park", "themepark")]
    [InlineData("Tower", "tower")]
    [InlineData("Villa", "villa")]
    [InlineData("Yacht", "yacht")]
    public void Every_listed_map_has_a_thumbnail_key(string name, string key) =>
        Assert.Equal(key, MapThumbnails.Key(name));

    [Fact]
    public void Unknown_map_has_no_thumbnail() =>
        Assert.Null(MapThumbnails.Key("Bartlett U."));
}

public class MotionPolicyTests
{
    [Fact]
    public void Motion_stops_for_reduce_motion_inactive_window_or_siege_in_front()
    {
        Assert.True(MotionPolicy.Allow(false, true, false));
        Assert.False(MotionPolicy.Allow(true, true, false));
        Assert.False(MotionPolicy.Allow(false, false, false));
        Assert.False(MotionPolicy.Allow(false, true, true));
        Assert.False(new AppPreferences().ReduceMotion);
    }
}

public class UbisoftBackendTests
{
    const string NamesJson = """
        {"profiles":[
          {"profileId":"p1","userId":"u1","nameOnPlatform":"Alpha","platformType":"uplay"},
          {"profileId":"p2","userId":"u2","nameOnPlatform":"Bravo","platformType":"uplay"}
        ]}
        """;

    static string SkillJson(params string[] ids)
    {
        var profiles = string.Join(",", ids.Select((id, i) =>
            "{\"profile\":{\"board_id\":\"ranked\",\"id\":\"" + id + "\",\"max_rank\":31,\"max_rank_points\":4100,\"platform_family\":\"pc\",\"rank\":" + (21 + (i % 3)) + ",\"rank_points\":" + (3035 + i) + ",\"season_id\":44,\"top_rank_position\":0}," +
            "\"season_statistics\":{\"deaths\":10,\"kills\":15,\"match_outcomes\":{\"abandons\":1,\"losses\":4,\"wins\":6}}}"));
        var solo = string.Join(",", ids.Select(id =>
            "{\"profile\":{\"board_id\":\"ranked_solo\",\"id\":\"" + id + "\",\"max_rank\":18,\"max_rank_points\":2800,\"platform_family\":\"pc\",\"rank\":18,\"rank_points\":2745,\"season_id\":44,\"top_rank_position\":0}," +
            "\"season_statistics\":{\"deaths\":8,\"kills\":9,\"match_outcomes\":{\"abandons\":0,\"losses\":2,\"wins\":3}}}"));
        var console = string.Join(",", ids.Select(id =>
            "{\"profile\":{\"board_id\":\"ranked\",\"id\":\"" + id + "\",\"max_rank\":20,\"max_rank_points\":2900,\"platform_family\":\"console\",\"rank\":16,\"rank_points\":2500,\"season_id\":44,\"top_rank_position\":0}," +
            "\"season_statistics\":{\"deaths\":5,\"kills\":5,\"match_outcomes\":{\"abandons\":0,\"losses\":1,\"wins\":1}}}"));
        return $$"""
            {"platform_families_full_profiles":[
              {"platform_family":"pc","board_ids_full_profiles":[
                {"board_id":"ranked","full_profiles":[{{profiles}}]},
                {"board_id":"ranked_solo","full_profiles":[{{solo}}]}
              ]},
              {"platform_family":"console","board_ids_full_profiles":[
                {"board_id":"ranked","full_profiles":[{{console}}]}
              ]}
            ]}
            """;
    }

    [Fact]
    public void Ranked_3_ids_and_champion_rp_map_to_emblem_names()
    {
        Assert.Equal("unranked", UbiRanks.Slug(0, 0));
        Assert.Equal("Copper V", UbiRanks.Chip(1, 1000).Name);
        Assert.Equal("Platinum V", UbiRanks.Chip(21, 3035).Name);
        Assert.Equal("Diamond I", UbiRanks.Chip(35, 4490).Name);
        Assert.Equal("Champion V", UbiRanks.Chip(36, 4500).Name);
        Assert.Equal("Champion I", UbiRanks.Chip(36, 4900).Name);
        Assert.Equal("Champion II", UbiRanks.Chip(39, 4800).Name);
        Assert.Contains("#12", UbiRanks.Chip(40, 5000, 12).Name);
    }

    [Fact]
    public void Batched_names_and_ten_player_skill_parse_pc_and_console()
    {
        var names = UbiSkillParser.Profiles(NamesJson);
        Assert.Equal(2, names.Count);
        Assert.Equal("p1", names[0].ProfileId);
        var ids = Enumerable.Range(1, 10).Select(i => "p" + i).ToArray();
        var boards = UbiSkillParser.FullProfiles(SkillJson(ids));
        Assert.Equal(10, boards.Count(b => b.BoardId == "ranked" && b.PlatformFamily == "pc"));
        var header = UbiSkillParser.Header(names[0], boards, level: 200, hs: 0.42);
        Assert.Equal("Platinum V", header.Flex?.Name);
        Assert.Equal(3035, header.Flex?.Rp);
        Assert.Equal("Diamond V", header.MaxFlex?.Name);
        Assert.Equal(15, header.Ranked?.Kills);
        Assert.Equal(6, header.Ranked?.Wins);
        Assert.Equal(4, header.Ranked?.Losses);
        Assert.Equal("Gold III", header.Solo?.Name);
        Assert.Equal(200, header.Level);
        var console = boards.First(b => b.ProfileId == "p1" && b.PlatformFamily == "console");
        Assert.Equal(2500, console.RankPoints);
        Assert.Equal(16, console.Rank);
    }

    [Fact]
    public void Archived_profile_keeps_past_season_ranks()
    {
        var json = """
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[
                {"profile":{"id":"p1","rank":28,"rank_points":3700,"max_rank":30,"max_rank_points":3900,"season_id":42,"top_rank_position":0},
                 "season_statistics":{"kills":20,"deaths":10,"match_outcomes":{"wins":8,"losses":3,"abandons":0}}}
              ]}
            ]}]}
            """;
        var archived = UbiSkillParser.Archived(json);
        var rows = UbiSkillParser.Seasons("p1", archived, null, null);
        Assert.Single(rows);
        Assert.Equal("42", rows[0].Season);
        Assert.Equal("Emerald III", rows[0].Flex?.Name);
        Assert.Equal(3700, rows[0].Flex?.Rp);
    }

    [Fact]
    public async Task Names_lookup_batches_ten_players_in_one_call_and_reuses_cache()
    {
        var handler = new RouteHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal)) return NamesJson;
            if (path.Contains("full_profiles", StringComparison.Ordinal)) return SkillJson("p1", "p2");
            return "{}";
        });
        using var client = new UbiClient(handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var session = new UbiSession { AppId = "4391c956-8943-48eb-8859-07b0778f47b9", Ticket = "ticket", SessionId = "sid", Expiration = DateTimeOffset.UtcNow.AddHours(2) };
        var names = Enumerable.Range(1, 10).Select(i => "Player" + i).ToList();
        var first = await client.LookupNamesAsync(session, names, "uplay", CancellationToken.None);
        var second = await client.LookupNamesAsync(session, names, "uplay", CancellationToken.None);
        Assert.Equal(2, first.Count);
        Assert.Equal(first.Count, second.Count);
        Assert.Equal(1, handler.Calls.Count(c => c.Contains("namesOnPlatform", StringComparison.Ordinal)));
        Assert.Contains("namesOnPlatform=Player1", handler.Calls[0]);
        Assert.Contains("Player10", handler.Calls[0]);
        Assert.Contains("platformType=uplay", handler.Calls[0]);
        Assert.Equal(UbiClient.MainAppId, handler.Requests[0].Headers.GetValues("Ubi-AppId").Single());
        Assert.Equal(UbiClient.SessionUserAgent, handler.Requests[0].Headers.UserAgent.ToString());
        var boards = await client.FullProfilesAsync(session, ["p1", "p2"], CancellationToken.None);
        await client.FullProfilesAsync(session, ["p1", "p2"], CancellationToken.None);
        Assert.Equal(1, handler.Calls.Count(c => c.Contains("full_profiles", StringComparison.Ordinal)));
        Assert.Contains("profile_ids=p1,p2", handler.Calls.First(c => c.Contains("full_profiles", StringComparison.Ordinal)));
        Assert.Contains("platform_families=console,pc", handler.Calls.First(c => c.Contains("full_profiles", StringComparison.Ordinal)));
        Assert.Equal(4, boards.Count(b => b.BoardId == "ranked"));
    }

    [Fact]
    public async Task Optional_summary_miss_does_not_throw()
    {
        var handler = new RouteHandler(_ => "{}", HttpStatusCode.Forbidden);
        using var client = new UbiClient(handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var session = new UbiSession { Ticket = "ticket", SessionId = "sid" };
        Assert.Equal(0, await client.LevelSafeAsync(session, "p1", CancellationToken.None));
        Assert.Null(await client.SummarySafeAsync(session, "p1", "pc", CancellationToken.None));
        Assert.Contains(handler.Requests, r => r.Headers.Contains("Expiration") || r.RequestUri!.AbsolutePath.Contains("public_profile"));
    }
}

public class ArenyzeBackendTests
{
    [Fact]
    public async Task Profile_request_sends_api_key_and_parses_rank_and_ban()
    {
        var body = """
            {"player":{"nameOnPlatform":"Beaulo","platformType":"uplay"},
             "stats":{"platform_families_full_profiles":[{"profile_id":"abc","platform_family":"pc","board_ids_full_profiles":[
               {"board_id":"ranked","full_profiles":[{"season_id":44,"profile":{"id":"abc","rank":21,"rank_points":3035,"max_rank":21,"max_rank_points":3063},
                 "season_statistics":{"kills":112,"deaths":101,"match_outcomes":{"wins":14,"losses":11,"abandons":0}}}]}
             ]}]},
             "account":{"level":312},
             "banned":{"isBanned":true}}
            """;
        var handler = new RouteHandler(_ => body, headers: new Dictionary<string, string>
        {
            ["X-RateLimit-Remaining"] = "12",
            ["X-Quota-Used"] = "40",
        });
        using var client = new ArenyzeClient(() => "secret-key", handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var json = await client.ProfileAsync("Beaulo", "uplay", CancellationToken.None);
        var again = await client.ProfileAsync("Beaulo", "uplay", CancellationToken.None);
        Assert.Equal(json, again);
        Assert.Single(handler.Calls);
        Assert.Equal("secret-key", handler.Requests[0].Headers.GetValues("api-key").Single());
        Assert.Equal(12, client.RateLimitRemaining);
        Assert.Equal(40, client.QuotaUsed);
        var header = ArenyzeParser.Profile(json);
        Assert.Equal("Beaulo", header?.Username);
        Assert.Equal("abc", header?.ProfileId);
        Assert.Equal(312, header?.Level);
        Assert.Equal(3035, header?.Flex?.Rp);
        Assert.True(header?.Bans.UbisoftActive);
        Assert.Equal(1.11, header?.Ranked?.Kd);
    }

    [Fact]
    public void Operators_and_leaderboard_parse()
    {
        var ops = ArenyzeParser.Operators("""
            {"operators":{"operators":[{"operator":"Twitch","side":"Attacker","roundsPlayed":47,"kd":1.08,"kills":38,"deaths":35}]}}
            """);
        Assert.Single(ops);
        Assert.Equal("attack", ops[0].Side);
        Assert.Equal(47, ops[0].Rounds);
        var board = ArenyzeParser.Leaderboard("""
            {"platform":"pc","page":1,"entries":[{"id":"player-id","kd":2.02,"matchesPlayed":179,"rankPoints":5032,"position":1}]}
            """);
        Assert.Equal(1, board.Rows[0].Position);
        Assert.Equal(5032, board.Rows[0].Rp);
        Assert.Equal(2.02, board.Rows[0].Kd);
    }

    [Fact]
    public async Task Rate_limit_honors_retry_after()
    {
        var handler = new RouteHandler(_ => "slow", HttpStatusCode.TooManyRequests, retryAfter: TimeSpan.FromSeconds(9));
        using var client = new ArenyzeClient(() => "k", handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var ex = await Assert.ThrowsAsync<ApiException>(() => client.ProfileAsync("A", "uplay", CancellationToken.None));
        Assert.Equal(429, ex.Status);
        Assert.Equal(TimeSpan.FromSeconds(9), ex.RetryAfter);
        Assert.Contains("Arenyze", client.Notice);
    }
}

public class DataSourceRoutingTests
{
    [Fact]
    public void Priority_is_ubisoft_then_arenyze_then_local_then_stats_cc()
    {
        Assert.Equal("ubi", DataSources.Primary(true, true, true, true));
        Assert.Equal("arenyze", DataSources.Primary(false, true, true, true));
        Assert.Equal("stats.cc", DataSources.Primary(false, false, true, true));
        Assert.Equal("local", DataSources.Primary(false, false, false, true));
        Assert.False(DataSources.UseStatsCc(false, true));
        Assert.True(DataSources.UseStatsCc(true, true));
        Assert.Contains("Arenyze", DataSources.Prompt);
    }

    [Fact]
    public async Task Default_lookup_does_not_call_stats_cc()
    {
        var statsHits = 0;
        var stats = new StatsCcClient(() => "stats-key", new RouteHandler(_ =>
        {
            statsHits++;
            return "{}";
        }));
        stats.Cache.Spacing = TimeSpan.Zero;
        stats.Cache.Wait = (_, _) => Task.CompletedTask;
        var ubiHandler = new RouteHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
                return """{"profiles":[{"profileId":"p1","userId":"u1","nameOnPlatform":"Alpha","platformType":"uplay"}]}""";
            if (path.Contains("full_profiles", StringComparison.Ordinal))
                return """
                    {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
                      {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3035,"max_rank":21,"max_rank_points":3063,"season_id":44,"top_rank_position":0},
                        "season_statistics":{"kills":10,"deaths":5,"match_outcomes":{"wins":3,"losses":1,"abandons":0}}}]}
                    ]}]}
                    """;
            return "{}";
        });
        var ubi = new UbiClient(ubiHandler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        ubi.Cache.Wait = (_, _) => Task.CompletedTask;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { StatsCcApiKey = "stats-key", UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        var db = Path.Combine(Path.GetTempPath(), "siege-route-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        var data = new SiegeData(stats, ubi, store, secrets, new ArenyzeClient(() => null));
        Assert.False(data.StatsCcFallback);
        var match = await data.LookupNamesAsync(["Alpha"], "manual", CancellationToken.None);
        Assert.Equal(0, statsHits);
        Assert.Contains(match.TeamA, row => row.Name == "Alpha" && row.Flex.Contains("Platinum"));
        Assert.Contains("Ubisoft Direct", match.StatusText);
        var offlineSecrets = new MemorySecretStore();
        offlineSecrets.Save(new SecretBlob { StatsCcApiKey = "stats-key" });
        var offline = new SiegeData(stats, new UbiClient(new RouteHandler(_ => "{}")), store, offlineSecrets, new ArenyzeClient(() => null));
        Assert.True(offline.NeedsSourcePrompt);
        await offline.LookupNamesAsync(["Alpha"], "manual", CancellationToken.None);
        Assert.Equal(0, statsHits);
    }
}

sealed class RouteHandler : HttpMessageHandler
{
    readonly Func<HttpRequestMessage, string> _body;
    readonly HttpStatusCode _status;
    readonly Dictionary<string, string>? _headers;
    readonly int? _failAfter;
    int _seen;

    public List<string> Calls { get; } = [];
    public List<HttpRequestMessage> Requests { get; } = [];

    public RouteHandler(Func<HttpRequestMessage, string> body, HttpStatusCode status = HttpStatusCode.OK, Dictionary<string, string>? headers = null, TimeSpan? retryAfter = null, int? failAfter = null)
    {
        _body = body;
        _status = status;
        _headers = headers;
        _failAfter = failAfter;
        RetryAfter = retryAfter;
    }

    public TimeSpan? RetryAfter { get; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _seen++;
        Calls.Add(request.RequestUri!.PathAndQuery);
        var copy = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers)
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        Requests.Add(copy);
        var fail = _failAfter is int n && _seen > n;
        var code = fail ? HttpStatusCode.TooManyRequests : _status;
        var response = new HttpResponseMessage(code)
        {
            Content = new StringContent(fail ? "slow" : _body(request), System.Text.Encoding.UTF8, "application/json"),
        };
        if (_headers is not null)
        {
            foreach (var kv in _headers)
                response.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        }
        if (fail || RetryAfter is not null)
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(RetryAfter ?? TimeSpan.FromSeconds(9));
        return Task.FromResult(response);
    }
}

public class LiveMatchFixTests
{
    [Fact]
    public void Full_profiles_fill_rank_matches_wr_and_kd_without_summary()
    {
        var boards = UbiSkillParser.FullProfiles("""
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3035,"max_rank":31,"max_rank_points":4100,"season_id":44,"top_rank_position":0},
                "season_statistics":{"kills":15,"deaths":10,"match_outcomes":{"wins":6,"losses":4,"abandons":1}}}]}
            ]}]}
            """);
        var header = UbiSkillParser.Header(new UbiProfileRef { ProfileId = "p1", Name = "Alpha", PlatformType = "uplay" }, boards);
        var row = StatsParser.RowFromProfile(header, "Alpha", false);
        Assert.Contains("Platinum V", row.Flex);
        Assert.Contains("3,035", row.Flex);
        Assert.Contains("Diamond V", row.MaxRank);
        Assert.Equal("11", row.Matches);
        Assert.Equal("60%", row.Wr);
        Assert.Equal("1.50", row.Kd);
        Assert.Equal("?", row.Level);
    }

    [Fact]
    public void Live_name_click_targets_the_clicked_player_not_the_signed_in_profile()
    {
        Assert.Equal("p-alpha", LiveProfileTarget.ProfileId("p-alpha", "self-profile"));
        Assert.NotEqual("self-profile", LiveProfileTarget.ProfileId("p-alpha", "self-profile"));
        Assert.Null(LiveProfileTarget.ProfileId("", "self-profile"));
        Assert.Equal("https://stats.cc/siege/Alpha/p-alpha", PlayerLinks.Stats("Alpha", "p-alpha"));
    }

    [Fact]
    public void Second_instance_does_not_take_the_lock()
    {
        var mutex = "SiegeMaster.Test." + Guid.NewGuid().ToString("N");
        var pipe = "SiegeMaster.TestPipe." + Guid.NewGuid().ToString("N");
        Assert.True(SingleInstance.TryAcquire(out var first, mutex, listen: false, pipe));
        Assert.False(SingleInstance.TryAcquire(out var second, mutex, listen: false, pipe));
        Assert.Null(second);
        first!.Dispose();
        Assert.True(SingleInstance.TryAcquire(out var again, mutex, listen: false, pipe));
        again!.Dispose();
    }

    [Fact]
    public void Name_change_is_flagged_when_the_same_profile_returns_under_a_new_name()
    {
        var path = Path.Combine(Path.GetTempPath(), "siege-notes-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new PlayerNotesStore(path);
        var seen = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
        store.RecordMatch("profile-1", "OldName", seen);
        Assert.False(store.Change("profile-1", "OldName").Changed);
        store.RecordMatch("profile-1", "NewName", seen.AddDays(3));
        var change = store.Change("profile-1", "NewName");
        Assert.True(change.Changed);
        Assert.Contains("OldName", change.Badge);
        Assert.Contains("OldName", change.Tip);
        Assert.Contains("NewName", change.Tip);
    }

    [Fact]
    public void Viewing_a_profile_does_not_create_a_name_change_badge()
    {
        var path = Path.Combine(Path.GetTempPath(), "siege-notes-view-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new PlayerNotesStore(path);
        store.Record("profile-2", "SearchName");
        store.Record("profile-2", "ProfileName");
        Assert.False(store.Change("profile-2", "ProfileName").Changed);
        store.RecordMatch("profile-2", "MatchName");
        var change = store.Change("profile-2", "LaterName");
        Assert.True(change.Changed);
        Assert.Contains("MatchName", change.Badge);
    }

    [Fact]
    public void Reactions_toggle_and_persist_by_profile_or_username()
    {
        var path = Path.Combine(Path.GetTempPath(), "siege-react-" + Guid.NewGuid().ToString("N") + ".json");
        var store = new PlayerNotesStore(path);
        store.Toggle("profile-9", "Alpha", "toxic");
        store.Toggle(null, "Bravo", "cracked");
        store.SetCustom("profile-9", "Alpha", "watch flank");
        Assert.Contains("toxic", store.Reactions("profile-9", "Alpha"));
        Assert.Contains("watch flank", store.Reactions("profile-9", null));
        store.Toggle("profile-9", "Alpha", "toxic");
        Assert.DoesNotContain("toxic", store.Reactions("profile-9", "Alpha"));
        var again = new PlayerNotesStore(path);
        Assert.Contains("cracked", again.Reactions(null, "Bravo"));
        Assert.Contains("watch flank", again.Reactions("profile-9", "Alpha"));
        again.Clear("profile-9", "Alpha");
        Assert.Empty(again.Reactions("profile-9", "Alpha"));
    }
}
