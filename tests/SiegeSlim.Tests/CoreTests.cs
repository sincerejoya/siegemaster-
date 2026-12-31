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
        Assert.Equal("https://stats.cc/siege", StatsCcLinks.Profile("jumpmaster-", "  "));
        Assert.Equal("https://stats.cc/siege", StatsCcLinks.BuildStatsCcUrl("jumpmaster-", null));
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
        Assert.True(scan.Scanning);
        Assert.False(scan.Scanned);
        Assert.Equal("Scanning…", scan.Status);
        Assert.False(scan.TryConsumeTab(T(1500)));
        scan.MarkScanned();
        Assert.Equal("Match scanned", scan.Status);
        Assert.False(scan.TryConsumeTab(T(1800)));
    }

    [Fact]
    public void Failed_tab_scan_stays_armed_for_the_next_press()
    {
        var scan = Ready();
        Assert.True(scan.TryConsumeTab(T(1000)));
        scan.FailScan();
        Assert.True(scan.Armed);
        Assert.False(scan.Scanned);
        Assert.Contains("hold Tab", scan.Status);
        Assert.True(scan.TryConsumeTab(T(1600)));
    }

    [Fact]
    public void Manual_arm_scans_when_match_detection_missed()
    {
        var scan = new MatchScanController();
        scan.SetGameRunning(true);
        Assert.Equal("Siege running — waiting for match", scan.Status);
        scan.ArmNextTab();
        scan.NoteForeground(true, T(0));
        Assert.Equal("Armed · Press Tab in Siege", scan.Status);
        Assert.True(scan.TryConsumeTab(T(800)));
        scan.MarkScanned();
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
        Assert.False(scan.TryConsumeTab(pressed.AddMilliseconds(400)));
        scan.NoteForeground(true, pressed.AddMilliseconds(400));
        scan.NoteModifiers(false, pressed);
        Assert.True(scan.TryConsumeTab(pressed.AddMilliseconds(800)));
        Assert.True(scan.Scanning);
        Assert.False(scan.Scanned);
    }

    [Fact]
    public void Replay_header_reads_players_teams_and_scores()
    {
        var raw = DissectHeader(
            ("worldid", "355496559878"),
            ("matchtype", "2"),
            ("teamscore0", "2"),
            ("teamscore1", "1"),
            ("id", "match-bank"),
            ("playerid", "1"),
            ("playername", "Alpha"),
            ("team", "0"),
            ("playerid", "2"),
            ("playername", "Bravo"),
            ("team", "1"),
            ("teamscore1", "1"));
        var lobby = MatchReplayParser.TryParse(raw);
        Assert.NotNull(lobby);
        Assert.Equal("Bank", lobby!.Map);
        Assert.Equal("Ranked", lobby.Playlist);
        Assert.Equal(2, lobby.TeamScore0);
        Assert.Equal(1, lobby.TeamScore1);
        Assert.Equal(["Alpha", "Bravo"], lobby.Players.Select(p => p.Username).ToArray());
        Assert.Equal(0, lobby.Players[0].TeamIndex);
        Assert.Equal(1, lobby.Players[1].TeamIndex);
    }

    static byte[] DissectHeader(params (string Key, string Value)[] pairs)
    {
        using var ms = new MemoryStream();
        ms.Write("dissect"u8);
        ms.Write(new byte[7]);
        ms.Write(new byte[7]);
        foreach (var (key, value) in pairs)
        {
            WriteHeaderString(ms, key);
            WriteHeaderString(ms, value);
        }
        return ms.ToArray();
    }

    static void WriteHeaderString(Stream stream, string value)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(value);
        stream.WriteByte((byte)bytes.Length);
        stream.Write(new byte[7]);
        stream.Write(bytes);
    }

    [Fact]
    public void Siege_process_names_include_vulkan_dx11_and_battleye()
    {
        Assert.True(MatchScanController.IsSiegeProcess("RainbowSix"));
        Assert.True(MatchScanController.IsSiegeProcess("RainbowSix_Vulkan"));
        Assert.True(MatchScanController.IsSiegeProcess("RainbowSix_DX11"));
        Assert.True(MatchScanController.IsSiegeProcess("RainbowSix_BE"));
        Assert.True(MatchScanController.IsSiegeProcess("RainbowSixSiege"));
        Assert.False(MatchScanController.IsSiegeProcess("notepad"));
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
    [InlineData("Stadium Alpha", "stadiumalpha")]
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
        Assert.Contains("#142", UbiRanks.Chip(36, 4600, 142).Name);
        Assert.DoesNotContain("#", UbiRanks.Chip(36, 4600, 0).Name);
        Assert.DoesNotContain("#", UbiRanks.Chip(21, 3035, 12).Name);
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
        Assert.Contains(handler.Requests, r => r.RequestUri!.Host.Contains("datadev", StringComparison.OrdinalIgnoreCase) || r.RequestUri!.AbsolutePath.Contains("public_profile"));
        Assert.DoesNotContain(handler.Requests, r => r.Headers.TryGetValues("Ubi-AppId", out var ids) && ids.Contains("39baebad-39e5-4552-8c25-2c9b919064e2"));
    }

    [Fact]
    public async Task Summary_reads_headshot_from_datadev_playerstats()
    {
        var handler = new RouteHandler(req =>
        {
            if (req.RequestUri!.Host.Contains("datadev", StringComparison.OrdinalIgnoreCase))
                return """{"headshotAccuracy":0.47}""";
            return "{}";
        });
        using var client = new UbiClient(handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var session = new UbiSession { Ticket = "ticket", SessionId = "sid", Expiration = DateTimeOffset.UtcNow.AddHours(2) };
        Assert.Equal(0.47, await client.SummarySafeAsync(session, "p1", "pc", CancellationToken.None));
        Assert.Contains(handler.Requests, r => r.Headers.GetValues("Ubi-AppId").Single() == UbiClient.DataDevAppId);
        Assert.Contains(handler.Calls, c => c.Contains("playerstats", StringComparison.Ordinal));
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
            Content = new StringContent(fail ? "slow" : GameSession.Reply(request, _body(request)), System.Text.Encoding.UTF8, "application/json"),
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

/// <summary>Answers the trade of a sign-in ticket for a Siege session, unless the test scripts it itself.</summary>
static class GameSession
{
    public static string Reply(HttpRequestMessage request, string scripted) =>
        scripted == "{}" && request.RequestUri!.AbsolutePath.EndsWith("/profiles/sessions", StringComparison.Ordinal)
            ? """{"ticket":"game-ticket","sessionId":"game-sid","userId":"u1"}"""
            : scripted;
}

sealed class SplitLookupHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("/profiles/sessions", StringComparison.Ordinal))
            return Json(GameSession.Reply(request, "{}"));
        var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);
        if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
        {
            var start = path.IndexOf("namesOnPlatform=", StringComparison.Ordinal) + "namesOnPlatform=".Length;
            var end = path.IndexOf("&platformType=", StringComparison.Ordinal);
            var joined = path[start..end];
            if (joined.Contains(','))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("bad batch") });
            if (joined.Equals("Alpha", StringComparison.OrdinalIgnoreCase))
                return Json("""{"profiles":[{"profileId":"p1","userId":"u1","nameOnPlatform":"Alpha","platformType":"uplay"}]}""");
            if (joined.Equals("Bravo", StringComparison.OrdinalIgnoreCase))
                return Json("""{"profiles":[{"profileId":"p2","userId":"u2","nameOnPlatform":"Bravo","platformType":"uplay"}]}""");
            return Json("""{"profiles":[]}""");
        }
        if (path.Contains("full_profiles", StringComparison.Ordinal))
            return Json("""
                {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
                  {"board_id":"ranked","full_profiles":[
                    {"profile":{"id":"p1","rank":21,"rank_points":3035,"max_rank":21,"max_rank_points":3063,"season_id":44},"season_statistics":{"kills":10,"deaths":5,"match_outcomes":{"wins":3,"losses":1}}},
                    {"profile":{"id":"p2","rank":18,"rank_points":2745,"max_rank":18,"max_rank_points":2745,"season_id":44},"season_statistics":{"kills":9,"deaths":8,"match_outcomes":{"wins":3,"losses":2}}}
                  ]}
                ]}]}
                """);
        return Json("{}");
    }

    static Task<HttpResponseMessage> Json(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        });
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
        Assert.Contains("Lifetime peak", row.MaxTip);
        Assert.Equal("11", row.Matches);
        Assert.Equal("60%", row.Wr);
        Assert.Equal("1.50", row.Kd);
        Assert.Equal("?", row.Level);
        Assert.Equal("1.50", row.Kpm);
        Assert.Equal("—", row.Solo);
    }

    [Fact]
    public void Live_name_click_targets_the_clicked_player_not_the_signed_in_profile()
    {
        Assert.Equal("p-alpha", LiveProfileTarget.ProfileId("p-alpha", "self-profile"));
        Assert.NotEqual("self-profile", LiveProfileTarget.ProfileId("p-alpha", "self-profile"));
        Assert.Null(LiveProfileTarget.ProfileId("", "self-profile"));
        Assert.Equal("https://stats.cc/siege", PlayerLinks.Stats("Alpha", "p-alpha"));
        Assert.Equal(
            "https://stats.cc/siege/Alpha/da282ee4-f1d0-4525-94e6-99b1cf4811ee",
            PlayerLinks.Stats("Alpha", "da282ee4-f1d0-4525-94e6-99b1cf4811ee"));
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
        Assert.Equal("Played as OldName · Last played " + seen.ToLocalTime().ToString("MMM d, yyyy"), change.Tip);
        Assert.DoesNotContain("NewName", change.Tip);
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
        Assert.Equal("Toxic", PlayerNotesStore.TipLabel("toxic"));
        Assert.Equal("Sucks ass", PlayerNotesStore.TipLabel("sucks"));
        Assert.Equal("Good tm8", PlayerNotesStore.TipLabel("good"));
        Assert.Equal("Ear-rape", PlayerNotesStore.TipLabel("earrape"));
    }

    [Fact]
    public void Lifetime_is_the_default_live_stats_mode()
    {
        Assert.Equal("lifetime", LiveStatsMode.Normalize(null));
        Assert.Equal("lifetime", LiveStatsMode.Normalize(""));
        Assert.Equal("match", LiveStatsMode.Normalize("match"));
    }

    [Fact]
    public async Task Optional_level_timeout_does_not_throw()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new RouteHandler(_ => "{}");
        using var client = new UbiClient(handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var session = new UbiSession { Ticket = "ticket", SessionId = "sid" };
        Assert.Equal(0, await client.LevelSafeAsync(session, "p1", cts.Token));
        Assert.Null(await client.SummarySafeAsync(session, "p1", "pc", cts.Token));
    }

    [Fact]
    public void Full_profiles_compute_kpm_from_kills_and_matches()
    {
        var boards = UbiSkillParser.FullProfiles("""
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3035,"max_rank":31,"max_rank_points":4100,"season_id":44,"top_rank_position":0},
                "season_statistics":{"kills":15,"deaths":10,"match_outcomes":{"wins":6,"losses":4,"abandons":1}}}]}
            ]}]}
            """);
        var header = UbiSkillParser.Header(new UbiProfileRef { ProfileId = "p1", Name = "Alpha", PlatformType = "uplay" }, boards);
        Assert.Equal(1.5, header.Ranked?.Kpm);
    }

    [Fact]
    public void Solo_duo_board_aliases_bind_rank_and_zero_matches_stay_unranked()
    {
        var boards = UbiSkillParser.FullProfiles("""
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3035,"season_id":44},"season_statistics":{"kills":15,"deaths":10,"match_outcomes":{"wins":6,"losses":4}}}]},
              {"board_id":"solo_duo","full_profiles":[{"profile":{"id":"p1","rank":18,"rank_points":2745,"season_id":44},"season_statistics":{"kills":9,"deaths":8,"match_outcomes":{"wins":3,"losses":2}}}]}
            ]}]}
            """);
        var header = UbiSkillParser.Header(new UbiProfileRef { ProfileId = "p1", Name = "Alpha", PlatformType = "uplay" }, boards);
        var row = StatsParser.RowFromProfile(header, "Alpha", false);
        Assert.Contains("Gold III", row.Solo);
        Assert.Contains("2,745", row.Solo);

        var empty = UbiSkillParser.FullProfiles("""
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[{"profile":{"id":"p2","rank":21,"rank_points":3035,"season_id":44},"season_statistics":{"kills":15,"deaths":10,"match_outcomes":{"wins":6,"losses":4}}}]},
              {"board_id":"ranked_solo","full_profiles":[{"profile":{"id":"p2","rank":0,"rank_points":0,"season_id":44},"season_statistics":{"kills":0,"deaths":0,"match_outcomes":{"wins":0,"losses":0}}}]}
            ]}]}
            """);
        var unranked = StatsParser.RowFromProfile(
            UbiSkillParser.Header(new UbiProfileRef { ProfileId = "p2", Name = "Bravo", PlatformType = "uplay" }, empty),
            "Bravo", false);
        Assert.Equal("Unranked", unranked.Solo);
    }

    [Fact]
    public void Ban_check_runs_once_per_local_day_and_recent_opponents_skip_self()
    {
        Assert.True(SeasonNotifications.BanCheckDue("", new DateTime(2026, 12, 22)));
        Assert.False(SeasonNotifications.BanCheckDue("2026-12-22", new DateTime(2026, 12, 22, 18, 0, 0)));
        Assert.True(SeasonNotifications.BanCheckDue("2026-12-21", new DateTime(2026, 12, 22)));
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var recent = SeasonNotifications.RecentOpponents(
        [
            new StoredRoster
            {
                MatchKey = "m1",
                PlayedAt = now.AddHours(-10),
                Map = "Clubhouse",
                Playlist = "Ranked",
                Players =
                [
                    new RosterPlayer { ProfileId = "self", Name = "Me", Self = true, Team = 0 },
                    new RosterPlayer { ProfileId = "opp", Name = "o1dKn1fe", Team = 1 },
                ],
            },
            new StoredRoster
            {
                MatchKey = "old",
                PlayedAt = now.AddDays(-3),
                Players = [new RosterPlayer { ProfileId = "stale", Name = "Old", Team = 1 }],
            },
        ], "self", now);
        Assert.Single(recent);
        Assert.Equal("o1dKn1fe", recent[0].Name);
        Assert.Equal("Enemy team", SeasonNotifications.SideLabel(recent[0].Roster, recent[0].Player));
    }

    [Fact]
    public void Notices_dedupe_the_same_player_and_match()
    {
        var path = Path.Combine(Path.GetTempPath(), "siege-notice-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(path);
        var notice = new MatchNotice { Kind = "ban", Dedupe = "ban:opp:m1", PlayerName = "o1dKn1fe", MatchKey = "m1", Badge = "Banned (reputation.gg)" };
        Assert.True(store.AddNotice("self", DateTimeOffset.UtcNow, notice));
        Assert.False(store.AddNotice("self", DateTimeOffset.UtcNow, notice));
        Assert.Equal(1, store.UnreadNotices("self"));
        store.MarkNoticesSeen("self");
        Assert.Equal(0, store.UnreadNotices("self"));
    }

    [Fact]
    public void Lifetime_peak_uses_archived_seasons_and_champ_number()
    {
        var current = UbiSkillParser.FullProfiles("""
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3035,"max_rank":28,"max_rank_points":3700,"season_id":44,"top_rank_position":0}}]}
            ]}]}
            """);
        var archived = UbiSkillParser.Archived("""
            {"platform_families_archived_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","archived_profiles":[{"profile":{"id":"p1","rank":36,"rank_points":4720,"max_rank":36,"max_rank_points":4810,"season_id":40,"top_rank_position":142}}]}
            ]}]}
            """);
        var peak = UbiSkillParser.LifetimePeak("p1", "pc", current, archived);
        Assert.NotNull(peak);
        Assert.Contains("#142", peak!.Name);
        Assert.Equal(4810, peak.Rp);
        var currentOnly = UbiSkillParser.LifetimePeak("p1", "pc", current);
        Assert.DoesNotContain("#", currentOnly!.Name);
        Assert.Equal(3700, currentOnly.Rp);
    }
}

public class UiDesignAndUpdateTests
{
    [Theory]
    [InlineData(null, "TacticalGlass")]
    [InlineData("esports-broadcast", "EsportsBroadcast")]
    [InlineData("MinimalStealth", "MinimalStealth")]
    [InlineData("unknown", "TacticalGlass")]
    [InlineData("TacticalGlass", "TacticalGlass")]
    public void Ui_design_ids_normalize(string? input, string expected) =>
        Assert.Equal(expected, UiDesigns.Normalize(input));

    [Theory]
    [InlineData(10, 25)]
    [InlineData(25, 25)]
    [InlineData(72, 72)]
    [InlineData(140, 100)]
    public void Opacity_stays_between_25_and_100(double input, double expected) =>
        Assert.Equal(expected, UiDesigns.ClampOpacity(input));

    [Theory]
    [InlineData("1.24", "#34D399")]
    [InlineData("0.82", "#FB7185")]
    [InlineData("—", "#F8FAFC")]
    public void Kd_tones_mark_standout_values(string text, string color) =>
        Assert.Equal(color, StatTone.Kd(text));

    [Fact]
    public void Startup_update_check_is_never_throttled()
    {
        Assert.True(UpdatePolicy.StartupDue());
        Assert.False(UpdatePolicy.Due(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        Assert.True(UpdatePolicy.IsNewer("0.2.5", "0.2.4"));
        Assert.False(UpdatePolicy.IsNewer("0.2.4", "0.2.5"));
    }

    [Fact]
    public void Update_notices_dedupe_by_version()
    {
        var path = Path.Combine(Path.GetTempPath(), "siege-update-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(path);
        var notice = SeasonNotifications.UpdateNotice("0.2.5");
        Assert.Equal("update", notice.Kind);
        Assert.True(store.AddNotice("local", DateTimeOffset.UtcNow, notice));
        Assert.False(store.AddNotice("local", DateTimeOffset.UtcNow, notice));
        Assert.Equal(1, store.UnreadNotices("local"));
        store.MarkNoticesSeen("local");
        Assert.Equal(0, store.UnreadNotices("local"));
    }

    [Fact]
    public void Upgrade_adds_one_unread_patch_notes_notice_and_does_not_duplicate()
    {
        var path = Path.Combine(Path.GetTempPath(), "siege-patch-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(path);
        var preferences = new AppPreferences { LastSeenVersion = "0.2.11" };
        Assert.True(PatchNotes.ApplyLaunch(store, preferences, "local", "0.2.13"));
        Assert.Equal("0.2.13", preferences.LastSeenVersion);
        Assert.Equal(1, store.UnreadNotices("local"));
        var notice = Assert.Single(store.Notices("local"));
        Assert.Equal("patch", notice.Notice.Kind);
        Assert.Equal("What's new in v0.2.13", notice.Notice.Headline);
        Assert.Contains("Arm next scan", notice.Notice.Map);
        Assert.False(notice.Seen);

        Assert.False(PatchNotes.ApplyLaunch(store, preferences, "local", "0.2.13"));
        Assert.Single(store.Notices("local"));
        Assert.Equal(1, store.UnreadNotices("local"));
    }
}

public class ScoreboardLayoutTests
{
    [Fact]
    public void Header_and_footer_never_become_player_rows()
    {
        var lines = new List<OcrLine>
        {
            new("SECURE AREA", 0.40, 0.16, 0.18, 0.03),
            new("FAVELA", 0.42, 0.22, 0.12, 0.03),
            new("jumpmaster-", 0.34, 0.31, 0.12, 0.02),
            new("Larrydablobfish", 0.34, 0.36, 0.12, 0.02),
            new("ofc.johnnolan", 0.34, 0.50, 0.12, 0.02),
            new("Click to interact", 0.40, 0.86, 0.18, 0.02),
        };
        var scan = ScoreboardLayout.Read(lines);
        Assert.Equal("Favela", scan.Map);
        Assert.Equal("Secure Area", scan.Mode);
        Assert.Equal("Quick Match", scan.Playlist);
        Assert.Equal("jumpmaster-", scan.Names[0]);
        Assert.Equal("Larrydablobfish", scan.Names[1]);
        Assert.Equal("ofc.johnnolan", scan.Names[4]);
        Assert.DoesNotContain("SECURE AREA", scan.Names);
        Assert.DoesNotContain("FAVELA", scan.Names);
        Assert.DoesNotContain("A.Rei", scan.Names);
        Assert.Equal(3, scan.Names.Take(5).Count(name => name != "?"));
        Assert.All(scan.Names.Skip(5), name => Assert.Equal("?", name));
    }

    [Fact]
    public void Rows_bucket_into_your_team_then_enemy_team()
    {
        var lines = new List<OcrLine>();
        for (var i = 0; i < 5; i++)
            lines.Add(new("ally" + i, 0.34, ScoreboardLayout.YourCenters[i] - 0.01, 0.12, 0.02));
        for (var i = 0; i < 5; i++)
            lines.Add(new("foe" + i, 0.34, ScoreboardLayout.EnemyCenters[i] - 0.01, 0.12, 0.02));
        var scan = ScoreboardLayout.Read(lines);
        Assert.Equal(["ally0", "ally1", "ally2", "ally3", "ally4", "foe0", "foe1", "foe2", "foe3", "foe4"], scan.Names);
    }

    [Fact]
    public void Glyph_noise_is_stripped_before_the_username()
    {
        Assert.Equal("xXRed-CloudXx", ScoreboardText.PlayerName("© xXRed-CloudXx"));
        Assert.Null(ScoreboardText.PlayerName("YOUR TEAM"));
        Assert.Null(ScoreboardText.PlayerName("128"));
    }

    [Fact]
    public void Free_for_all_uses_ten_contiguous_rows_and_skips_header_footer()
    {
        var lines = new List<OcrLine>
        {
            new("FREE FOR ALL", 0.40, 0.25, 0.18, 0.03),
            new("SKYSCRAPER", 0.42, 0.30, 0.14, 0.03),
            new("1st", 0.18, 0.36, 0.04, 0.02),
            new("jumpmaster-", 0.30, 0.36, 0.14, 0.02),
            new("2nd Larrydablobfish", 0.28, 0.395, 0.18, 0.02),
            new("Click to interact", 0.40, 0.74, 0.18, 0.02),
        };
        for (var i = 2; i < 10; i++)
            lines.Add(new("ffa" + i, 0.30, ScoreboardLayout.FfaCenters[i] - 0.008, 0.12, 0.02));
        var scan = ScoreboardLayout.Read(lines);
        Assert.True(scan.FreeForAll);
        Assert.Equal("Skyscraper", scan.Map);
        Assert.Equal("Free For All", scan.Playlist);
        Assert.Equal("jumpmaster-", scan.Names[0]);
        Assert.Equal("Larrydablobfish", scan.Names[1]);
        Assert.Equal("ffa9", scan.Names[9]);
        Assert.DoesNotContain("FREE FOR ALL", scan.Names);
        Assert.DoesNotContain("SKYSCRAPER", scan.Names);
        Assert.DoesNotContain("1st", scan.Names);
    }

    [Fact]
    public void Placement_labels_detect_free_for_all_without_team_headers()
    {
        var lines = new List<OcrLine>
        {
            new("1st", 0.16, 0.36, 0.04, 0.02),
            new("2nd", 0.16, 0.40, 0.04, 0.02),
            new("3rd", 0.16, 0.43, 0.04, 0.02),
            new("4th", 0.16, 0.47, 0.04, 0.02),
            new("alpha", 0.30, 0.36, 0.10, 0.02),
        };
        Assert.True(ScoreboardLayout.Read(lines).FreeForAll);
        Assert.Equal("alpha", ScoreboardText.PlayerName("4th alpha"));
    }

    [Fact]
    public void Ocr_variants_swap_0_O_and_1_I_l()
    {
        var variants = ScoreboardText.OcrVariants("Out0f1t");
        Assert.Contains("Out0f1t", variants);
        Assert.Contains("OutOf1t", variants);
        Assert.Contains("Out0fIt", variants);
        Assert.Contains("OutOfIt", variants);
    }
}

public class Release028Tests
{
    [Fact]
    public void Main_window_shows_exactly_one_view()
    {
        foreach (var nav in new[] { MainViewState.Home, MainViewState.Live, MainViewState.Notifications, "settings", "" })
        {
            Assert.Equal(nav is MainViewState.Home or MainViewState.Live or MainViewState.Notifications ? 1 : 0, MainViewState.VisibleCount(nav));
            Assert.False(MainViewState.IsHome(nav) && MainViewState.IsLive(nav));
            Assert.False(MainViewState.IsLive(nav) && MainViewState.IsNotifications(nav));
            Assert.False(MainViewState.IsHome(nav) && MainViewState.IsNotifications(nav));
        }
        Assert.True(MainViewState.IsHome("season"));
        Assert.True(MainViewState.IsLive("live"));
        Assert.True(MainViewState.IsNotifications("notifications"));
        Assert.Equal("notifications", MainViewState.ToggleNotifications("season", "live"));
        Assert.Equal("season", MainViewState.ToggleNotifications("notifications", "season"));
        Assert.Equal("live", MainViewState.ToggleNotifications("notifications", "live"));
    }

    [Fact]
    public void Lookup_names_drop_placeholders_and_short_tokens()
    {
        var names = ScoreboardText.LookupNames(["?", "", "ab", "jumpmaster-", "FUNKY-_-EHHHH", "C007BARROTTE", "??", "no"]);
        Assert.Equal(["jumpmaster-", "FUNKY-_-EHHHH", "C007BARROTTE"], names);
        Assert.False(ScoreboardText.IsLookupName("?"));
        Assert.False(ScoreboardText.IsLookupName("ab"));
    }

    [Fact]
    public async Task Names_on_platform_never_sends_question_marks_and_keeps_valid_names()
    {
        var handler = new RouteHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("%3F", StringComparison.OrdinalIgnoreCase) || path.Contains("namesOnPlatform=?", StringComparison.Ordinal))
                throw new InvalidOperationException("placeholder leaked into namesOnPlatform");
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
                return """{"profiles":[{"profileId":"p1","userId":"u1","nameOnPlatform":"Alpha","platformType":"uplay"}]}""";
            return "{}";
        });
        using var client = new UbiClient(handler);
        client.Cache.Spacing = TimeSpan.Zero;
        client.Cache.Wait = (_, _) => Task.CompletedTask;
        var session = new UbiSession { AppId = UbiClient.MainAppId, Ticket = "ticket", SessionId = "sid", Expiration = DateTimeOffset.UtcNow.AddHours(2) };
        var found = await client.LookupNamesAsync(session, ["?", "Alpha", "x", ""], "uplay", CancellationToken.None);
        Assert.Single(found);
        Assert.Equal("Alpha", found[0].Name);
        Assert.DoesNotContain(handler.Calls, call => call.Contains("%3F", StringComparison.OrdinalIgnoreCase) || call.Contains("namesOnPlatform=?", StringComparison.Ordinal));
        Assert.Contains(handler.Calls, call => call.Contains("namesOnPlatform=Alpha", StringComparison.Ordinal));
    }

    [Fact]
    public void Free_for_all_and_quick_match_keep_ranked_ranks_when_mode_boards_are_missing()
    {
        var boards = UbiSkillParser.FullProfiles("""
            {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
              {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":24,"rank_points":3470,"max_rank":27,"max_rank_points":3600,"season_id":44,"top_rank_position":0},
                "season_statistics":{"kills":189,"deaths":128,"match_outcomes":{"wins":24,"losses":9,"abandons":0}}}]},
              {"board_id":"ranked_solo","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3100,"max_rank":21,"max_rank_points":3100,"season_id":44},
                "season_statistics":{"kills":40,"deaths":30,"match_outcomes":{"wins":8,"losses":4,"abandons":0}}}]}
            ]}]}
            """);
        var header = UbiSkillParser.Header(new UbiProfileRef { ProfileId = "p1", Name = "jumpmaster-", PlatformType = "uplay" }, boards, 448);
        var ffa = StatsParser.RowFromProfile(header, "jumpmaster-", false, playlist: "Free For All");
        var quick = StatsParser.RowFromProfile(header, "jumpmaster-", false, playlist: "Quick Match");
        Assert.Equal("448", ffa.Level);
        Assert.Contains("Platinum", ffa.Flex);
        Assert.Contains("3,470", ffa.Flex);
        Assert.Contains("Platinum", ffa.Solo);
        Assert.Contains("Emerald", ffa.MaxRank);
        Assert.Equal("33", ffa.Matches);
        Assert.Equal("73%", ffa.Wr);
        Assert.Equal("1.48", ffa.Kd);
        Assert.Equal("5.73", ffa.Kpm);
        Assert.Equal(ffa.Flex, quick.Flex);
        Assert.Equal(ffa.Level, quick.Level);
        Assert.Equal(ffa.Matches, quick.Matches);
        Assert.Equal(header.Ranked?.Kpm, header.RatesFor("Free For All")?.Kpm);
        Assert.Equal(header.Ranked?.Kpm, header.RatesFor("Quick Match")?.Kpm);
    }

    [Fact]
    public async Task Lobby_lookup_survives_a_placeholder_and_hydrates_a_local_profile()
    {
        var handler = new RouteHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("%3F", StringComparison.OrdinalIgnoreCase) || path.Contains("namesOnPlatform=?", StringComparison.Ordinal))
                return "";
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
            {
                if (path.Contains("jumpmaster-", StringComparison.OrdinalIgnoreCase))
                    return """{"profiles":[{"profileId":"self1","userId":"u1","nameOnPlatform":"jumpmaster-","platformType":"uplay"}]}""";
                return """{"profiles":[]}""";
            }
            if (path.Contains("profileIds=", StringComparison.Ordinal) || path.Contains("profileids=", StringComparison.Ordinal))
                return """{"profiles":[{"profileId":"self1","userId":"u1","nameOnPlatform":"jumpmaster-","platformType":"uplay"}]}""";
            if (path.Contains("full_profiles", StringComparison.Ordinal))
                return """
                    {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
                      {"board_id":"ranked","full_profiles":[{"profile":{"id":"self1","rank":24,"rank_points":3470,"max_rank":27,"max_rank_points":3600,"season_id":44,"top_rank_position":0},
                        "season_statistics":{"kills":189,"deaths":128,"match_outcomes":{"wins":24,"losses":9,"abandons":0}}}]}
                    ]}]}
                    """;
            if (path.Contains("progression", StringComparison.Ordinal) || path.Contains("level", StringComparison.OrdinalIgnoreCase))
                return """{"level":448}""";
            return "{}";
        });
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        ubi.Cache.Wait = (_, _) => Task.CompletedTask;
        var stats = new StatsCcClient(() => null, new RouteHandler(_ => "{}"));
        stats.Cache.Spacing = TimeSpan.Zero;
        stats.Cache.Wait = (_, _) => Task.CompletedTask;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1), UbiProfileId = "self1" });
        var db = Path.Combine(Path.GetTempPath(), "siege-ffa-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        store.SaveRoster("self1", new StoredRoster
        {
            MatchKey = "prev",
            PlayedAt = DateTimeOffset.UtcNow,
            Players = [new RosterPlayer { Name = "jumpmaster-", ProfileId = "self1", Self = true }],
        });
        var data = new SiegeData(stats, ubi, store, secrets, new ArenyzeClient(() => null));
        data.SetSelf("self1");
        var match = await data.LookupNamesAsync(
            ["ElegantEagle", "Zyminthebig2026", "cinnakami", "?", "C007BARROTTE", "FUNKY-_-EHHHH", "ItMeKev", "vanllbat", "Bobrossnarwhal", "jumpmaster-"],
            "ocr",
            CancellationToken.None,
            playlist: "Free For All");
        Assert.DoesNotContain(handler.Calls, call => call.Contains("namesOnPlatform", StringComparison.Ordinal) && (call.Contains("%3F", StringComparison.OrdinalIgnoreCase) || call.Contains("namesOnPlatform=?", StringComparison.Ordinal)));
        var rows = match.TeamA.Concat(match.TeamB).ToList();
        var self = rows.First(row => row.Name == "jumpmaster-");
        Assert.False(self.Unknown);
        Assert.Contains("Platinum", self.Flex);
        Assert.Equal("33", self.Matches);
        Assert.Equal("1.48", self.Kd);
        Assert.Equal("5.73", self.Kpm);
        Assert.True(match.FreeForAll);
    }

    [Fact]
    public async Task Failed_batch_lookup_retries_smaller_groups()
    {
        var handler = new SplitLookupHandler();
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        ubi.Cache.Wait = (_, _) => Task.CompletedTask;
        var stats = new StatsCcClient(() => null, new RouteHandler(_ => "{}"));
        stats.Cache.Spacing = TimeSpan.Zero;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        var db = Path.Combine(Path.GetTempPath(), "siege-split-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        var data = new SiegeData(stats, ubi, store, secrets, new ArenyzeClient(() => null));
        var match = await data.LookupNamesAsync(["Alpha", "Bravo"], "manual", CancellationToken.None, playlist: "Quick Match");
        Assert.Contains(match.TeamA, row => row.Name == "Alpha" && row.Flex.Contains("Platinum") && row.Matches == "4");
        Assert.Contains(match.TeamA, row => row.Name == "Bravo" && row.Flex.Contains("Gold") && row.Matches == "5");
    }
}

public class Release0210Tests
{
    [Fact]
    public void Names_on_platform_keeps_commas_and_drops_placeholders()
    {
        var path = UbiClient.NamesOnPlatformPath(["?", "jumpmaster-", "bjork._", "master7s", ""], "uplay");
        Assert.Contains("namesOnPlatform=jumpmaster-,bjork._,master7s", path);
        Assert.DoesNotContain("%2C", path);
        Assert.DoesNotContain("%2c", path);
        Assert.DoesNotContain("namesOnPlatform=?", path);
        Assert.DoesNotContain("%3F", path);
        Assert.Contains("platformType=uplay", path);
        var encoded = UbiClient.NamesOnPlatformPath(["bjork._", "xv-cz"], "xbl");
        Assert.Contains("namesOnPlatform=bjork._,xv-cz", encoded);
        Assert.Contains("platformType=xbl", encoded);
    }

    [Fact]
    public async Task Lobby_load_gate_clears_busy_state_when_work_stalls_or_throws()
    {
        var stall = new LobbyLoadGate();
        await stall.RunAsync(async ct => await Task.Delay(TimeSpan.FromSeconds(5), ct), TimeSpan.FromMilliseconds(80), CancellationToken.None);
        Assert.False(stall.Loading);

        var boom = new LobbyLoadGate();
        await Assert.ThrowsAsync<InvalidOperationException>(() => boom.RunAsync(_ => throw new InvalidOperationException("upstream failed"), TimeSpan.FromSeconds(2), CancellationToken.None));
        Assert.False(boom.Loading);
    }

    [Fact]
    public void Sample_lobby_is_a_ranked_5v5_and_a_real_match_replaces_it()
    {
        var sample = SampleLobby.Create("jumpmaster-", new Random(7));
        Assert.Equal("Ranked", sample.Playlist);
        Assert.False(string.IsNullOrWhiteSpace(sample.Map));
        Assert.Equal(5, sample.TeamA.Count);
        Assert.Equal(5, sample.TeamB.Count);
        Assert.Contains(sample.TeamA, row => row.Name == "jumpmaster-" && row.IsSelf);
        Assert.DoesNotContain(sample.TeamA.Concat(sample.TeamB), row => row.Name == "?");

        var live = StatsParser.FromNames(
        [
            new LiveRow { Name = "?" },
            new LiveRow { Name = "master7s" },
            new LiveRow { Name = "EliteGhost238" },
            new LiveRow { Name = "ImRangerForrest" },
            new LiveRow { Name = "jumpmaster-" },
            new LiveRow { Name = "xv-cz" },
            new LiveRow { Name = "intrepidNovel" },
            new LiveRow { Name = "bjork._" },
            new LiveRow { Name = "sonrixxs" },
            new LiveRow { Name = "?" },
        ], "ocr", "real");
        Assert.Equal(["master7s", "EliteGhost238", "ImRangerForrest", "jumpmaster-"], live.TeamA.Select(row => row.Name));
        Assert.Equal(["xv-cz", "intrepidNovel", "bjork._", "sonrixxs"], live.TeamB.Select(row => row.Name));
        Assert.DoesNotContain(live.TeamA.Concat(live.TeamB), row => row.Name == "?");
    }
}

public class Release0211Tests
{
    [Fact]
    public async Task Phase1_returns_before_slow_secondary_stats_and_phase2_never_throws_timeout()
    {
        var handler = new RouteHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
                return """{"profiles":[{"profileId":"p1","userId":"u1","nameOnPlatform":"Alpha","platformType":"uplay"}]}""";
            if (path.Contains("full_profiles", StringComparison.Ordinal))
                return """
                    {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
                      {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":21,"rank_points":3035,"max_rank":21,"max_rank_points":3063,"season_id":44},
                        "season_statistics":{"kills":10,"deaths":5,"match_outcomes":{"wins":3,"losses":1}}}]}
                    ]}]}
                    """;
            if (path.Contains("public_profile", StringComparison.Ordinal) || path.Contains("playerstats", StringComparison.Ordinal) || path.Contains("archived_profile", StringComparison.Ordinal))
            {
                Thread.Sleep(1500);
                return "{}";
            }
            return "{}";
        });
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        ubi.Cache.Wait = (_, _) => Task.CompletedTask;
        var stats = new StatsCcClient(() => null, new RouteHandler(_ => "{}"));
        stats.Cache.Spacing = TimeSpan.Zero;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        var db = Path.Combine(Path.GetTempPath(), "siege-phase-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        var data = new SiegeData(stats, ubi, store, secrets, new ArenyzeClient(() => null));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var match = await data.LookupNamesAsync(["Alpha"], "ocr", CancellationToken.None, playlist: "Quick Match");
        Assert.True(watch.ElapsedMilliseconds < 1200, "phase 1 waited on secondary stats");
        Assert.Contains(match.TeamA, row => row.Name == "Alpha" && row.Flex.Contains("Platinum"));
        await data.EnrichLobbyAsync(match, "Quick Match", _ => { }, CancellationToken.None);
        Assert.Contains(match.TeamA, row => row.Name == "Alpha");
    }

    [Fact]
    public void Presence_405_backs_off_after_the_first_failure()
    {
        var gate = new PresenceBackoff();
        Assert.True(gate.ShouldPoll);
        Assert.True(gate.NoteFailure("Ubisoft returned 405"));
        Assert.False(gate.ShouldPoll);
        Assert.False(gate.NoteFailure("Ubisoft returned 405"));
        Assert.Equal(1, gate.Logged405);
    }

    [Fact]
    public void Rng_sample_lobby_has_ten_distinct_players_operator_assets_and_varies()
    {
        var first = SampleLobby.Create("jumpmaster-", new Random(1));
        var second = SampleLobby.Create("jumpmaster-", new Random(2));
        var rows = first.TeamA.Concat(first.TeamB).ToList();
        Assert.Equal(10, rows.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(rows, row =>
        {
            Assert.False(string.IsNullOrWhiteSpace(row.Flex));
            Assert.NotEqual("unranked", RankEmblems.Parse(row.Flex).File);
            Assert.Contains(row.Operator, SampleLobby.Operators);
            var asset = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "SiegeSlim", "Assets", "operators", row.Operator + ".png"));
            Assert.True(File.Exists(asset), asset);
        });
        Assert.NotEqual(
            string.Join('|', rows.Select(row => row.Name + row.Kd + row.Operator)),
            string.Join('|', second.TeamA.Concat(second.TeamB).Select(row => row.Name + row.Kd + row.Operator)));
    }
}

public class Release0212Tests
{
    [Fact]
    public async Task Startup_keeps_the_rng_sample_lobby_even_when_a_stored_match_exists()
    {
        var db = Path.Combine(Path.GetTempPath(), "siege-startup-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        store.SaveRoster("self", new StoredRoster
        {
            MatchKey = "qm-last",
            PlayedAt = DateTimeOffset.UtcNow,
            Playlist = "Quick Match",
            Source = "ocr",
            Players =
            [
                new RosterPlayer { Name = "master7s" },
                new RosterPlayer { Name = "EliteGhost238" },
                new RosterPlayer { Name = "ImRangerForrest" },
                new RosterPlayer { Name = "jumpmaster-", Self = true },
                new RosterPlayer { Name = "xv-cz" },
                new RosterPlayer { Name = "intrepidNovel" },
                new RosterPlayer { Name = "sonrixxs" },
                new RosterPlayer { Name = "bjork._" },
            ],
        });
        var ubi = new UbiClient(new RouteHandler(_ => "{}"));
        ubi.Cache.Spacing = TimeSpan.Zero;
        var stats = new StatsCcClient(() => null, new RouteHandler(_ => "{}"));
        stats.Cache.Spacing = TimeSpan.Zero;
        var data = new SiegeData(stats, ubi, store, new MemorySecretStore(), new ArenyzeClient(() => null));
        var stored = await data.LatestMatchAsync("self", CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("Latest match stored on this PC.", stored!.StatusText);
        Assert.Contains(stored.TeamA.Concat(stored.TeamB), row => row.Name == "master7s");

        var board = LiveMatchStartup.InitialBoard("jumpmaster-", stored, new Random(11));
        Assert.Equal("sample", board.Source);
        Assert.Equal(LiveMatchStartup.SampleStatus, board.StatusText);
        Assert.True(LiveMatchStartup.ShouldKeepSample(sessionHasLiveBoard: false));
        Assert.False(LiveMatchStartup.ShouldKeepSample(sessionHasLiveBoard: true));
        var rows = board.TeamA.Concat(board.TeamB).ToList();
        Assert.Equal(10, rows.Count);
        Assert.Equal(10, rows.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(rows, row => row.Name is "master7s" or "EliteGhost238" or "ImRangerForrest");
        Assert.All(rows, row =>
        {
            Assert.False(string.IsNullOrWhiteSpace(row.Kd) || row.Kd is "—" or "?");
            Assert.False(string.IsNullOrWhiteSpace(row.Wr) || row.Wr is "—" or "?");
            Assert.NotEqual("unranked", RankEmblems.Parse(row.Flex).File);
            Assert.Contains(row.Operator, SampleLobby.Operators);
            var asset = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "SiegeSlim", "Assets", "operators", row.Operator + ".png"));
            Assert.True(File.Exists(asset), asset);
            var bytes = File.ReadAllBytes(asset);
            Assert.True(bytes.Length > 1500, asset);
            Assert.Equal(0x89, bytes[0]);
            Assert.Equal((byte)'P', bytes[1]);
            Assert.Equal((byte)'N', bytes[2]);
            Assert.Equal((byte)'G', bytes[3]);
        });

        var live = StatsParser.FromNames(
        [
            new LiveRow { Name = "master7s" },
            new LiveRow { Name = "EliteGhost238" },
            new LiveRow { Name = "ImRangerForrest" },
            new LiveRow { Name = "jumpmaster-" },
            new LiveRow { Name = "xv-cz" },
            new LiveRow { Name = "intrepidNovel" },
            new LiveRow { Name = "bjork._" },
            new LiveRow { Name = "sonrixxs" },
        ], "ocr", "live");
        Assert.Contains(live.TeamA.Concat(live.TeamB), row => row.Name == "master7s");
        Assert.NotEqual("sample", live.Source);
    }
}

public class Release0213Tests
{
    [Fact]
    public void Live_lookup_defaults_to_click_to_scan()
    {
        Assert.Equal(LiveLookup.Click, LiveLookup.Normalize(null));
        Assert.Equal(LiveLookup.Click, new AppPreferences().LiveLookupMode);
        Assert.False(LiveLookup.AutoLoadAll(new AppPreferences().LiveLookupMode));
        Assert.True(LiveLookup.AutoLoadAll("auto"));
    }

    [Fact]
    public async Task Click_to_scan_lobby_load_makes_zero_ubisoft_calls_and_fills_self_from_cache()
    {
        var hits = 0;
        var handler = new RouteHandler(_ =>
        {
            hits++;
            return "{}";
        });
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        var stats = new StatsCcClient(() => null, new RouteHandler(_ => "{}"));
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiName = "jumpmaster-", UbiProfileId = "self-1", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        var db = Path.Combine(Path.GetTempPath(), "siege-self-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        store.Set("self", "self-1");
        store.Set("self-header", new CachedSelfProfile
        {
            SavedAt = DateTimeOffset.UtcNow,
            Header = new PlayerHeader
            {
                ProfileId = "self-1",
                Username = "jumpmaster-",
                Level = 220,
                Flex = UbiRanks.Chip(21, 3100),
                Ranked = new RateLine { Matches = 40, Wins = 22, Losses = 18, Kills = 50, Deaths = 40, Kd = 1.25, Wr = 55 },
            },
        }.ToJson());
        var data = new SiegeData(stats, ubi, store, secrets, new ArenyzeClient(() => null));
        var match = await data.LookupNamesAsync(["jumpmaster-", "master7s"], "ocr", CancellationToken.None, lookupPlayers: false);
        Assert.Equal(0, hits);
        var self = match.TeamA.Concat(match.TeamB).First(row => row.Name == "jumpmaster-");
        Assert.Contains("Platinum", self.Flex);
        Assert.Equal("1.25", self.Kd);
        var other = match.TeamA.Concat(match.TeamB).First(row => row.Name == "master7s");
        Assert.True(other.Unknown || other.Flex is "?" or "—" or "");
    }

    [Fact]
    public void Startup_sample_stays_when_cached_self_and_stored_roster_exist()
    {
        var stored = StatsParser.FromNames([new LiveRow { Name = "master7s" }], "local", "Latest match stored on this PC.");
        var board = LiveMatchStartup.InitialBoard("jumpmaster-", stored, new Random(3));
        Assert.Equal("sample", board.Source);
        Assert.Equal(10, board.TeamA.Count + board.TeamB.Count);
        Assert.DoesNotContain(board.TeamA.Concat(board.TeamB), row => row.Name == "master7s");
    }
}

public class Release0214Tests
{
    [Fact]
    public async Task Http_401_refreshes_the_remember_ticket_and_retries_once()
    {
        var profiles = 0;
        var refreshes = 0;
        var handler = new StatusHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.Contains("/v3/profiles/sessions", StringComparison.Ordinal))
            {
                var auth = req.Headers.GetValues("Authorization").Single();
                // Rank endpoints use a Siege session traded from the sign-in ticket.
                if (auth == "ubi_v1 t=stale-ticket") return (HttpStatusCode.Unauthorized, """{"message":"expired"}""");
                if (auth == "ubi_v1 t=fresh-ticket")
                {
                    Assert.Equal(UbiClient.GameAppId, req.Headers.GetValues("Ubi-AppId").Single());
                    return (HttpStatusCode.OK, """{"ticket":"game-ticket","sessionId":"sid-3","userId":"uid"}""");
                }
                refreshes++;
                Assert.Equal("rm_v1 t=remember-1", auth);
                return (HttpStatusCode.OK, """{"ticket":"fresh-ticket","sessionId":"sid-2","rememberMeTicket":"remember-2","expiration":"2026-12-23T08:00:00Z","userId":"uid","nameOnPlatform":"jumpmaster-"}""");
            }
            profiles++;
            Assert.Equal("ubi_v1 t=game-ticket", req.Headers.GetValues("Authorization").Single());
            Assert.Equal(UbiClient.GameAppId, req.Headers.GetValues("Ubi-AppId").Single());
            return (HttpStatusCode.OK, """{"platform_families_full_profiles":[]}""");
        });
        using var client = new UbiClient(handler);
        client.Cache.Spacing = TimeSpan.Zero;
        var session = new UbiSession
        {
            Ticket = "stale-ticket",
            SessionId = "sid-1",
            RememberTicket = "remember-1",
            Expiration = DateTimeOffset.UtcNow.AddHours(2),
        };
        var boards = await client.FullProfilesAsync(session, ["p1"], CancellationToken.None);
        Assert.Empty(boards);
        Assert.Equal(1, refreshes);
        Assert.Equal(1, profiles);
        Assert.Equal("fresh-ticket", session.Ticket);
        Assert.Equal("remember-2", session.RememberTicket);
        Assert.False(client.SessionExpired);
    }

    [Fact]
    public void Scoreboard_verifier_rejects_loading_screen_noise()
    {
        var noise = new List<OcrLine> { new("loaded", 0.40, 0.50, 0.10, 0.03) };
        var scan = ScoreboardLayout.Read(noise);
        Assert.False(scan.LooksLikeScoreboard);
        Assert.Null(ScoreboardText.PlayerName("loaded"));
        Assert.All(scan.Names, name => Assert.Equal("?", name));
    }
}

public class Release0215Tests
{
    [Fact]
    public void Arming_does_not_request_a_scan()
    {
        var gate = new TabArmGate();
        Assert.True(gate.Toggle(tabIsDownNow: false));
        Assert.True(gate.Armed);
        Assert.Equal(0, gate.ScanRequests);
        Assert.False(gate.Observe(siegeForeground: true, tabIsDownNow: false));
        Assert.Equal(0, gate.ScanRequests);
    }

    [Fact]
    public void Tab_outside_siege_stays_armed_and_does_not_scan()
    {
        var gate = new TabArmGate();
        gate.Arm(tabIsDownNow: false);
        Assert.False(gate.Observe(siegeForeground: false, tabIsDownNow: true));
        Assert.True(gate.Armed);
        Assert.Equal(0, gate.ScanRequests);
        Assert.False(gate.Observe(siegeForeground: false, tabIsDownNow: false));
        Assert.True(gate.Armed);
    }

    [Fact]
    public void Stale_tab_at_arm_time_does_not_scan_until_a_fresh_press_in_siege()
    {
        var gate = new TabArmGate();
        gate.Arm(tabIsDownNow: true);
        Assert.False(gate.Observe(siegeForeground: true, tabIsDownNow: true));
        Assert.Equal(0, gate.ScanRequests);
        Assert.False(gate.Observe(siegeForeground: true, tabIsDownNow: false));
        Assert.True(gate.Observe(siegeForeground: true, tabIsDownNow: true));
        Assert.Equal(1, gate.ScanRequests);
        Assert.True(gate.Armed);
    }

    [Fact]
    public void Clicking_while_armed_cancels()
    {
        var gate = new TabArmGate();
        Assert.True(gate.Toggle(false));
        Assert.False(gate.Toggle(false));
        Assert.False(gate.Armed);
        Assert.False(gate.Observe(siegeForeground: true, tabIsDownNow: true));
        Assert.Equal(0, gate.ScanRequests);
    }

    [Fact]
    public void Patch_notes_for_0215_describe_waiting_for_tab_in_siege()
    {
        var notes = ReleaseNotes.For("0.2.15");
        Assert.Contains(notes, line => line.Contains("Arm next scan", StringComparison.Ordinal));
        Assert.Contains(notes, line => line.Contains("Tab", StringComparison.Ordinal));
    }

    [Fact]
    public void Siege_window_matches_process_or_title()
    {
        Assert.True(MatchScanController.IsSiegeWindow("RainbowSix_Vulkan", null));
        Assert.True(MatchScanController.IsSiegeWindow("RainbowSix_BE", null));
        Assert.True(MatchScanController.IsSiegeWindow("unknown", "Rainbow Six"));
        Assert.False(MatchScanController.IsSiegeWindow("notepad", "Untitled"));
    }
}

public class Release0216Tests
{
    [Theory]
    [InlineData("16:9")]
    [InlineData("3:2")]
    [InlineData("4:3")]
    public void Five_v_five_keeps_edge_rows_on_stretched_aspect_ratios(string layout)
    {
        var preset = ScoreboardLayouts.All.Single(item => item.Name == layout);
        var lines = new List<OcrLine>();
        for (var i = 0; i < 5; i++)
            lines.Add(new("ally" + i, 0.34, preset.YourCenters[i] - 0.01, 0.12, 0.02));
        for (var i = 0; i < 5; i++)
            lines.Add(new("foe" + i, 0.34, preset.EnemyCenters[i] - 0.01, 0.12, 0.02));
        var scan = ScoreboardLayout.Read(lines, preset);
        Assert.Equal(["ally0", "ally1", "ally2", "ally3", "ally4", "foe0", "foe1", "foe2", "foe3", "foe4"], scan.Names);
        Assert.Equal(0, ScoreboardLayout.SlotFor(preset.YourCenters[0], preset));
        Assert.Equal(9, ScoreboardLayout.SlotFor(preset.EnemyCenters[4], preset));
    }

    [Fact]
    public void Missing_edge_rows_are_listed_for_per_row_ocr()
    {
        var lines = new List<OcrLine>
        {
            new("ally1", 0.34, ScoreboardLayout.YourCenters[1] - 0.01, 0.12, 0.02),
            new("ally2", 0.34, ScoreboardLayout.YourCenters[2] - 0.01, 0.12, 0.02),
            new("ally3", 0.34, ScoreboardLayout.YourCenters[3] - 0.01, 0.12, 0.02),
            new("ally4", 0.34, ScoreboardLayout.YourCenters[4] - 0.01, 0.12, 0.02),
            new("foe0", 0.34, ScoreboardLayout.EnemyCenters[0] - 0.01, 0.12, 0.02),
            new("foe1", 0.34, ScoreboardLayout.EnemyCenters[1] - 0.01, 0.12, 0.02),
            new("foe2", 0.34, ScoreboardLayout.EnemyCenters[2] - 0.01, 0.12, 0.02),
            new("foe3", 0.34, ScoreboardLayout.EnemyCenters[3] - 0.01, 0.12, 0.02),
        };
        var scan = ScoreboardLayout.Read(lines);
        Assert.True(ScoreboardLayout.NeedsRowFallback(scan));
        Assert.Equal([0, 9], ScoreboardLayout.MissingSlots(scan.Names));
        scan = ScoreboardLayout.WithSlot(scan, 0, "ally0");
        scan = ScoreboardLayout.WithSlot(scan, 9, "foe4");
        Assert.False(ScoreboardLayout.NeedsRowFallback(scan));
        Assert.Equal("ally0", scan.Names[0]);
        Assert.Equal("foe4", scan.Names[9]);
    }

    [Fact]
    public void Short_siege_names_are_kept()
    {
        Assert.Equal("n0b", ScoreboardText.PlayerName("n0b"));
        Assert.Equal("A12", ScoreboardText.PlayerName("A12"));
        Assert.True(ScoreboardText.IsLookupName("A12"));
    }

    [Fact]
    public void Row_crop_upscales_and_writes_a_readable_png()
    {
        var rgb = new byte[40 * 40 * 3];
        for (var i = 0; i < rgb.Length; i += 3)
        {
            rgb[i] = 40;
            rgb[i + 1] = 40;
            rgb[i + 2] = 40;
        }
        var png = PngRgb.Write(rgb, 40, 40);
        var crop = PngRgb.CropUpscaleContrast(png, 0.16, 0.275, 0.64, 0.36);
        var (outRgb, width, height) = PngRgb.Read(crop);
        Assert.True(width >= 16 && height >= 8);
        Assert.Equal(width * height * 3, outRgb.Length);
    }

    [Fact]
    public void Stats_and_reputation_urls_include_the_profile_id()
    {
        const string id = "f67508fb-fd32-414e-8c8c-e1dff7b2eb92";
        Assert.Equal("https://stats.cc/siege/jumpmaster-/" + id, PlayerLinkOpen.Stats("jumpmaster-", id));
        Assert.Equal("https://reputation.gg/players/jumpmaster-/" + id, PlayerLinkOpen.Reputation("jumpmaster-", id));
    }

    [Fact]
    public async Task Missing_profile_id_is_resolved_before_the_link_opens()
    {
        const string id = "f67508fb-fd32-414e-8c8c-e1dff7b2eb92";
        var stats = await PlayerLinkOpen.StatsAsync("jumpmaster-", "", _ => Task.FromResult<string?>(id));
        var reputation = await PlayerLinkOpen.ReputationAsync("jumpmaster-", null, _ => Task.FromResult<string?>(id));
        Assert.Equal(id, stats.ProfileId);
        Assert.Equal("https://stats.cc/siege/jumpmaster-/" + id, stats.Url);
        Assert.Equal("https://reputation.gg/players/jumpmaster-/" + id, reputation.Url);
    }

    [Fact]
    public async Task Unresolved_profile_falls_back_to_the_name_url()
    {
        var stats = await PlayerLinkOpen.StatsAsync("jumpmaster-", "  ", _ => Task.FromResult<string?>(null));
        Assert.Equal("https://stats.cc/siege", stats.Url);
        Assert.DoesNotContain("/siege/jumpmaster-", stats.Url);
        Assert.NotEqual("https://stats.cc/siege/jumpmaster-", stats.Url);
        var reputation = await PlayerLinkOpen.ReputationAsync("jumpmaster-", "", _ => Task.FromResult<string?>(null));
        Assert.Equal("https://reputation.gg/", reputation.Url);
        Assert.DoesNotContain("/players/jumpmaster-/", reputation.Url);
    }

    [Fact]
    public async Task Resolve_profile_id_looks_up_uplay_then_other_platforms()
    {
        var handler = new RouteHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("platformType=uplay", StringComparison.Ordinal)) return """{"profiles":[]}""";
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
                return """{"profiles":[{"profileId":"da282ee4-f1d0-4525-94e6-99b1cf4811ee","userId":"u1","nameOnPlatform":"jumpmaster-","platformType":"xbl"}]}""";
            return "{}";
        });
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        var db = Path.Combine(Path.GetTempPath(), "siege-id-" + Guid.NewGuid().ToString("N") + ".db");
        using var store = new LocalStore(db);
        var data = new SiegeData(new StatsCcClient(() => null, new RouteHandler(_ => "{}")), ubi, store, secrets, new ArenyzeClient(() => null));
        var id = await data.ResolveProfileIdAsync("jumpmaster-", CancellationToken.None);
        Assert.Equal("da282ee4-f1d0-4525-94e6-99b1cf4811ee", id);
        Assert.Contains(handler.Calls, call => call.Contains("platformType=uplay", StringComparison.Ordinal));
        Assert.Contains(handler.Calls, call => call.Contains("platformType=xbl", StringComparison.Ordinal) || call.Contains("platformType=psn", StringComparison.Ordinal));
    }

    [Fact]
    public void Patch_notes_for_0216_mention_five_v_five_and_stats_cc()
    {
        var notes = ReleaseNotes.For("0.2.16");
        Assert.Contains(notes, line => line.Contains("five players", StringComparison.OrdinalIgnoreCase) || line.Contains("5", StringComparison.Ordinal));
        Assert.Contains(notes, line => line.Contains("stats.cc", StringComparison.OrdinalIgnoreCase));
    }
}

public class Release0217Tests
{
    [Theory]
    [InlineData("16:9")]
    [InlineData("3:2")]
    [InlineData("4:3")]
    public void Layout_detector_selects_the_matching_row_bands(string layout)
    {
        var preset = ScoreboardLayouts.All.Single(item => item.Name == layout);
        var (rgb, width, height) = SyntheticScoreboard(preset);
        var detected = ScoreboardLayouts.Detect(rgb, width, height);
        Assert.Equal(layout, detected.Name);
        Assert.Equal(preset.YourCenters, detected.YourCenters);
        Assert.Equal(preset.EnemyCenters, detected.EnemyCenters);
        for (var slot = 0; slot < 10; slot++)
        {
            var band = detected.RowBand(slot);
            Assert.Equal(ScoreboardLayouts.NameLeft, band.Left);
            Assert.Equal(ScoreboardLayouts.NameRight, band.Right);
            Assert.InRange(preset.Centers[slot], band.Top, band.Bottom);
        }
    }

    [Fact]
    public void Username_crop_stays_inside_the_pure_name_column()
    {
        Assert.Equal(0.326, ScoreboardLayouts.NameLeft);
        Assert.Equal(0.485, ScoreboardLayouts.NameRight);
        Assert.True(ScoreboardLayouts.NameLeft > 0.308);
        Assert.True(ScoreboardLayouts.NameRight < 0.495);
        foreach (var preset in ScoreboardLayouts.All)
        {
            for (var slot = 0; slot < 10; slot++)
            {
                var band = preset.RowBand(slot);
                Assert.Equal(0.326, band.Left);
                Assert.Equal(0.485, band.Right);
            }
        }
        Assert.Equal(0.365, ScoreboardLayouts.FourThree.YourCenters[0], 3);
        Assert.Equal(0.703, ScoreboardLayouts.FourThree.EnemyCenters[4], 3);
        Assert.Equal(0.743, ScoreboardLayouts.FourThree.FooterCenter, 3);
        Assert.Equal(0.3475, ScoreboardLayouts.ThreeTwo.YourCenters[0], 4);
        Assert.Equal(0.7275, ScoreboardLayouts.ThreeTwo.EnemyCenters[4], 4);
        Assert.Equal(0.320, ScoreboardLayouts.SixteenNine.YourCenters[0], 3);
        Assert.Equal(0.769, ScoreboardLayouts.SixteenNine.EnemyCenters[4], 3);
        Assert.Equal(0.822, ScoreboardLayouts.SixteenNine.FooterCenter, 3);
    }

    [Fact]
    public void Four_three_header_and_footer_are_not_player_rows()
    {
        var preset = ScoreboardLayouts.FourThree;
        var lines = new List<OcrLine>
        {
            new("HOSTAGE", 0.40, 0.26, 0.12, 0.02),
            new("OUTBACK", 0.42, 0.29, 0.12, 0.02),
            new("ally0", 0.34, preset.YourCenters[0] - 0.01, 0.12, 0.02),
            new("Click to interact", 0.40, 0.735, 0.18, 0.02),
            new("Match ID: abc", 0.40, 0.750, 0.16, 0.02),
        };
        var scan = ScoreboardLayout.Read(lines, preset);
        Assert.Equal("Outback", scan.Map);
        Assert.Equal("Hostage", scan.Mode);
        Assert.Equal("ally0", scan.Names[0]);
        Assert.DoesNotContain("HOSTAGE", scan.Names);
        Assert.DoesNotContain("OUTBACK", scan.Names);
        Assert.True(scan.LooksLikeScoreboard);
        Assert.Equal("4:3", ScoreboardLayouts.DetectFromLines(lines).Name);
    }

    [Fact]
    public void BuildStatsCcUrl_requires_a_guid_and_never_emits_the_username_only_route()
    {
        const string guid = "da282ee4-f1d0-4525-94e6-99b1cf4811ee";
        Assert.Equal("https://stats.cc/siege/jumpmaster-/" + guid, StatsCcLinks.BuildStatsCcUrl("jumpmaster-", guid));
        foreach (var missing in new string?[] { null, "", "  ", "not-a-guid", "p-alpha", "sample-1" })
        {
            var url = StatsCcLinks.BuildStatsCcUrl("jumpmaster-", missing);
            Assert.Equal("https://stats.cc/siege", url);
            Assert.NotEqual("https://stats.cc/siege/jumpmaster-", url);
            Assert.DoesNotContain("/siege/jumpmaster-", url);
        }
    }

    [Fact]
    public void Patch_notes_for_0217_mention_stretched_scoreboards()
    {
        var notes = ReleaseNotes.For("0.2.17");
        Assert.Contains(notes, line => line.Contains("4:3", StringComparison.Ordinal) || line.Contains("stretched", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(notes, line => line.Contains("stats.cc", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(notes, line => line.Contains("Copy", StringComparison.OrdinalIgnoreCase) || line.Contains("username", StringComparison.OrdinalIgnoreCase));
        var next = ReleaseNotes.For("0.2.18");
        Assert.Contains(next, line => line.Contains("404", StringComparison.Ordinal) || line.Contains("Ubisoft ID", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(next, line => line.Contains("paint bucket", StringComparison.OrdinalIgnoreCase) || line.Contains("Appearance", StringComparison.OrdinalIgnoreCase));
    }

    static (byte[] Rgb, int Width, int Height) SyntheticScoreboard(ScoreboardPreset preset)
    {
        const int width = 480;
        const int height = 480;
        var rgb = new byte[width * height * 3];
        void Bar(double y, double half)
        {
            var y0 = Math.Clamp((int)((y - half) * height), 0, height - 1);
            var y1 = Math.Clamp((int)((y + half) * height), y0 + 1, height);
            var x0 = (int)(ScoreboardLayouts.NameLeft * width);
            var x1 = (int)(ScoreboardLayouts.NameRight * width);
            for (var yy = y0; yy < y1; yy++)
            for (var xx = x0; xx < x1; xx++)
            {
                var i = (yy * width + xx) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = 240;
            }
        }
        foreach (var center in preset.Centers)
            Bar(center, preset.RowHalf * 0.55);
        Bar(preset.FooterCenter, 0.008);
        return (rgb, width, height);
    }
}

sealed class StatusHandler : HttpMessageHandler
{
    readonly Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> _reply;
    public StatusHandler(Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> reply) => _reply = reply;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var (status, body) = _reply(request);
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
