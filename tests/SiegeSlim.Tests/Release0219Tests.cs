using System.Net;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class RankEmblemReaderTests
{
    const int Width = 1920;
    const int Height = 1080;
    static readonly string Ranks = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "SiegeSlim", "Assets", "ranks"));
    static readonly Lazy<RankEmblemReader> Reader = new(() => new RankEmblemReader(Art));

    static (byte[] Rgba, int Width, int Height)? Art(string slug)
    {
        using var file = File.OpenRead(Path.Combine(Ranks, slug + ".png"));
        return PngRgb.ReadRgba(file);
    }

    public static TheoryData<string, double> Layouts()
    {
        var data = new TheoryData<string, double>();
        foreach (var layout in new[] { "16:9", "3:2", "4:3" })
        foreach (var brightness in new[] { 1.0, 0.6 })
            data.Add(layout, brightness);
        return data;
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Every_emblem_reads_back_on_every_layout_even_when_dimmed(string layout, double brightness)
    {
        var preset = ScoreboardLayouts.All.Single(item => item.Name == layout);
        var slugs = RankEmblems.Files.Where(file => file != "unranked").ToArray();
        Assert.Equal(41, slugs.Length);
        for (var start = 0; start < slugs.Length; start += 10)
        {
            var set = slugs.Skip(start).Take(10).ToArray();
            var rgb = Board();
            for (var slot = 0; slot < set.Length; slot++) Draw(rgb, set[slot], preset, slot, brightness);
            var hits = Reader.Value.ReadRows(rgb, Width, Height, preset);
            for (var slot = 0; slot < set.Length; slot++) Assert.Equal(set[slot], hits[slot]?.Slug);
            for (var slot = set.Length; slot < 10; slot++) Assert.Null(hits[slot]);
        }
    }

    [Fact]
    public void Rows_without_an_emblem_never_get_a_guessed_rank()
    {
        var noisy = Board();
        var random = new Random(7);
        for (var i = 0; i < noisy.Length; i++) noisy[i] = (byte)(noisy[i] + random.Next(24));
        foreach (var preset in ScoreboardLayouts.All)
        {
            Assert.All(Reader.Value.ReadRows(Board(), Width, Height, preset), Assert.Null);
            Assert.All(Reader.Value.ReadRows(noisy, Width, Height, preset), Assert.Null);
        }
    }

    [Theory]
    [InlineData(8, 0.38, "copper")]     // the game draws Copper red
    [InlineData(21, 0.99, "copper")]    // the bundled art is brown
    [InlineData(28, 0.32, "bronze")]
    [InlineData(45, 0.43, "gold")]
    [InlineData(0, 0.01, "silver")]
    [InlineData(338, 0.97, "champion")]
    public void Hue_picks_the_tier(double hue, double sat, string tier) =>
        Assert.Equal(tier, RankEmblemReader.Tier((hue, sat)));

    [Fact]
    public void Ranks_stay_with_their_player_when_a_name_was_unreadable()
    {
        string[] names = ["a1a", "?", "c3c", "d4d", "e5e", "?", "g7g", "h8h", "i9i", "j0j"];
        string?[] ranks = ["gold-i", "copper-v", "silver-ii", null, "legend", "bronze-i", "emerald-v", "diamond-i", null, "gold-v"];
        Assert.Equal(["gold-i", "silver-ii", null, "legend"], ScannedRanks.ForTeam(names, ranks, 0));
        Assert.Equal(["emerald-v", "diamond-i", null, "gold-v"], ScannedRanks.ForTeam(names, ranks, 1));
    }

    [Fact]
    public void Emblem_is_hidden_before_the_name_is_read_and_other_rows_are_untouched()
    {
        var preset = ScoreboardLayouts.SixteenNine;
        var rgb = Board();
        Draw(rgb, "gold-iv", preset, 2, 1);
        var hits = Reader.Value.ReadRows(rgb, Width, Height, preset);
        var clean = ScannedRanks.HideEmblems(rgb, Width, Height, preset, hits);
        Assert.Equal(Board(), clean);
        Assert.NotEqual(rgb, clean);
    }

    static byte[] Board()
    {
        var rgb = new byte[Width * Height * 3];
        for (var i = 0; i < rgb.Length; i += 3) (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 27, 32);
        return rgb;
    }

    static void Draw(byte[] rgb, string slug, ScoreboardPreset preset, int slot, double brightness)
    {
        const int samples = 5;
        var art = Art(slug)!.Value;
        var w = RankEmblemReader.WidthOfScreen * Width;
        var h = RankEmblemReader.HeightOfStep * preset.Step * Height;
        var left = RankEmblemReader.CenterX * Width - w / 2 + slot % 3 - 1;
        var top = preset.Centers[slot] * Height - h / 2 + slot % 2;
        for (var y = (int)top - 1; y <= top + h + 1; y++)
        for (var x = (int)left - 1; x <= left + w + 1; x++)
        {
            double r = 0, g = 0, b = 0, a = 0;
            for (var sy = 0; sy < samples; sy++)
            for (var sx = 0; sx < samples; sx++)
            {
                var u = (x + (sx + 0.5) / samples - left) / w;
                var v = (y + (sy + 0.5) / samples - top) / h;
                if (u < 0 || v < 0 || u >= 1 || v >= 1) continue;
                // The drawn part of every 500 px emblem spans x 74-425 and y 20-479.
                var i = ((int)(20 + v * 459) * art.Width + (int)(74 + u * 351)) * 4;
                var alpha = art.Rgba[i + 3] / 255.0;
                r += art.Rgba[i] * alpha;
                g += art.Rgba[i + 1] * alpha;
                b += art.Rgba[i + 2] * alpha;
                a += alpha;
            }
            const int n = samples * samples;
            var o = (y * Width + x) * 3;
            rgb[o] = (byte)(rgb[o] * (1 - a / n) + r / n * brightness);
            rgb[o + 1] = (byte)(rgb[o + 1] * (1 - a / n) + g / n * brightness);
            rgb[o + 2] = (byte)(rgb[o + 2] * (1 - a / n) + b / n * brightness);
        }
    }
}

public class PlayerLookupTests
{
    const string Rank = """
        {"platform_families_full_profiles":[{"platform_family":"pc","board_ids_full_profiles":[
          {"board_id":"ranked","full_profiles":[{"profile":{"id":"p1","rank":28,"rank_points":3709,"max_rank":28,"max_rank_points":3709,"season_id":44},
            "season_statistics":{"kills":221,"deaths":158,"match_outcomes":{"wins":32,"losses":11}}}]}]}]}
        """;

    static SiegeData Data(HttpMessageHandler handler, LocalStore store, bool signedIn = true)
    {
        var ubi = new UbiClient(handler);
        ubi.Cache.Spacing = TimeSpan.Zero;
        var secrets = new MemorySecretStore();
        if (signedIn)
            secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        return new SiegeData(new StatsCcClient(() => null, new RouteHandler(_ => "{}")), ubi, store, secrets, new ArenyzeClient(() => null));
    }

    static LocalStore Store() => new(Path.Combine(Path.GetTempPath(), "siege-lookup-" + Guid.NewGuid().ToString("N") + ".db"));

    [Fact]
    public async Task Look_up_stats_uses_a_siege_session_and_fills_rank_and_level()
    {
        var trades = 0;
        var handler = new StatusHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            var app = req.Headers.GetValues("Ubi-AppId").Single();
            var auth = req.Headers.GetValues("Authorization").Single();
            if (path.Contains("/profiles/sessions", StringComparison.Ordinal))
            {
                trades++;
                Assert.Equal(UbiClient.GameAppId, app);
                Assert.Equal("ubi_v1 t=ticket", auth);
                return (HttpStatusCode.OK, """{"ticket":"game","sessionId":"g1","userId":"u1"}""");
            }
            // Ubisoft refuses rank requests that carry the launcher session. That was the bug.
            if (path.Contains("/skill/", StringComparison.Ordinal))
                return app == UbiClient.GameAppId && auth == "ubi_v1 t=game" ? (HttpStatusCode.OK, Rank) : (HttpStatusCode.Unauthorized, "{}");
            Assert.Equal(UbiClient.MainAppId, app);
            if (path.Contains("PClearanceLevel", StringComparison.Ordinal))
                return (HttpStatusCode.OK, """{"profiles":[{"profileId":"p1","stats":{"PClearanceLevel":{"value":"452"}}}]}""");
            return (HttpStatusCode.OK, """{"profiles":[{"profileId":"p1","userId":"u1","nameOnPlatform":"Alpha","platformType":"uplay"}]}""");
        });
        using var store = Store();
        var data = Data(handler, store);
        var row = await data.LookupPlayerAsync("Alpha", null, "Ranked", CancellationToken.None);
        Assert.False(row.Unknown);
        Assert.Contains("Emerald III", row.Flex);
        Assert.Equal("452", row.Level);
        Assert.Equal("43", row.Matches);
        Assert.Null(data.LookupProblem);
        await data.LookupPlayerAsync("Alpha", "p2", "Ranked", CancellationToken.None);
        Assert.Equal(1, trades);
    }

    [Fact]
    public async Task Failed_lookup_says_why()
    {
        using var store = Store();
        var signedOut = Data(new StatusHandler(_ => (HttpStatusCode.OK, "{}")), store, signedIn: false);
        Assert.True((await signedOut.LookupPlayerAsync("Alpha", null, null, CancellationToken.None)).Unknown);
        Assert.Contains("Sign in", signedOut.LookupProblem);

        var nobody = Data(new StatusHandler(_ => (HttpStatusCode.OK, """{"profiles":[]}""")), store);
        Assert.True((await nobody.LookupPlayerAsync("Alpha", null, null, CancellationToken.None)).Unknown);
        Assert.Contains("Alpha", nobody.LookupProblem);
    }

    [Fact]
    public async Task Dead_headshot_server_does_not_break_a_lookup_and_is_asked_once()
    {
        var calls = 0;
        using var client = new UbiClient(new OfflineHandler(() => calls++));
        client.Cache.Spacing = TimeSpan.Zero;
        var session = new UbiSession { Ticket = "ticket", SessionId = "sid" };
        Assert.Null(await client.SummarySafeAsync(session, "p1", "pc", CancellationToken.None));
        Assert.Null(await client.SummarySafeAsync(session, "p2", "pc", CancellationToken.None));
        Assert.Equal(1, calls);
    }

    sealed class OfflineHandler(Action seen) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            seen();
            throw new HttpRequestException("No such host is known.");
        }
    }
}
