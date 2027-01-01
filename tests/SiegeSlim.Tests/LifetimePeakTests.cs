using System.Net;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class LifetimePeakTests
{
    static string Ranked(int season, int rank, int rp, string mode = "pvp_ranked") =>
        $$$"""{"type":"season","stats":{"maxRank":{"value":{{{rank}}}},"maxRankPoints":{"value":{{{rp}}}}},"attributes":{"season":{{{season}}},"gamemode":"{{{mode}}}"}}""";

    static string Answer(string id, string name, params string[] segments) =>
        "{\"player\":{\"nameOnPlatform\":\"" + name + "\",\"platformType\":\"uplay\"},\"stats\":" + Boards(id)
        + ",\"seasons\":{\"data\":{\"segments\":[" + string.Join(',', segments) + "]}},\"meta\":{\"partial\":false,\"errors\":{}}}";

    static string Boards(params string[] ids) => "{\"platform_families_full_profiles\":[" + string.Join(',', ids.Select(id =>
        """{"platform_family":"pc","board_ids_full_profiles":[{"board_id":"ranked","full_profiles":[{"profile":{"id":"PID","rank":18,"rank_points":2750,"max_rank":19,"max_rank_points":2850,"season_id":44},"season_statistics":{"kills":20,"deaths":10,"match_outcomes":{"wins":3,"losses":1}}}]}]}""".Replace("PID", id))) + "]}";

    [Fact]
    public void Best_season_wins_and_mmr_seasons_and_casual_are_left_out()
    {
        var old = """{"type":"season","stats":{"maxMmr":{"value":5100}},"attributes":{"season":20,"gamemode":"pvp_ranked"}}""";
        var json = Answer("p1", "Alpha", old, Ranked(30, 31, 4009), Ranked(44, 19, 2850), Ranked(43, 33, 4225, "pvp_ranked_solo"), Ranked(41, 36, 4600, "pvp_casual"));
        var peak = SavedPeak.FromArenyze(JsonRead.ParseObj(json), 44)!;
        Assert.Equal((33, 4225, 44), (peak.Rank, peak.Rp, peak.Season));
        Assert.True(peak.Best(null)!.Lifetime);
        // A better current season still counts.
        Assert.Equal(4300, peak.Best(UbiRanks.Chip(34, 4300))!.Rp);
        Assert.Equal(4225, SavedPeak.Parse(peak.ToJson())!.Rp);
    }

    [Fact]
    public void An_answer_without_seasons_is_not_taken_as_a_peak()
    {
        Assert.Null(SavedPeak.FromArenyze(JsonRead.ParseObj("""{"stats":{}}"""), 44));
        Assert.Null(SavedPeak.FromArenyze(JsonRead.ParseObj("""{"seasons":{"data":{"segments":[]}},"meta":{"errors":{"seasons":"timeout"}}}"""), 44));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Max_shows_the_best_season_ever_and_asks_once_per_player(bool key)
    {
        string[] lobby = ["Alpha", "Bravo", "Charlie"];
        var asked = 0;
        var ubi = new UbiClient(new StatusHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("/profiles/sessions", StringComparison.Ordinal)) return (HttpStatusCode.OK, """{"ticket":"game","sessionId":"g1","userId":"u1"}""");
            if (path.Contains("namesOnPlatform", StringComparison.Ordinal))
                return (HttpStatusCode.OK, "{\"profiles\":[" + string.Join(',', lobby.Select((n, i) => $$"""{"profileId":"p{{i}}","userId":"p{{i}}","nameOnPlatform":"{{n}}","platformType":"uplay"}""")) + "]}");
            if (path.Contains("full_profiles", StringComparison.Ordinal)) return (HttpStatusCode.OK, Boards("p0", "p1", "p2"));
            return (HttpStatusCode.NotFound, "{}");
        }));
        ubi.Cache.Spacing = TimeSpan.Zero;
        var areny = new ArenyzeClient(() => key ? "test-key" : null, new StatusHandler(req =>
        {
            Interlocked.Increment(ref asked);
            var path = req.RequestUri!.PathAndQuery;
            if (path.Contains("Alpha", StringComparison.Ordinal)) return (HttpStatusCode.OK, Answer("p0", "Alpha", Ranked(31, 34, 4351), Ranked(44, 19, 2850)));
            // Somebody else now has this name.
            if (path.Contains("Bravo", StringComparison.Ordinal)) return (HttpStatusCode.OK, Answer("other", "Bravo", Ranked(31, 36, 4800)));
            return (HttpStatusCode.NotFound, "{}");
        }));
        areny.Cache.Spacing = TimeSpan.Zero;
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "ticket", UbiSessionId = "sid", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1), ArenyzeApiKey = key ? "test-key" : null });
        using var store = new LocalStore(Path.Combine(Path.GetTempPath(), "siege-peak-" + Guid.NewGuid().ToString("N") + ".db"));
        var data = new SiegeData(new StatsCcClient(() => null, new RouteHandler(_ => "{}")), ubi, store, secrets, areny);

        var match = await data.LookupNamesAsync(lobby, "manual", CancellationToken.None, playlist: "Ranked");
        await data.EnrichLobbyAsync(match, "Ranked", _ => { }, CancellationToken.None);
        var rows = match.TeamA;
        Assert.Contains(key ? "4,351" : "2,850", rows[0].MaxRank);
        Assert.StartsWith(key ? "Lifetime peak" : "Peak this season", rows[0].MaxTip);
        Assert.All(rows.Skip(1).Take(2), row => { Assert.Contains("2,850", row.MaxRank); Assert.StartsWith("Peak this season", row.MaxTip); });
        Assert.Equal(key ? 3 : 0, asked);

        // Next match: the saved peak shows at once, and only the two without one are asked again.
        var again = await data.LookupNamesAsync(lobby, "manual", CancellationToken.None, playlist: "Ranked");
        Assert.Contains(key ? "4,351" : "2,850", again.TeamA[0].MaxRank);
        await data.EnrichLobbyAsync(again, "Ranked", _ => { }, CancellationToken.None);
        Assert.Equal(key ? 5 : 0, asked);
    }
}