using System.Text;
using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

/// <summary>
/// Talks only to Ubisoft's public web services with a session the user creates
/// in the app. Public client ids below are the same identifiers Ubisoft Connect
/// ships on PC. They are not secrets. Passwords and tickets are never hardcoded.
/// </summary>
public sealed class UbiClient : IDisposable
{
    public const string MainAppId = "f68a4bb5-608a-4ff2-8123-be8ef797e0a6";
    /// <summary>Siege's own app id. Ubisoft only serves the skill (rank) endpoints to a session opened for the game.</summary>
    public const string GameAppId = "e3d5ea9e-50bd-43b7-88bf-39794f4e3d40";
    public const string DataDevAppId = "3587dcbb-7f81-457c-9781-0e3f29f6f56a";
    public const string R6SpaceId = "0d2ae42d-4c27-4cb7-af6c-2099062302bb";
    public const string SessionUserAgent = "UbiServices_SDK_2022.Release.39_PC64_ansi_static";
    const string Host = "https://public-ubiservices.ubi.com";
    const string DataDevHost = "https://prod.datadev.ubisoft.com";

    readonly HttpClient _http;
    readonly SemaphoreSlim _refreshGate = new(1, 1);
    readonly SemaphoreSlim _gameGate = new(1, 1);
    UbiSession? _game;
    string? _gameParent;
    volatile bool _dataDevDown;

    public StatsCache Cache { get; }
    public Action<UbiSession>? SessionRefreshed { get; set; }
    public bool SessionExpired { get; private set; }
    public void MarkExpired() => SessionExpired = true;
    public void MarkSignedIn() => SessionExpired = false;

    public UbiClient(HttpMessageHandler? handler = null, string? cacheDirectory = null)
    {
        Cache = new StatsCache(cacheDirectory) { HostName = "Ubisoft", Spacing = TimeSpan.FromMilliseconds(120) };
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(8);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(SessionUserAgent);
    }

    public string? Notice => Cache.Notice;

    public Task<UbiSession> LoginAsync(string email, string password, CancellationToken ct)
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(email.Trim() + ":" + password));
        return SessionAsync(MainAppId, "Basic " + basic, null, ct);
    }

    public Task<UbiSession> CompleteTwoFactorAsync(string twoFactorTicket, string code, CancellationToken ct) =>
        SessionAsync(MainAppId, "ubi_2fa_v1 t=" + twoFactorTicket, NormalizeCode(code), ct);

    public Task<UbiSession> RememberAsync(string rememberTicket, CancellationToken ct) =>
        SessionAsync(MainAppId, "rm_v1 t=" + rememberTicket, null, ct);

    public static string NormalizeCode(string? code) =>
        new string((code ?? "").Where(char.IsDigit).ToArray());

    public async Task<UbiSession> ExchangeAsync(UbiSession session, string appId, CancellationToken ct)
    {
        if (session.AppId == appId && session.Ticket is not null) return session;
        if (session.Ticket is null) throw new ApiException("Ubisoft session has no ticket.", 401);
        var exchanged = await SessionAsync(appId, "ubi_v1 t=" + session.Ticket, null, ct).ConfigureAwait(false);
        exchanged.Email = session.Email;
        return exchanged;
    }

    public async Task<PresenceSnapshot> PresenceAsync(UbiSession session, CancellationToken ct)
    {
        var snap = new PresenceSnapshot { SignedIn = session.Ticket is not null, Activity = "" };
        if (session.Ticket is null || session.UserId is null) return snap;
        try
        {
            var raw = await GetAsync(session, $"/v1/users/onlineStatuses?userIds={session.UserId}", ct).ConfigureAwait(false);
            var text = raw.ToJsonString();
            snap.Online = text.Contains("online", StringComparison.OrdinalIgnoreCase);
            snap.InSiege = text.Contains(R6SpaceId, StringComparison.OrdinalIgnoreCase);
        }
        catch (ApiException)
        {
            snap.Activity = "Presence is unavailable.";
        }

        try
        {
            var profileId = session.ProfileId ?? session.UserId;
            var state = await GetAsync(session, $"/v1/profiles/{profileId}/matches/precise/matchstate?platform=PC", ct).ConfigureAwait(false);
            var blob = state.ToJsonString();
            if (blob.Contains("inprogress", StringComparison.OrdinalIgnoreCase)
                || blob.Contains("in_progress", StringComparison.OrdinalIgnoreCase)
                || blob.Contains("ongoing", StringComparison.OrdinalIgnoreCase)
                || blob.Contains("\"matched\"", StringComparison.OrdinalIgnoreCase))
            {
                snap.Phase = "match";
                snap.InSiege = true;
            }
            CollectNames(state, snap.Names);
        }
        catch (ApiException ex) when (ex.Status is 404 or 400 or 403 or 405)
        {
            if (ex.Status == 405)
                throw;
        }

        if (snap.Phase == "unknown")
            snap.Phase = snap.InSiege ? "other" : snap.Online ? "menu" : "offline";
        if (string.IsNullOrEmpty(snap.Activity))
            snap.Activity = snap.Phase switch
            {
                "match" => "Ubisoft reports you are in a match. The public API does not include the lobby roster.",
                "menu" => "In menu",
                "offline" => "Offline",
                "other" => "In Rainbow Six Siege",
                _ => "Presence unknown",
            };
        return snap;
    }

    public async Task<PlayerHeader?> LookupAsync(UbiSession session, string name, GameCatalog? cat, CancellationToken ct)
    {
        var found = await LookupNamesAsync(session, [name], "uplay", ct).ConfigureAwait(false);
        var profile = found.FirstOrDefault();
        if (profile is null) return null;
        var boards = await FullProfilesAsync(session, [profile.ProfileId], ct).ConfigureAwait(false);
        var level = await LevelSafeAsync(session, profile.ProfileId, ct).ConfigureAwait(false);
        return UbiSkillParser.Header(profile, boards, level);
    }

    public static string NamesOnPlatformPath(IReadOnlyList<string> names, string platformType)
    {
        var clean = ScoreboardText.LookupNames(names).Take(50).ToList();
        var joined = string.Join(',', clean.Select(Uri.EscapeDataString));
        var platform = platformType is "xbl" or "psn" ? platformType : "uplay";
        return "/v3/profiles?namesOnPlatform=" + joined + "&platformType=" + platform;
    }

    public async Task<List<UbiProfileRef>> LookupNamesAsync(UbiSession session, IReadOnlyList<string> names, string platformType, CancellationToken ct)
    {
        var clean = ScoreboardText.LookupNames(names).Take(50).ToList();
        if (clean.Count == 0) return [];
        var raw = await GetAsync(session, NamesOnPlatformPath(clean, platformType), ct).ConfigureAwait(false);
        return UbiSkillParser.Profiles(raw);
    }

    public async Task<List<UbiProfileRef>> LinkedProfilesAsync(UbiSession session, string userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId)) return [];
        var raw = await GetAsync(session, "/v3/profiles?userId=" + Uri.EscapeDataString(userId), ct).ConfigureAwait(false);
        var list = UbiSkillParser.Profiles(raw);
        if (list.Count > 0) return list;
        raw = await GetAsync(session, "/v3/profiles?userIds=" + Uri.EscapeDataString(userId), ct).ConfigureAwait(false);
        return UbiSkillParser.Profiles(raw);
    }

    public async Task<List<UbiProfileRef>> ProfilesByIdsAsync(UbiSession session, IReadOnlyList<string> profileIds, CancellationToken ct)
    {
        var ids = profileIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
        if (ids.Count == 0) return [];
        var raw = await GetAsync(session, "/v3/profiles?profileIds=" + string.Join(',', ids.Select(Uri.EscapeDataString)), ct).ConfigureAwait(false);
        return UbiSkillParser.Profiles(raw);
    }

    public async Task<List<SkillBoard>> FullProfilesAsync(UbiSession session, IReadOnlyList<string> profileIds, CancellationToken ct)
    {
        var ids = profileIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
        if (ids.Count == 0) return [];
        var raw = await GetAsync(session,
            $"/v2/spaces/{R6SpaceId}/title/r6s/skill/full_profiles?platform_families=console,pc&profile_ids=" + string.Join(',', ids.Select(Uri.EscapeDataString)),
            ct).ConfigureAwait(false);
        return UbiSkillParser.FullProfiles(raw.ToJsonString());
    }

    public async Task<List<SkillBoard>> ArchivedAsync(UbiSession session, string profileId, CancellationToken ct) =>
        await ArchivedAsync(session, [profileId], ct).ConfigureAwait(false);

    public async Task<List<SkillBoard>> ArchivedAsync(UbiSession session, IReadOnlyList<string> profileIds, CancellationToken ct)
    {
        var ids = profileIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
        if (ids.Count == 0) return [];
        var raw = await GetAsync(session,
            $"/v2/spaces/{R6SpaceId}/title/r6s/skill/archived_profile?platform_families=console,pc&profile_ids=" + string.Join(',', ids.Select(Uri.EscapeDataString)),
            ct).ConfigureAwait(false);
        return UbiSkillParser.Archived(raw.ToJsonString());
    }

    volatile bool _archiveGone;

    public async Task<List<SkillBoard>> ArchivedSafeAsync(UbiSession session, IReadOnlyList<string> profileIds, CancellationToken ct)
    {
        if (_archiveGone) return [];
        try
        {
            return await ArchivedAsync(session, profileIds, ct).ConfigureAwait(false);
        }
        catch (ApiException ex) when (ex.Status == 404)
        {
            // Ubisoft removed this page. Asking again for every player only wastes requests.
            _archiveGone = true;
            return [];
        }
        catch (ApiException)
        {
            return [];
        }
        catch (OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>Clearance levels for up to 50 players in one call.</summary>
    public async Task<Dictionary<string, int>> LevelsAsync(UbiSession session, IReadOnlyList<string> profileIds, CancellationToken ct)
    {
        var ids = profileIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
        if (ids.Count == 0) return new(StringComparer.OrdinalIgnoreCase);
        var raw = await GetAsync(session,
            "/v1/profiles/stats?profileIds=" + string.Join(',', ids.Select(Uri.EscapeDataString)) + "&spaceId=" + R6SpaceId + "&statNames=PClearanceLevel",
            ct).ConfigureAwait(false);
        return UbiSkillParser.Levels(raw);
    }

    public async Task<int> LevelSafeAsync(UbiSession session, string profileId, CancellationToken ct)
    {
        try
        {
            var levels = await LevelsAsync(session, [profileId], ct).ConfigureAwait(false);
            return levels.GetValueOrDefault(profileId);
        }
        catch (ApiException)
        {
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
    }

    public async Task<double?> SummarySafeAsync(UbiSession session, string profileId, string platform, CancellationToken ct)
    {
        try
        {
            var ubiPlatform = GamePlatforms.Normalize(platform) switch
            {
                "xbl" => "xbl",
                "psn" => "psn",
                _ => "uplay",
            };
            foreach (var path in SummaryPaths(profileId, ubiPlatform))
            {
                try
                {
                    var raw = await GetDataDevAsync(session, path, ct).ConfigureAwait(false);
                    var hs = UbiSkillParser.Headshot(raw.ToJsonString());
                    if (hs is not null) return hs;
                }
                catch (ApiException)
                {
                    // try the next documented DataDev path
                }
            }
            return null;
        }
        catch (ApiException)
        {
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<PlayerHeader?> LookupProfileAsync(UbiSession session, string profileId, CancellationToken ct)
    {
        var raw = await GetAsync(session, "/v3/profiles?profileIds=" + Uri.EscapeDataString(profileId), ct).ConfigureAwait(false);
        var profiles = raw["profiles"] as JsonArray;
        var first = profiles?.FirstOrDefault() as JsonObject;
        if (first is null) return null;
        var id = JsonRead.Str(first, "profileId") ?? profileId;
        var username = JsonRead.Str(first, "nameOnPlatform");
        if (!ProfileNames.IsAccountName(username)) return null;
        return new PlayerHeader
        {
            ProfileId = id,
            UserId = JsonRead.Str(first, "userId") ?? id,
            Username = username!.Trim(),
            Platform = "pc",
        };
    }

    static void CollectNames(JsonNode? node, List<string> names)
    {
        if (node is JsonObject o)
        {
            var n = JsonRead.Str(o, "nameOnPlatform") ?? JsonRead.Str(o, "username");
            if (!string.IsNullOrWhiteSpace(n) && ScoreboardText.IsName(n) && !names.Contains(n, StringComparer.OrdinalIgnoreCase))
                names.Add(n);
            foreach (var kv in o) CollectNames(kv.Value, names);
        }
        else if (node is JsonArray a)
        {
            foreach (var item in a) CollectNames(item, names);
        }
    }

    async Task<JsonObject> GetAsync(UbiSession session, string path, CancellationToken ct)
    {
        var text = await Cache.GetAsync(path, TtlFor(path), token => SendAsync(session, path, token), ct).ConfigureAwait(false);
        return JsonNode.Parse(text) as JsonObject ?? new JsonObject();
    }

    static IEnumerable<string> SummaryPaths(string profileId, string platform)
    {
        var id = Uri.EscapeDataString(profileId);
        yield return "/v1/playerstats/" + platform + "/" + id + "?aggregation=summary&view=seasonal&gameMode=all";
        yield return "/v1/users/" + id + "/playerstats?aggregation=summary&view=seasonal";
        yield return "/v1/profiles/" + id + "/playerstats?aggregation=summary&view=seasonal";
    }

    async Task<JsonObject> GetDataDevAsync(UbiSession session, string path, CancellationToken ct)
    {
        var text = await Cache.GetAsync("datadev:" + path, TimeSpan.FromMinutes(15), token => SendDataDevAsync(session, path, token), ct).ConfigureAwait(false);
        var node = JsonNode.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
        if (node is JsonObject obj) return obj;
        return new JsonObject { ["items"] = node };
    }

    static TimeSpan TtlFor(string path)
    {
        if (path.Contains("archived_profile", StringComparison.Ordinal)) return TimeSpan.FromDays(14);
        if (path.Contains("/skill/", StringComparison.Ordinal)) return TimeSpan.FromMinutes(5);
        if (path.Contains("/profiles", StringComparison.Ordinal)) return TimeSpan.FromMinutes(30);
        return TimeSpan.FromMinutes(10);
    }

    static bool NeedsGameSession(string path) => path.Contains("/title/r6s/skill/", StringComparison.Ordinal);

    async Task<string> SendSkillAsync(UbiSession session, string path, CancellationToken ct)
    {
        await EnsureFreshAsync(session, ct).ConfigureAwait(false);
        var game = await GameSessionAsync(session, null, ct).ConfigureAwait(false);
        try
        {
            return await SendOnceAsync(game, path, ct).ConfigureAwait(false);
        }
        catch (ApiException ex) when (ex.Status == 401)
        {
            game = await GameSessionAsync(session, game, ct).ConfigureAwait(false);
            return await SendOnceAsync(game, path, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Trades the signed-in session for a Siege one and keeps it in memory. Pass the rejected one to renew it.</summary>
    async Task<UbiSession> GameSessionAsync(UbiSession session, UbiSession? rejected, CancellationToken ct)
    {
        await _gameGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_game is { IsFresh: true } && !ReferenceEquals(_game, rejected) && _gameParent == session.Ticket)
                return _game;
            UbiSession game;
            try
            {
                game = await ExchangeAsync(session, GameAppId, ct).ConfigureAwait(false);
            }
            catch (ApiException ex) when (ex.Status is 401 or 403)
            {
                if (!await TryRefreshAsync(session, ct, force: true).ConfigureAwait(false))
                    throw new ApiException("Ubisoft session expired — sign in again in Settings", 401);
                game = await ExchangeAsync(session, GameAppId, ct).ConfigureAwait(false);
            }
            _game = game;
            _gameParent = session.Ticket;
            return game;
        }
        finally
        {
            _gameGate.Release();
        }
    }

    async Task<string> SendAsync(UbiSession session, string path, CancellationToken ct)
    {
        if (NeedsGameSession(path)) return await SendSkillAsync(session, path, ct).ConfigureAwait(false);
        await EnsureFreshAsync(session, ct).ConfigureAwait(false);
        try
        {
            return await SendOnceAsync(session, path, ct).ConfigureAwait(false);
        }
        catch (ApiException ex) when (ex.Status == 401)
        {
            if (!await TryRefreshAsync(session, ct, force: true).ConfigureAwait(false))
                throw new ApiException("Ubisoft session expired — sign in again in Settings", 401);
            return await SendOnceAsync(session, path, ct).ConfigureAwait(false);
        }
    }

    async Task<string> SendOnceAsync(UbiSession session, string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Host + path);
        Apply(req, session);
        try
        {
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                TimeSpan? retry = res.Headers.RetryAfter?.Delta;
                throw new ApiException("Ubisoft returned " + (int)res.StatusCode, (int)res.StatusCode, null, retry);
            }
            return string.IsNullOrWhiteSpace(text) ? "{}" : text;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException("Ubisoft took too long to respond.", 408);
        }
        catch (HttpRequestException)
        {
            throw Unreachable();
        }
    }

    static ApiException Unreachable() => new("Could not reach Ubisoft. Check your internet connection.", 503);

    async Task EnsureFreshAsync(UbiSession session, CancellationToken ct)
    {
        if (session.Expiration is DateTimeOffset expires && expires <= DateTimeOffset.UtcNow.AddMinutes(5))
            await TryRefreshAsync(session, ct).ConfigureAwait(false);
    }

    async Task<bool> TryRefreshAsync(UbiSession session, CancellationToken ct, bool force = false)
    {
        if (string.IsNullOrWhiteSpace(session.RememberTicket))
        {
            SessionExpired = true;
            return false;
        }
        var before = session.Ticket;
        await _refreshGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!string.Equals(session.Ticket, before, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(session.Ticket))
                return true;
            if (!force && session.Expiration is DateTimeOffset expires && expires > DateTimeOffset.UtcNow.AddMinutes(5) && !string.IsNullOrWhiteSpace(session.Ticket))
                return true;
            var refreshed = await RememberAsync(session.RememberTicket, ct).ConfigureAwait(false);
            session.Ticket = refreshed.Ticket;
            session.SessionId = refreshed.SessionId;
            session.Expiration = refreshed.Expiration;
            session.RememberTicket = refreshed.RememberTicket ?? session.RememberTicket;
            session.UserId = refreshed.UserId ?? session.UserId;
            session.ProfileId = refreshed.ProfileId ?? session.ProfileId;
            session.Name = refreshed.Name ?? session.Name;
            SessionExpired = false;
            SessionRefreshed?.Invoke(session);
            return !string.IsNullOrWhiteSpace(session.Ticket);
        }
        catch (ApiException ex) when (ex.Status is 401 or 403)
        {
            SessionExpired = true;
            return false;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    async Task<UbiSession> SessionAsync(string appId, string authorization, string? twoFactorCode, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, Host + "/v3/profiles/sessions");
        req.Headers.TryAddWithoutValidation("Ubi-AppId", appId);
        req.Headers.TryAddWithoutValidation("Authorization", authorization);
        req.Headers.TryAddWithoutValidation("Ubi-RequestedPlatformType", "uplay");
        req.Headers.TryAddWithoutValidation("User-Agent", SessionUserAgent);
        if (!string.IsNullOrEmpty(twoFactorCode))
            req.Headers.TryAddWithoutValidation("Ubi-2faCode", twoFactorCode);
        req.Content = new StringContent("{\"rememberMe\":true}", Encoding.UTF8, "application/json");
        HttpResponseMessage sent;
        try { sent = await _http.SendAsync(req, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ApiException("Ubisoft took too long to respond.", 408); }
        catch (HttpRequestException) { throw Unreachable(); }
        using var res = sent;
        var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            throw new ApiException(LoginFailureMessage((int)res.StatusCode, text), (int)res.StatusCode);
        var o = JsonNode.Parse(text) as JsonObject ?? throw new ApiException("Empty Ubisoft session.", 500);
        var session = new UbiSession
        {
            AppId = appId,
            Ticket = JsonRead.Str(o, "ticket"),
            SessionId = JsonRead.Str(o, "sessionId"),
            RememberTicket = JsonRead.Str(o, "rememberMeTicket"),
            TwoFactorTicket = JsonRead.Str(o, "twoFactorAuthenticationTicket"),
            CodePreference = JsonRead.Str(o, "codeGenerationPreference"),
            UserId = JsonRead.Str(o, "userId"),
            Name = JsonRead.Str(o, "nameOnPlatform"),
            Expiration = JsonRead.Time(o, "expiration"),
        };
        if (session.NeedsTwoFactor) return session;
        if (string.IsNullOrWhiteSpace(session.Ticket) || string.IsNullOrWhiteSpace(session.SessionId))
            throw new ApiException("Ubisoft did not return a session ticket.", 502);
        if (session.Ticket is not null && session.UserId is null)
        {
            try
            {
                var me = await GetAsync(session, "/v3/users/me", ct).ConfigureAwait(false);
                session.UserId = JsonRead.Str(me, "userId") ?? session.UserId;
                session.Name ??= JsonRead.Str(me, "nameOnPlatform");
                var profiles = await GetAsync(session, "/v3/profiles?userids=" + session.UserId, ct).ConfigureAwait(false);
                var list = profiles["profiles"] as JsonArray;
                var uplay = list?.Select(n => n as JsonObject).FirstOrDefault(p => JsonRead.Str(p, "platformType") is "uplay" or null);
                session.ProfileId = JsonRead.Str(uplay, "profileId") ?? session.UserId;
                session.Name ??= JsonRead.Str(uplay, "nameOnPlatform");
            }
            catch (ApiException) { /* identity can be filled in later */ }
        }
        session.ProfileId ??= session.UserId;
        return session;
    }

    static void Apply(HttpRequestMessage req, UbiSession session)
    {
        req.Headers.TryAddWithoutValidation("Ubi-AppId", session.AppId == GameAppId ? GameAppId : MainAppId);
        req.Headers.TryAddWithoutValidation("User-Agent", SessionUserAgent);
        if (session.Ticket is not null)
            req.Headers.TryAddWithoutValidation("Authorization", "ubi_v1 t=" + session.Ticket);
        if (session.SessionId is not null)
            req.Headers.TryAddWithoutValidation("Ubi-SessionId", session.SessionId);
    }

    async Task<string> SendDataDevAsync(UbiSession session, string path, CancellationToken ct)
    {
        if (_dataDevDown) throw new ApiException("Ubisoft headshot stats are offline.", 503);
        foreach (var appId in new[] { DataDevAppId, MainAppId })
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, DataDevHost + path);
            ApplyDataDev(req, session, appId);
            try
            {
                using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
                var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (res.IsSuccessStatusCode)
                    return string.IsNullOrWhiteSpace(text) ? "{}" : text;
                if ((int)res.StatusCode is 400 or 401 or 403 && appId == DataDevAppId)
                    continue;
                TimeSpan? retry = res.Headers.RetryAfter?.Delta;
                throw new ApiException("Ubisoft returned " + (int)res.StatusCode, (int)res.StatusCode, null, retry);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new ApiException("Ubisoft took too long to respond.", 408);
            }
            catch (HttpRequestException)
            {
                // The host is gone or blocked. Do not ask again for every player this session.
                _dataDevDown = true;
                throw new ApiException("Ubisoft headshot stats are offline.", 503);
            }
        }
        throw new ApiException("Ubisoft returned 400", 400);
    }

    static void ApplyDataDev(HttpRequestMessage req, UbiSession session, string appId)
    {
        req.Headers.TryAddWithoutValidation("Ubi-AppId", appId);
        req.Headers.TryAddWithoutValidation("User-Agent", SessionUserAgent);
        if (session.Ticket is not null)
            req.Headers.TryAddWithoutValidation("Authorization", "ubi_v1 t=" + session.Ticket);
        if (session.SessionId is not null)
            req.Headers.TryAddWithoutValidation("Ubi-SessionId", session.SessionId);
        if (session.Expiration is not null)
            req.Headers.TryAddWithoutValidation("Expiration", session.Expiration.Value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
    }

    public static string LoginFailureMessage(int status, string body)
    {
        var (code, message) = ReadError(body);
        var blob = ((message ?? "") + " " + (body.Length > 800 ? body[..800] : body)).ToLowerInvariant();
        var readable = Readable(message);
        var detail = readable ?? (status == 429 ? "Too many requests" : "Sign-in failed");
        var codes = "HTTP " + status + (code is null ? "" : ", error " + code);
        if (blob.Contains("captcha") || blob.Contains("recaptcha") || blob.Contains("challenge"))
            return detail + " (" + codes + "). Ubisoft asked for a captcha. Open account.ubisoft.com and sign in there.";
        return detail + " (" + codes + ")";
    }

    static (int? Code, string? Message) ReadError(string body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.TrimStart().StartsWith('<')) return (null, null);
        try
        {
            if (JsonNode.Parse(body) is not JsonObject o) return (null, null);
            var message = JsonRead.Str(o, "message") ?? JsonRead.Str(o, "errorMessage") ?? JsonRead.Str(o, "error");
            int? code = o["errorCode"] is null ? null : JsonRead.Int(o, "errorCode");
            return (code, message);
        }
        catch (System.Text.Json.JsonException) { return (null, null); }
        catch (FormatException) { return (null, null); }
    }

    static string? Readable(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return null;
        var text = message.Trim().Replace('\r', ' ').Replace('\n', ' ');
        if (text.Length > 180) text = text[..180].Trim() + "…";
        if (text.Contains('<') || text.Contains("twoFactorAuthenticationTicket", StringComparison.OrdinalIgnoreCase)) return null;
        return text;
    }

    public void Dispose() => _http.Dispose();
}

public sealed class UbiSession
{
    public string AppId { get; set; } = UbiClient.MainAppId;
    public string? Ticket { get; set; }
    public string? SessionId { get; set; }
    public string? RememberTicket { get; set; }
    public string? TwoFactorTicket { get; set; }
    public string? CodePreference { get; set; }
    public string? UserId { get; set; }
    public string? ProfileId { get; set; }
    public string? Name { get; set; }
    public string? Email { get; set; }
    public DateTimeOffset? Expiration { get; set; }
    public bool NeedsTwoFactor => string.IsNullOrWhiteSpace(Ticket) && !string.IsNullOrWhiteSpace(TwoFactorTicket);
    public bool IsFresh => !string.IsNullOrWhiteSpace(Ticket) && (Expiration is null || Expiration > DateTimeOffset.UtcNow.AddMinutes(5));
}
