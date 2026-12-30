using System.Net;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class ScanRowTests
{
    [Fact]
    public void Rows_measured_on_a_real_3_2_capture_land_on_every_player()
    {
        // Heights of the ten name boxes on a real 1919x1079 quick play scoreboard.
        double[] real = [375, 418, 461, 504, 547, 613, 656, 699, 742, 785];
        var preset = ScoreboardLayouts.ThreeTwo;
        for (var slot = 0; slot < 10; slot++) Assert.InRange(preset.Centers[slot] - real[slot] / 1079, -0.001, 0.001);
        Assert.True(preset.HeaderBand.Left < 0.27);
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(0.80)]
    [InlineData(0.90)]
    [InlineData(0.9375)]
    public void Rows_follow_the_names_on_an_in_between_aspect_ratio(double scale)
    {
        var real = ScoreboardLayouts.SixteenNine.Centers.Select(y => 0.503 + scale * (y - 0.503)).ToArray();
        // Two rows went unread, as happens with short names.
        var lines = real.Where((_, i) => i is not (0 or 5)).Select((y, i) => new OcrLine("player" + i, 0.33, y - 0.01, 0.08, 0.02)).ToList();
        foreach (var preset in ScoreboardLayouts.All)
        {
            var fit = ScoreboardLayouts.Refine(preset, lines);
            for (var slot = 0; slot < 10; slot++) Assert.InRange(fit.Centers[slot] - real[slot], -0.004, 0.004);
        }
    }

    [Fact]
    public void Too_few_names_keep_the_measured_layout()
    {
        var lines = new List<OcrLine> { new("alpha", 0.33, 0.40, 0.08, 0.02), new("bravo", 0.33, 0.60, 0.08, 0.02) };
        Assert.Same(ScoreboardLayouts.FourThree, ScoreboardLayouts.Refine(ScoreboardLayouts.FourThree, lines));
    }

    [Fact]
    public void Club_house_is_not_house()
    {
        Assert.Equal("Clubhouse", ScoreboardLayout.ParseHeader(["DEF", "BOMB", "CLUB HOUSE"]).Map);
        Assert.Equal("House", ScoreboardLayout.ParseHeader(["BOMB", "HOUSE"]).Map);
    }

    [Fact]
    public void A_short_misread_never_becomes_somebody_from_an_old_match()
    {
        List<(string, string?)> known = [("A.Kai", "p1")];
        Assert.False(ScoreboardText.TryMatch("aka", known, out _, out _, out _));
        Assert.True(ScoreboardText.TryMatch("A.Ka1", known, out _, out _, out _));
    }

    [Fact]
    public void Letter_shapes_fix_ones_underscores_dots_and_split_names()
    {
        // N, 1, G as blocks; the 1 has its flag. Then two joined underscores.
        Assert.Equal("N1G__", Draw("NIG", 'x', '1', 'x', '_', '_'));
        Assert.Equal("NIG", Draw("NIG", 'x', 'I', 'x'));
        Assert.Equal("Basi.", Draw("Basi", 'x', 'x', 'x', 'i', '.'));
        Assert.Equal("Chf123", Draw("Chfl 23", 'x', 'x', 'x', '1', 'x', 'x'));
        // The shapes do not match the text, so the text stands.
        Assert.Equal("NIG", Draw("NIG", 'x', '1'));
    }

    [Fact]
    public void Best_reading_wins_when_the_reader_is_unsure()
    {
        var (rgb, preset) = Row('x', '1', 'x', '_');
        Assert.Equal("N1G_", NameGlyphs.Vote(["", "NIG\nNG\nNIG", "HIG"], rgb, 1920, 1080, preset, 3));
        Assert.Null(NameGlyphs.Vote(["", ""], rgb, 1920, 1080, preset, 3));
        // Each picture repeats the name, so it is taller than the row it came from.
        var sheets = NameGlyphs.Sheets(rgb, 1920, 1080, preset, 3);
        Assert.True(sheets.Count >= 2);
        Assert.All(sheets, sheet => Assert.True(PngRgb.Read(sheet).Height > 200));
        Assert.Empty(NameGlyphs.Sheets(new byte[1920 * 1080 * 3], 1920, 1080, preset, 3));
    }

    [Fact]
    public void Lookalike_letters_are_tried_when_a_name_is_not_found()
    {
        var swaps = ScoreboardText.CommonOcrSwaps(["5ampleton", "Sampler."]);
        Assert.Contains("Sampleton", swaps);
        Assert.Contains("Sampler", swaps);
    }

    static string? Draw(string ocr, params char[] shapes)
    {
        var (rgb, preset) = Row(shapes);
        return NameGlyphs.Read(ocr, rgb, 1920, 1080, preset, 3);
    }

    static (byte[] Rgb, ScoreboardPreset Preset) Row(params char[] shapes)
    {
        const int width = 1920, height = 1080;
        var preset = ScoreboardLayouts.ThreeTwo;
        var rgb = new byte[width * height * 3];
        void Box(double x, double y, double w, double h)
        {
            for (var yy = (int)y; yy < (int)(y + h); yy++)
            for (var xx = (int)x; xx < (int)(x + w); xx++)
            {
                var i = (yy * width + xx) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = 240;
            }
        }
        var middle = (int)(preset.Centers[3] * height);
        var left = 640;
        foreach (var shape in shapes)
        {
            if (shape == 'x') { Box(left, middle - 10, 8, 17); left += 10; }
            else if (shape == 'I') { Box(left, middle - 10, 3, 17); left += 5; }
            else if (shape == 'i') { Box(left, middle - 10, 3, 3); Box(left, middle - 5, 3, 12); left += 5; }
            else if (shape == '1') { Box(left + 3, middle - 10, 3, 17); Box(left, middle - 9, 3, 3); left += 8; }
            else if (shape == '.') { Box(left, middle + 4, 3, 3); left += 5; }
            else { Box(left, middle + 9, 9, 2); left += 9; }
        }
        return (rgb, preset);
    }
}

public class LoadAllTests
{
    static readonly string[] Lobby = ["Alpha", "Bravo", "Charlie", "Delta", "Echo", "Foxtrot", "Golf", "Hotel", "India", "Juliet"];

    static SiegeData Data(HttpMessageHandler handler, LocalStore store)
    {
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        return new SiegeData(new StatsCcClient(() => null, new RouteHandler(_ => "{}")), ubi, store, secrets, new ArenyzeClient(() => null));
    }

    static LocalStore Store() => new(Path.Combine(Path.GetTempPath(), "siege-all-" + Guid.NewGuid().ToString("N") + ".db"));

    [Fact]
    public async Task Load_all_fills_ten_players_with_a_handful_of_requests()
    {
        var calls = new List<string>();
        using var store = Store();
        var data = Data(new StatusHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            lock (calls) calls.Add(path);
            if (req.RequestUri.Host.Contains("datadev", StringComparison.Ordinal)) throw new HttpRequestException("No such host is known.");
            if (path.Contains("/profiles/sessions", StringComparison.Ordinal)) return (HttpStatusCode.OK, """{"ticket":"game","sessionId":"g1","userId":"u1"}""");
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
                return (HttpStatusCode.OK, "{\"profiles\":[" + string.Join(',', Lobby.Select((n, i) => $$"""{"profileId":"p{{i}}","userId":"p{{i}}","nameOnPlatform":"{{n}}","platformType":"uplay"}""")) + "]}");
            if (path.Contains("full_profiles", StringComparison.Ordinal))
                return (HttpStatusCode.OK, "{\"platform_families_full_profiles\":[" + string.Join(',', Lobby.Select((_, i) =>
                    """{"platform_family":"pc","board_ids_full_profiles":[{"board_id":"ranked","full_profiles":[{"profile":{"id":"pNUM","rank":28,"rank_points":3709,"max_rank":28,"max_rank_points":3709,"season_id":44},"season_statistics":{"kills":20,"deaths":10,"match_outcomes":{"wins":3,"losses":1}}}]}]}""".Replace("NUM", i.ToString()))) + "]}");
            if (path.Contains("PClearanceLevel", StringComparison.Ordinal))
                return (HttpStatusCode.OK, "{\"profiles\":[" + string.Join(',', Lobby.Select((_, i) => """{"profileId":"pNUM","stats":{"PClearanceLevel":{"value":"LVL"}}}""".Replace("NUM", i.ToString()).Replace("LVL", (100 + i).ToString()))) + "]}");
            return (HttpStatusCode.NotFound, "{}");
        }), store);

        async Task<LiveMatch> LoadAll()
        {
            var match = await data.LookupNamesAsync(Lobby, "manual", CancellationToken.None, playlist: "Ranked");
            await data.EnrichLobbyAsync(match, "Ranked", _ => { }, CancellationToken.None);
            return match;
        }
        var first = await LoadAll();
        var rows = first.TeamA.Concat(first.TeamB).ToList();
        Assert.Equal(Lobby, rows.Select(row => row.Name));
        Assert.All(rows, row => Assert.Contains("Emerald III", row.Flex));
        Assert.Equal(Enumerable.Range(100, 10).Select(level => level.ToString()), rows.Select(row => row.Level));
        Assert.Equal("Loaded all 10 players.", LobbyStatus.Describe(first, null));
        Assert.True(calls.Count <= 6, calls.Count + " requests: " + string.Join("\n", calls));

        // Pressing it again right away is answered from the cache.
        var before = calls.Count;
        await LoadAll();
        Assert.Equal(before, calls.Count);
    }

    [Fact]
    public async Task Load_all_stops_asking_and_says_so_when_ubisoft_says_slow_down()
    {
        var calls = 0;
        using var store = Store();
        var data = Data(new StatusHandler(_ => { Interlocked.Increment(ref calls); return ((HttpStatusCode)429, "{}"); }), store);
        var match = await data.LookupNamesAsync(Lobby, "manual", CancellationToken.None, playlist: "Ranked");
        await data.LookupNamesAsync(Lobby, "manual", CancellationToken.None, playlist: "Ranked");
        Assert.Equal(1, calls);
        Assert.Contains("Rate limited by Ubisoft", LobbyStatus.Describe(match, data.StatsNotice));
        Assert.Equal(10, match.TeamA.Count + match.TeamB.Count);
    }
}
