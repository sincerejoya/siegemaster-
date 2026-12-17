using System.Text;
using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

/// <summary>
/// Talks only to Ubisoft's public web services with a session the user creates
/// in the app. Public client ids below are the same identifiers Ubisoft ships in
/// its own web clients. They are not secrets. Passwords and tickets are never hardcoded.
/// </summary>
public sealed class UbiClient : IDisposable
{
    public const string MainAppId = "4391c956-8943-48eb-8859-07b0778f47b9";
    public const string TrackerAppId = "39baebad-39e5-4552-8c25-2c9b919064e2";
    public const string R6SpaceId = "0d2ae42d-4c27-4cb7-af6c-2099062302bb";
    const string Host = "https://public-ubiservices.ubi.com";

    readonly HttpClient _http;

    public UbiClient(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("SiegeMaster/0.1.2");
    }

    public Task<UbiSession> LoginAsync(string email, string password, CancellationToken ct)
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(email.Trim() + ":" + password));
        return SessionAsync(MainAppId, "Basic " + basic, null, ct);
    }

    public Task<UbiSession> CompleteTwoFactorAsync(string twoFactorTicket, string code, CancellationToken ct) =>
        SessionAsync(MainAppId, "Ubi_2fa_v1 t=" + twoFactorTicket, code.Trim(), ct);

    public Task<UbiSession> RememberAsync(string rememberTicket, CancellationToken ct) =>
        SessionAsync(MainAppId, "ubi_v1 t=" + rememberTicket, null, ct);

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
        catch (ApiException ex) when (ex.Status is 404 or 400 or 403)
        {
            // Match state is optional. A miss only means we cannot see a live roster.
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
        var raw = await GetAsync(session, "/v3/profiles?nameOnPlatform=" + Uri.EscapeDataString(name) + "&platformType=uplay", ct).ConfigureAwait(false);
        var profiles = raw["profiles"] as JsonArray;
        var first = profiles?.FirstOrDefault() as JsonObject;
        if (first is null) return null;
        var id = JsonRead.Str(first, "profileId") ?? "";
        var header = new PlayerHeader
        {
            ProfileId = id,
            UserId = JsonRead.Str(first, "userId") ?? id,
            Username = JsonRead.Str(first, "nameOnPlatform") ?? name,
            Platform = "pc",
            Bans = new BanInfo { ReputationProfileUrl = ReputationLinks.Profile(JsonRead.Str(first, "nameOnPlatform"), id) },
        };
        try
        {
            var skill = await GetAsync(session,
                $"/v2/spaces/{R6SpaceId}/title/r6s/skill/full_profiles?platform_families=pc&profile_ids={id}", ct).ConfigureAwait(false);
            var board = FindSkill(skill);
            if (board is not null)
            {
                var profile = board["profile"] as JsonObject;
                var stats = board["season_statistics"] as JsonObject;
                var outcomes = stats?["match_outcomes"] as JsonObject;
                var kills = JsonRead.Int(stats, "kills");
                var deaths = JsonRead.Int(stats, "deaths");
                var wins = JsonRead.Int(outcomes, "wins");
                var losses = JsonRead.Int(outcomes, "losses");
                var slug = "rank-" + JsonRead.Int(profile, "rank");
                header = new PlayerHeader
                {
                    ProfileId = header.ProfileId,
                    UserId = header.UserId,
                    Username = header.Username,
                    Platform = "pc",
                    Bans = header.Bans,
                    Flex = new RankChip
                    {
                        Slug = slug,
                        Name = "Rank " + JsonRead.Int(profile, "rank"),
                        Rp = JsonRead.Int(profile, "rank_points"),
                        Color = RankStyle.ColorFor(slug),
                    },
                    Ranked = RateLine.FromCounts(kills, deaths, wins, losses),
                };
            }
        }
        catch (ApiException) { /* rank is optional */ }
        return header;
    }

    static JsonObject? FindSkill(JsonObject root)
    {
        if (root["platform_families_full_profiles"] is not JsonArray arr) return null;
        foreach (var fam in arr)
        {
            if (fam is not JsonObject fo) continue;
            var boards = fo["board_ids_full_profiles"] as JsonArray ?? fo["boards"] as JsonArray;
            if (boards?.FirstOrDefault() is not JsonObject first) continue;
            if (first["full_profiles"] is JsonArray profiles && profiles.FirstOrDefault() is JsonObject profile)
                return profile;
            return first;
        }
        return null;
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
        using var req = new HttpRequestMessage(HttpMethod.Get, Host + path);
        Apply(req, session);
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            throw new ApiException("Ubisoft returned " + (int)res.StatusCode, (int)res.StatusCode);
        return JsonNode.Parse(text) as JsonObject ?? new JsonObject();
    }

    async Task<UbiSession> SessionAsync(string appId, string authorization, string? twoFactorCode, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, Host + "/v3/profiles/sessions");
        req.Headers.TryAddWithoutValidation("Ubi-AppId", appId);
        req.Headers.TryAddWithoutValidation("Authorization", authorization);
        req.Headers.TryAddWithoutValidation("Ubi-RequestedPlatformType", "uplay");
        if (!string.IsNullOrEmpty(twoFactorCode))
            req.Headers.TryAddWithoutValidation("ubi-2facode", twoFactorCode);
        req.Content = new StringContent("{\"rememberMe\":true}", Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            throw new ApiException(FriendlyLogin(res.StatusCode, text), (int)res.StatusCode);
        var o = JsonNode.Parse(text) as JsonObject ?? throw new ApiException("Empty Ubisoft session.", 500);
        var session = new UbiSession
        {
            AppId = appId,
            Ticket = JsonRead.Str(o, "ticket"),
            SessionId = JsonRead.Str(o, "sessionId"),
            RememberTicket = JsonRead.Str(o, "rememberMeTicket"),
            TwoFactorTicket = JsonRead.Str(o, "twoFactorAuthenticationTicket"),
            UserId = JsonRead.Str(o, "userId"),
            Name = JsonRead.Str(o, "nameOnPlatform"),
            Expiration = JsonRead.Time(o, "expiration"),
        };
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
        req.Headers.TryAddWithoutValidation("Ubi-AppId", session.AppId);
        if (session.Ticket is not null)
            req.Headers.TryAddWithoutValidation("Authorization", "ubi_v1 t=" + session.Ticket);
        if (session.SessionId is not null)
            req.Headers.TryAddWithoutValidation("Ubi-SessionId", session.SessionId);
    }

    static string FriendlyLogin(System.Net.HttpStatusCode status, string body)
    {
        if ((int)status == 401) return "Ubisoft rejected that email or password.";
        if ((int)status == 403) return "Ubisoft refused the login. If the account has 2FA, enter the code after the first step.";
        if (body.Contains("twoFactor", StringComparison.OrdinalIgnoreCase)) return "This account needs a 2FA code.";
        return "Ubisoft login failed (" + (int)status + ").";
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
    public string? UserId { get; set; }
    public string? ProfileId { get; set; }
    public string? Name { get; set; }
    public string? Email { get; set; }
    public DateTimeOffset? Expiration { get; set; }
    public bool NeedsTwoFactor => Ticket is null && !string.IsNullOrEmpty(TwoFactorTicket);
    public bool IsFresh => Ticket is not null && (Expiration is null || Expiration > DateTimeOffset.UtcNow.AddMinutes(2));
}
