using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

/// <summary>
/// Optional Arenyze Rainbow Six API. The key stays on this PC and is sent only as the api-key header.
/// </summary>
public sealed class ArenyzeClient : IDisposable
{
    public const string BaseUrl = "https://public-api.arenyze.com/r6/api";
    readonly HttpClient _http;
    readonly Func<string?> _apiKey;

    public StatsCache Cache { get; }
    public int? RateLimitRemaining { get; private set; }
    public int? QuotaUsed { get; private set; }

    public ArenyzeClient(Func<string?> apiKey, HttpMessageHandler? handler = null, string? cacheDirectory = null)
    {
        _apiKey = apiKey;
        Cache = new StatsCache(cacheDirectory) { HostName = "Arenyze", Spacing = TimeSpan.FromMilliseconds(250) };
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(6);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("SiegeMaster/0.2.1");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public string? Notice => Cache.Notice;

    public bool HasKey => !string.IsNullOrWhiteSpace(_apiKey());

    /// <param name="keep">False when the caller saves what it needs, so a whole lobby does not fill the disk cache.</param>
    public Task<string> ProfileAsync(string name, string platformType, CancellationToken ct, bool keep = true) =>
        GetAsync("/v2/profile?nameOnPlatform=" + Uri.EscapeDataString(name) + "&platformType=" + Uri.EscapeDataString(Platform(platformType)), TimeSpan.FromMinutes(10), ct, keep);

    public Task<string> OperatorsAsync(string name, string platformType, string? seasonYear, string? modes, CancellationToken ct)
    {
        var q = "/v2/operators?nameOnPlatform=" + Uri.EscapeDataString(name) + "&platformType=" + Uri.EscapeDataString(Platform(platformType));
        if (!string.IsNullOrWhiteSpace(seasonYear)) q += "&seasonYear=" + Uri.EscapeDataString(seasonYear);
        if (!string.IsNullOrWhiteSpace(modes)) q += "&modes=" + Uri.EscapeDataString(modes);
        return GetAsync(q, TimeSpan.FromMinutes(15), ct);
    }

    public Task<string> LeaderboardAsync(string platform, int page, CancellationToken ct) =>
        GetAsync("/v2/leaderboard?page=" + Math.Clamp(page, 1, 50) + "&platform=" + Uri.EscapeDataString(BoardPlatform(platform)), TimeSpan.FromMinutes(5), ct);

    static string Platform(string? platform) => GamePlatforms.Normalize(platform) switch
    {
        "xbl" => "xbl",
        "psn" => "psn",
        _ => "uplay",
    };

    static string BoardPlatform(string? platform) => GamePlatforms.Normalize(platform) switch
    {
        "xbl" => "xbl",
        "psn" => "psn",
        _ => "pc",
    };

    async Task<string> GetAsync(string path, TimeSpan ttl, CancellationToken ct, bool keep = true)
    {
        if (!HasKey) throw new ApiException("Add a free Arenyze API key in Settings to use this source.", 401, "missing_arenyze");
        return await Cache.GetAsync(path, ttl, token => SendAsync(path, token), ct, keep).ConfigureAwait(false);
    }

    async Task<string> SendAsync(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
        var key = _apiKey();
        if (!string.IsNullOrWhiteSpace(key))
            req.Headers.TryAddWithoutValidation("api-key", key.Trim());
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        ReadLimits(res);
        var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (res.IsSuccessStatusCode) return text;
        TimeSpan? retry = res.Headers.RetryAfter?.Delta;
        if (retry is null && res.Headers.RetryAfter?.Date is DateTimeOffset when)
            retry = when - DateTimeOffset.UtcNow;
        var message = res.StatusCode == System.Net.HttpStatusCode.TooManyRequests
            ? "Arenyze asked us to slow down."
            : "Arenyze returned " + (int)res.StatusCode;
        throw new ApiException(message, (int)res.StatusCode, null, retry);
    }

    void ReadLimits(HttpResponseMessage res)
    {
        if (TryHeader(res, "X-RateLimit-Remaining", out var remaining)) RateLimitRemaining = remaining;
        if (TryHeader(res, "X-Quota-Used", out var used)) QuotaUsed = used;
        if (RateLimitRemaining is 0)
            Cache.Notice = "Arenyze quota is used up. Cached pages stay available.";
    }

    static bool TryHeader(HttpResponseMessage res, string name, out int value)
    {
        value = 0;
        if (!res.Headers.TryGetValues(name, out var values)) return false;
        return int.TryParse(values.FirstOrDefault(), out value);
    }

    public void Dispose() => _http.Dispose();
}
