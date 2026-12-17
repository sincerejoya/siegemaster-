using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

public sealed class StatsCcClient : IDisposable
{
    public const string BaseUrl = "https://api.stats.cc/siege";
    readonly HttpClient _http;
    readonly Func<string?> _apiKey;

    public StatsCache Cache { get; }

    public StatsCcClient(Func<string?> apiKey, HttpMessageHandler? handler = null, string? cacheDirectory = null)
    {
        _apiKey = apiKey;
        Cache = new StatsCache(cacheDirectory);
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("SiegeMaster/0.1.13");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public string? Notice => Cache.Notice;

    public void Invalidate() => Cache.Invalidate();

    public Task<string> GetConfigAsync(CancellationToken ct) => SendAsync(HttpMethod.Get, "/v2/config", null, ct);
    public Task<string> SearchAsync(string query, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, "/v2/profiles/search?query=" + Uri.EscapeDataString(query) + "&limit=8", null, ct);
    public Task<string> ProfileByNameAsync(string platform, string username, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(platform)}/{Uri.EscapeDataString(username)}", null, ct);
    public Task<string> ProfileAsync(string id, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, "/v2/profiles/" + Uri.EscapeDataString(id), null, ct);
    public Task<string> SummaryAsync(string id, string? playlist, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct)
    {
        var q = new List<string>();
        if (!string.IsNullOrEmpty(playlist)) q.Add("playlist=" + Uri.EscapeDataString(playlist));
        if (start is not null) q.Add("start_date=" + Uri.EscapeDataString(start.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")));
        if (end is not null) q.Add("end_date=" + Uri.EscapeDataString(end.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")));
        var suffix = q.Count == 0 ? "" : "?" + string.Join('&', q);
        return SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(id)}/summary{suffix}", null, ct);
    }
    public Task<string> OperatorsAsync(string id, string? season, string? playlist, string? map, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(id)}/operators{Query(season, playlist, map)}", null, ct);
    public Task<string> MapsAsync(string id, string? season, string? playlist, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(id)}/maps{Query(season, playlist, null)}", null, ct);
    public Task<string> MatchesAsync(string id, string? season, string? playlist, string? map, int limit, CancellationToken ct)
    {
        var q = Query(season, playlist, map);
        q = string.IsNullOrEmpty(q) ? $"?limit={limit}" : q + $"&limit={limit}";
        return SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(id)}/matches{q}", null, ct);
    }
    public Task<string> SessionsAsync(string id, string? playlist, CancellationToken ct)
    {
        var q = string.IsNullOrEmpty(playlist) ? "" : "?playlist=" + Uri.EscapeDataString(playlist);
        return SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(id)}/sessions{q}", null, ct);
    }
    public Task<string> EncountersAsync(string id, string? season, string? playlist, CancellationToken ct)
    {
        var q = Query(season, playlist, null);
        q = string.IsNullOrEmpty(q) ? "?limit=20" : q + "&limit=20";
        return SendAsync(HttpMethod.Get, $"/v2/profiles/{Uri.EscapeDataString(id)}/encounters{q}", null, ct);
    }
    public Task<string> MatchAsync(string id, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, "/v2/matches/" + Uri.EscapeDataString(id), null, ct);
    public Task<string> UpdateAsync(string id, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, $"/v2/profiles/{Uri.EscapeDataString(id)}/update", "", ct);
    public Task<string> LeaderboardAsync(BoardDefinition board, string stat, string platform, string? season, int page, CancellationToken ct)
    {
        var q = $"stat={Uri.EscapeDataString(stat)}&platform={Uri.EscapeDataString(platform)}&page={page}&per_page=25";
        if (!string.IsNullOrEmpty(season)) q += "&season=" + Uri.EscapeDataString(season);
        var path = board.Route switch
        {
            "playlist" => $"/v2/leaderboards/playlists/{Uri.EscapeDataString(board.Playlist ?? board.Id)}?{q}",
            "standard" => $"/v2/leaderboards/standard?{q}",
            "level" => $"/v2/leaderboards/level?platform={Uri.EscapeDataString(platform)}&page={page}&per_page=25",
            _ => $"/v2/leaderboards/ranked?{q}",
        };
        return SendAsync(HttpMethod.Get, path, null, ct);
    }
    public Task<string> DistributionAsync(string? season, string platform, string? playlist, CancellationToken ct)
    {
        var q = $"platform={Uri.EscapeDataString(platform)}";
        if (!string.IsNullOrEmpty(season)) q += "&season=" + Uri.EscapeDataString(season);
        if (!string.IsNullOrEmpty(playlist)) q += "&playlist=" + Uri.EscapeDataString(playlist);
        return SendAsync(HttpMethod.Get, "/v2/distributions/ranks?" + q, null, ct);
    }

    static string Query(string? season, string? playlist, string? map)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(season)) parts.Add("season=" + Uri.EscapeDataString(season));
        if (!string.IsNullOrEmpty(playlist)) parts.Add("playlist=" + Uri.EscapeDataString(playlist));
        if (!string.IsNullOrEmpty(map)) parts.Add("map=" + Uri.EscapeDataString(map));
        return parts.Count == 0 ? "" : "?" + string.Join('&', parts);
    }

    static TimeSpan TtlFor(string path)
    {
        if (path.Contains("/config", StringComparison.Ordinal)) return TimeSpan.FromHours(12);
        if (path.Contains("/leaderboards", StringComparison.Ordinal)) return TimeSpan.FromMinutes(10);
        if (path.Contains("/distributions", StringComparison.Ordinal)) return TimeSpan.FromMinutes(15);
        if (path.Contains("/matches", StringComparison.Ordinal)) return TimeSpan.FromMinutes(10);
        return TimeSpan.FromMinutes(15);
    }

    async Task<string> SendAsync(HttpMethod method, string path, string? body, CancellationToken ct)
    {
        if (method == HttpMethod.Get)
            return await Cache.GetAsync(path, TtlFor(path), token => SendOnce(method, path, null, token), ct).ConfigureAwait(false);
        await Cache.PaceAsync(ct).ConfigureAwait(false);
        return await SendOnce(method, path, body, ct).ConfigureAwait(false);
    }

    async Task<string> SendOnce(HttpMethod method, string path, string? body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, BaseUrl + path);
        var key = _apiKey();
        if (!string.IsNullOrWhiteSpace(key))
            req.Headers.TryAddWithoutValidation("x-api-key", key.Trim());
        if (body is not null)
            req.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (res.IsSuccessStatusCode) return text;
        string? kind = null;
        string message = res.ReasonPhrase ?? "Request failed";
        try
        {
            var o = JsonNode.Parse(text) as JsonObject;
            kind = o?["kind"]?.ToString();
            if (o?["message"]?.ToString() is { Length: > 0 } m) message = m;
        }
        catch { /* body was not JSON */ }
        TimeSpan? retry = null;
        if (res.Headers.RetryAfter?.Delta is TimeSpan d) retry = d;
        throw new ApiException(message, (int)res.StatusCode, kind, retry);
    }

    public void Dispose() => _http.Dispose();
}
