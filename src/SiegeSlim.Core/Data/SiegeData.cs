using System.Text.Json;

namespace SiegeSlim.Core;

public interface ISiegeData
{
    bool HasStatsKey { get; }
    bool HasArenyzeKey { get; }
    bool HasUbisoftSession { get; }
    bool StatsCcFallback { get; }
    bool CanLoadRemote { get; }
    bool NeedsSourcePrompt { get; }
    string? AccountName { get; }
    string? UbisoftName { get; }
    string? SelfProfileId { get; }
    AppPreferences Preferences { get; }
    event Action? AccountChanged;

    Task<GameCatalog> CatalogAsync(CancellationToken ct);
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, CancellationToken ct);
    Task<ProfilePageData> ProfileAsync(string profileId, CancellationToken ct);
    Task<PlayerHeader> HeaderAsync(string profileId, CancellationToken ct);
    Task<PlayerHeader> RefreshHeaderAsync(string profileId, CancellationToken ct);
    Task<BanInfo?> LookupBansAsync(string profileId, CancellationToken ct);
    Task<HomeDashboard> HomeAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct);
    Task<IReadOnlyList<MatchListItem>> MatchesAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct);
    Task<IReadOnlyList<OperatorStat>> OperatorsAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct);
    Task<IReadOnlyList<MapStat>> MapsAsync(string profileId, string? season, string? playlist, CancellationToken ct);
    Task<IReadOnlyList<EncounterRow>> EncountersAsync(string profileId, string? season, string? playlist, CancellationToken ct);
    Task<IReadOnlyList<SeasonRow>> SeasonsAsync(string profileId, CancellationToken ct);
    Task<IReadOnlyList<ChartPoint>> SessionsAsync(string profileId, string? playlist, CancellationToken ct);
    Task<LeaderboardPage> LeaderboardAsync(string boardId, string stat, string platform, int page, CancellationToken ct);
    Task<Distribution> DistributionAsync(string? season, string platform, string? playlist, CancellationToken ct);
    bool UbisoftSessionExpired { get; }
    /// <summary>Why the last player lookup found nothing, in plain words. Null after a success.</summary>
    string? LookupProblem { get; }
    Task<LiveMatch?> LatestMatchAsync(string profileId, CancellationToken ct);
    Task<LiveMatch?> MatchAsync(string matchId, CancellationToken ct);
    Task<LiveMatch> LookupNamesAsync(IReadOnlyList<string> names, string source, CancellationToken ct, string platform = "pc", string? playlist = null, bool lookupPlayers = true);
    Task<LiveRow> LookupPlayerAsync(string name, string? profileId, string? playlist, CancellationToken ct, string platform = "pc");
    Task<string?> ResolveProfileIdAsync(string name, CancellationToken ct, string platform = "pc");
    PlayerHeader? CachedSelfHeader();
    Task RefreshSelfCacheAsync(CancellationToken ct);
    Task EnrichLobbyAsync(LiveMatch match, string? playlist, Action<LiveMatch> updated, CancellationToken ct);
    Task<PresenceSnapshot> PresenceAsync(CancellationToken ct);
    Task RequestUpdateAsync(string profileId, CancellationToken ct);
    Task SignInAsync(string email, string password, CancellationToken ct);
    Task CompleteTwoFactorAsync(string code, CancellationToken ct);
    Task SignOutAsync();
    void SetApiKey(string? key);
    void SetArenyzeKey(string? key);
    void SetStatsCcFallback(bool enabled);
    void SetDisplayName(string? name);
    void SetSelf(string profileId);
    Task<PlayerHeader?> LookupPcUsernameAsync(string username, CancellationToken ct);
    Task<string?> LookupProfileNameAsync(string profileId, CancellationToken ct);
    void SavePreferences();
    IReadOnlyList<ProgressPoint> LocalHistory(string profileId);
    string Hotkey { get; set; }
    double OverlayOpacity { get; set; }
    bool NeedsTwoFactor { get; }
    string? TwoFactorPreference { get; }
    void CancelTwoFactor();
    string? StatsNotice { get; }
}

public sealed class SiegeData : ISiegeData
{
    readonly StatsCcClient _stats;
    readonly UbiClient _ubi;
    readonly ArenyzeClient _arenyze;
    readonly LocalStore _store;
    readonly ISecretStore _secrets;
    readonly TtlCache _cache = new();
    UbiSession _session = new();
    string? _pendingTwoFactor;
    GameCatalog? _catalog;
    // Several lookups finish at once, so this must be safe to write from more than one thread.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, PlayerHeader> _headers = new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim _sessionGate = new(1, 1);

    public string? LookupProblem { get; private set; }

    public SiegeData(StatsCcClient stats, UbiClient ubi, LocalStore store, ISecretStore secrets, ArenyzeClient? areny = null)
    {
        _stats = stats;
        _ubi = ubi;
        _arenyze = areny ?? new ArenyzeClient(() => secrets.Load().ArenyzeApiKey);
        _store = store;
        _secrets = secrets;
        var blob = secrets.Load();
        _session = new UbiSession
        {
            Ticket = blob.UbiTicket,
            SessionId = blob.UbiSessionId,
            RememberTicket = blob.UbiRemember,
            UserId = blob.UbiUserId,
            ProfileId = blob.UbiProfileId,
            Name = blob.UbiName,
            Email = blob.UbiEmail,
            Expiration = blob.UbiExpiration,
        };
        Preferences = AppPreferences.Load(store);
        // Also repairs a PC where an older version kept the first account after a switch.
        UseAccount(_session.ProfileId);
        LoadSelfCache();
        // A renewal that finishes after a sign-out or a switch belongs to the old account.
        _ubi.SessionRefreshed = session => { if (ReferenceEquals(session, _session)) Adopt(session); };
    }

    void UseAccount(string? profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return;
        if (profileId.Equals(_store.Get("self"), StringComparison.OrdinalIgnoreCase)) return;
        ForgetAccount();
        _store.Set("self", profileId);
    }

    void ForgetAccount()
    {
        _store.Set("self", null);
        _store.Set("self-header", null);
        _store.Set("display-name", null);
    }

    bool IsMine(PlayerHeader header)
    {
        var id = SelfProfileId;
        if (!string.IsNullOrWhiteSpace(id)) return header.ProfileId.Equals(id, StringComparison.OrdinalIgnoreCase);
        var name = UbisoftName ?? AccountName;
        return !string.IsNullOrWhiteSpace(name) && header.Username.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    void LoadSelfCache()
    {
        var cached = CachedSelfProfile.Parse(_store.Get("self-header"));
        if (cached?.Header is null || string.IsNullOrWhiteSpace(cached.Header.ProfileId)) return;
        _headers[cached.Header.ProfileId] = cached.Header;
    }

    public PlayerHeader? CachedSelfHeader()
    {
        var id = SelfProfileId;
        if (!string.IsNullOrWhiteSpace(id) && _headers.TryGetValue(id, out var header)) return header;
        var stored = CachedSelfProfile.Parse(_store.Get("self-header"))?.Header;
        return stored is not null && IsMine(stored) ? stored : null;
    }

    public async Task RefreshSelfCacheAsync(CancellationToken ct)
    {
        var id = SelfProfileId;
        var name = UbisoftName ?? AccountName;
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(id)) return;
        var cached = CachedSelfProfile.Parse(_store.Get("self-header"));
        if (cached is { Header: not null } && cached.IsFresh(DateTimeOffset.UtcNow) && !string.IsNullOrWhiteSpace(cached.Header.ProfileId) && IsMine(cached.Header))
        {
            _headers[cached.Header.ProfileId] = cached.Header;
            return;
        }
        try
        {
            if (!string.IsNullOrWhiteSpace(name))
                await LookupPlayerAsync(name, id, "Ranked", ct).ConfigureAwait(false);
            else if (!string.IsNullOrWhiteSpace(id))
                Remember(await LoadHeaderAsync(id, ct).ConfigureAwait(false));
        }
        catch (Exception) { /* keep the last cached self row */ }
    }

    void SaveSelfCache(PlayerHeader header)
    {
        if (!IsMine(header)) return;
        _store.Set("self-header", new CachedSelfProfile { SavedAt = DateTimeOffset.UtcNow, Header = header }.ToJson());
        if (string.IsNullOrWhiteSpace(_store.Get("self")))
            _store.Set("self", header.ProfileId);
    }

    public AppPreferences Preferences { get; private set; }

    public void SavePreferences() => Preferences.Save(_store);

    public bool HasStatsKey => !string.IsNullOrWhiteSpace(_secrets.Load().StatsCcApiKey);
    public bool HasArenyzeKey => !string.IsNullOrWhiteSpace(_secrets.Load().ArenyzeApiKey);
    public bool HasUbisoftSession => !string.IsNullOrWhiteSpace(_session.Ticket) || !string.IsNullOrWhiteSpace(_session.RememberTicket);
    public bool UbisoftSessionExpired => _ubi.SessionExpired;
    public bool StatsCcFallback => Preferences.StatsCcFallback;
    public bool CanLoadRemote => DataSources.CanLoadRemote(HasUbisoftSession, HasArenyzeKey, StatsCcFallback, HasStatsKey);
    public bool NeedsSourcePrompt => !HasUbisoftSession && !HasArenyzeKey;
    bool UseStatsCc => DataSources.UseStatsCc(StatsCcFallback, HasStatsKey);
    public string? UbisoftName => _session.Name ?? Blank(_secrets.Load().UbiName);
    public string? AccountName => UbisoftName ?? Blank(_store.Get("display-name"));
    public string? SelfProfileId => _store.Get("self") ?? _session.ProfileId;
    public bool NeedsTwoFactor => _pendingTwoFactor is not null;
    public string? TwoFactorPreference => _session.CodePreference;
    public string? StatsNotice => _ubi.Notice ?? _arenyze.Notice ?? (UseStatsCc ? _stats.Notice : null);
    public event Action? AccountChanged;

    public string Hotkey
    {
        get => Preferences.MainHotkey;
        set
        {
            Preferences.MainHotkey = string.IsNullOrWhiteSpace(value) ? "Alt+X" : value.Trim();
            SavePreferences();
        }
    }

    public double OverlayOpacity
    {
        get => double.TryParse(_store.Get("opacity"), out var v) ? v : 0.94;
        set => _store.Set("opacity", Math.Clamp(value, 0.55, 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public void SetApiKey(string? key)
    {
        var blob = _secrets.Load();
        blob.StatsCcApiKey = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
        _secrets.Save(blob);
        _cache.Clear();
        AccountChanged?.Invoke();
    }

    public void SetArenyzeKey(string? key)
    {
        var blob = _secrets.Load();
        blob.ArenyzeApiKey = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
        _secrets.Save(blob);
        _cache.Clear();
        AccountChanged?.Invoke();
    }

    public void SetStatsCcFallback(bool enabled)
    {
        Preferences.StatsCcFallback = enabled;
        SavePreferences();
        AccountChanged?.Invoke();
    }

    public void SetDisplayName(string? name)
    {
        _store.Set("display-name", string.IsNullOrWhiteSpace(name) ? null : name.Trim());
        AccountChanged?.Invoke();
    }

    public async Task<PlayerHeader?> LookupPcUsernameAsync(string username, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(username)) return null;
        var hits = await SearchAsync(username.Trim(), ct).ConfigureAwait(false);
        return hits.Select(h => h.Player).FirstOrDefault(p => p.Platform is "pc" or "uplay") ?? hits.FirstOrDefault()?.Player;
    }

    public async Task<string?> LookupProfileNameAsync(string profileId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return null;
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is not null)
        {
            try
            {
                var header = await _ubi.LookupProfileAsync(session, profileId, ct).ConfigureAwait(false);
                if (header is not null && ProfileNames.IsAccountName(header.Username)) return header.Username.Trim();
            }
            catch (ApiException) { /* try the optional sources next */ }
        }
        if (!UseStatsCc) return null;
        try
        {
            var json = await _stats.ProfileAsync(profileId, ct).ConfigureAwait(false);
            var header = StatsParser.PlayerFromProfileJson(json, null);
            if (ProfileNames.IsAccountName(header.Username)) return header.Username.Trim();
        }
        catch (ApiException) { return null; }
        return null;
    }

    public void SetSelf(string profileId)
    {
        _store.Set("self", profileId);
        AccountChanged?.Invoke();
    }

    public async Task SignInAsync(string email, string password, CancellationToken ct)
    {
        var session = await _ubi.LoginAsync(email, password, ct).ConfigureAwait(false);
        session.Email = email.Trim();
        if (session.NeedsTwoFactor)
        {
            _pendingTwoFactor = session.TwoFactorTicket;
            _session = session;
            AccountChanged?.Invoke();
            return;
        }
        if (string.IsNullOrWhiteSpace(session.Ticket) || string.IsNullOrWhiteSpace(session.SessionId))
            throw new ApiException("Ubisoft did not return a session ticket.", 502);
        _pendingTwoFactor = null;
        Adopt(session, newLogin: true);
    }

    public async Task CompleteTwoFactorAsync(string code, CancellationToken ct)
    {
        if (_pendingTwoFactor is null) throw new ApiException("Enter your email and password first.", 400);
        var session = await _ubi.CompleteTwoFactorAsync(_pendingTwoFactor, code, ct).ConfigureAwait(false);
        session.Email = _session.Email;
        if (string.IsNullOrWhiteSpace(session.Ticket) || string.IsNullOrWhiteSpace(session.SessionId))
            throw new ApiException("Ubisoft did not return a session ticket.", 502);
        _pendingTwoFactor = null;
        Adopt(session, newLogin: true);
    }

    public void CancelTwoFactor()
    {
        _pendingTwoFactor = null;
        if (string.IsNullOrWhiteSpace(_session.Ticket))
            _session = new UbiSession();
        AccountChanged?.Invoke();
    }

    public Task SignOutAsync()
    {
        _pendingTwoFactor = null;
        _session = new UbiSession();
        var blob = _secrets.Load();
        blob.UbiTicket = blob.UbiSessionId = blob.UbiRemember = blob.UbiUserId = blob.UbiProfileId = blob.UbiName = blob.UbiEmail = null;
        blob.UbiExpiration = null;
        _secrets.Save(blob);
        ForgetAccount();
        AccountChanged?.Invoke();
        return Task.CompletedTask;
    }

    public async Task<GameCatalog> CatalogAsync(CancellationToken ct)
    {
        if (_catalog is not null) return _catalog;
        if (UseStatsCc)
        {
            try
            {
                var json = await _cache.GetOrAddAsync("config", TimeSpan.FromHours(6), t => _stats.GetConfigAsync(t), ct).ConfigureAwait(false);
                _catalog = StatsParser.Catalog(json);
                return _catalog;
            }
            catch (ApiException) { /* local catalog is enough */ }
        }
        _catalog = new GameCatalog
        {
            Seasons = [new() { Slug = "", Name = "Current" }],
            Playlists = FallbackPlaylists(),
            Maps = [new() { Slug = "", Name = "All" }],
            Boards = StatsParser.DefaultBoards(),
        };
        return _catalog;
    }

    static List<CatalogEntry> FallbackPlaylists() =>
    [
        new() { Slug = "", Name = "All" },
        new() { Slug = "ranked", Name = "Ranked Flex" },
        new() { Slug = "ranked-solo", Name = "Ranked Solo/Duo" },
        new() { Slug = "quick-match", Name = "Quick Match" },
        new() { Slug = "arcade", Name = "Arcade" },
    ];

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length < 2) return [];
        var hits = new List<SearchHit>();
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is not null)
        {
            foreach (var platform in new[] { "uplay", "xbl", "psn" })
            {
                try
                {
                    var found = await _ubi.LookupNamesAsync(session, [query], platform, ct).ConfigureAwait(false);
                    foreach (var profile in found)
                    {
                        var boards = await _ubi.FullProfilesAsync(session, [profile.ProfileId], ct).ConfigureAwait(false);
                        hits.Add(new SearchHit { Player = Remember(UbiSkillParser.Header(profile, boards)) });
                    }
                }
                catch (ApiException) { /* one platform miss should not hide the others */ }
            }
            if (hits.Count > 0) return hits;
        }
        if (HasArenyzeKey)
        {
            foreach (var platform in new[] { "uplay", "xbl", "psn" })
            {
                try
                {
                    var json = await _arenyze.ProfileAsync(query, platform, ct).ConfigureAwait(false);
                    var header = ArenyzeParser.Profile(json);
                    if (header is not null) hits.Add(new SearchHit { Player = Remember(header) });
                }
                catch (ApiException) { /* optional source */ }
            }
            if (hits.Count > 0) return hits;
        }
        if (!UseStatsCc) return hits;
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var jsonStats = await _cache.GetOrAddAsync("search:" + query.ToLowerInvariant(), TimeSpan.FromMinutes(5),
            t => _stats.SearchAsync(query, t), ct).ConfigureAwait(false);
        return StatsParser.Search(jsonStats, cat);
    }

    public async Task<PlayerHeader> HeaderAsync(string profileId, CancellationToken ct)
    {
        var page = await ProfileAsync(profileId, ct).ConfigureAwait(false);
        return page.Header;
    }

    public async Task<PlayerHeader> RefreshHeaderAsync(string profileId, CancellationToken ct)
    {
        _headers.TryRemove(profileId, out _);
        return await LoadHeaderAsync(profileId, ct).ConfigureAwait(false);
    }

    public async Task<BanInfo?> LookupBansAsync(string profileId, CancellationToken ct)
    {
        if (!UseStatsCc || string.IsNullOrWhiteSpace(profileId)) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var cat = await CatalogAsync(timeout.Token).ConfigureAwait(false);
            var json = await CachedStatsProfile(profileId, timeout.Token).ConfigureAwait(false);
            return StatsParser.Player(JsonRead.ParseObj(json), cat).Bans;
        }
        catch (Exception ex) when (ex is ApiException or OperationCanceledException or TimeoutException or HttpRequestException or JsonException)
        {
            return null;
        }
    }

    public async Task<ProfilePageData> ProfileAsync(string profileId, CancellationToken ct)
    {
        var header = await LoadHeaderAsync(profileId, ct).ConfigureAwait(false);
        var others = await LinkedHeadersAsync(header, ct).ConfigureAwait(false);
        var ops = await OperatorsAsync(profileId, null, null, null, ct).ConfigureAwait(false);
        if (SelfProfileId is not null && profileId == SelfProfileId)
            _store.Remember(profileId, header);
        var modes = new List<ModeRate>();
        if (header.Ranked is not null) modes.Add(new ModeRate { Name = "Ranked Flex", Kd = header.Ranked.Kd, Wr = header.Ranked.Wr });
        if (header.RankedSolo is not null) modes.Add(new ModeRate { Name = "Ranked Solo/Duo", Kd = header.RankedSolo.Kd, Wr = header.RankedSolo.Wr });
        var history = LocalHistory(profileId);
        return new ProfilePageData
        {
            Header = header,
            OtherPlatforms = others,
            Modes = modes,
            TopAttack = ops.Where(o => o.Side == "attack").Take(3).ToList(),
            TopDefense = ops.Where(o => o.Side == "defense").Take(3).ToList(),
            Past7Days = header.Ranked ?? new RateLine(),
            SessionRank = history.Where(p => p.RankPoints is not null).Select(p => new ChartPoint
            {
                Label = p.At.ToLocalTime().ToString("M/d"),
                Value = p.RankPoints ?? 0,
                At = p.At,
            }).ToList(),
            Aliases = [],
        };
    }

    public async Task<HomeDashboard> HomeAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct)
    {
        var header = await LoadHeaderAsync(profileId, ct).ConfigureAwait(false);
        if (SelfProfileId == profileId) _store.Remember(profileId, header);
        var matches = await MatchesAsync(profileId, season, playlist, map, ct).ConfigureAwait(false);
        var ops = await OperatorsAsync(profileId, season, playlist, map, ct).ConfigureAwait(false);
        var maps = await MapsAsync(profileId, season, playlist, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(map))
            maps = maps.Where(m => m.Slug == map).ToList();
        RateLine? previous = null;
        try
        {
            var seasons = await SeasonsAsync(profileId, ct).ConfigureAwait(false);
            if (seasons.Count > 1)
            {
                var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
                if (session?.Ticket is not null)
                {
                    var archived = await _ubi.ArchivedAsync(session, profileId, ct).ConfigureAwait(false);
                    var prev = archived.Where(b => b.BoardId == "ranked").OrderByDescending(b => b.SeasonId).Skip(1).FirstOrDefault()
                        ?? archived.Where(b => b.BoardId == "ranked").OrderByDescending(b => b.SeasonId).FirstOrDefault();
                    previous = prev?.Rates;
                }
            }
        }
        catch (ApiException) { /* previous season is optional */ }
        var current = header.Ranked ?? new RateLine();
        return new HomeDashboard
        {
            Current = current,
            PreviousSeason = previous,
            DamagePerRound = current.DamagePerRound,
            MatchesTrend = matches
                .GroupBy(m => m.Started.ToLocalTime().Date)
                .OrderBy(g => g.Key)
                .Select(g => new ChartPoint { Label = g.Key.ToString("M/d"), Value = g.Count(), At = g.Key })
                .ToList(),
            KdTrend = matches.OrderBy(m => m.Started).Select(m => new ChartPoint
            {
                Label = m.Started.ToLocalTime().ToString("M/d"),
                Value = m.Kd ?? 0,
                At = m.Started,
            }).ToList(),
            TopOperators = ops.Take(4).ToList(),
            TopMaps = maps.Take(4).ToList(),
            Matches = matches.ToList(),
        };
    }

    public async Task<IReadOnlyList<MatchListItem>> MatchesAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct)
    {
        if (UseStatsCc)
        {
            try
            {
                var cat = await CatalogAsync(ct).ConfigureAwait(false);
                var key = $"matches:{profileId}:{season}:{playlist}:{map}";
                var json = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(5),
                    t => _stats.MatchesAsync(profileId, Empty(season), Empty(playlist), Empty(map), 20, t), ct).ConfigureAwait(false);
                return StatsParser.Matches(json, cat);
            }
            catch (ApiException) { /* local matches still show */ }
        }
        return LocalMatches(profileId);
    }

    public async Task<IReadOnlyList<OperatorStat>> OperatorsAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct)
    {
        var header = await TryHeaderAsync(profileId, ct).ConfigureAwait(false);
        if (HasArenyzeKey && header is not null && !string.IsNullOrWhiteSpace(header.Username))
        {
            try
            {
                var json = await _arenyze.OperatorsAsync(header.Username, PlatformType(header.Platform), null, Empty(playlist) ?? "ranked", ct).ConfigureAwait(false);
                return ArenyzeParser.Operators(json);
            }
            catch (ApiException) { /* optional */ }
        }
        if (!UseStatsCc) return [];
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var key = $"ops:{profileId}:{season}:{playlist}:{map}";
        var stats = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(15),
            t => _stats.OperatorsAsync(profileId, Empty(season), Empty(playlist), Empty(map), t), ct).ConfigureAwait(false);
        return StatsParser.Operators(stats, cat);
    }

    public async Task<IReadOnlyList<MapStat>> MapsAsync(string profileId, string? season, string? playlist, CancellationToken ct)
    {
        if (!UseStatsCc) return [];
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var key = $"maps:{profileId}:{season}:{playlist}";
        var json = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(15),
            t => _stats.MapsAsync(profileId, Empty(season), Empty(playlist), t), ct).ConfigureAwait(false);
        return StatsParser.Maps(json, cat);
    }

    public async Task<IReadOnlyList<EncounterRow>> EncountersAsync(string profileId, string? season, string? playlist, CancellationToken ct)
    {
        if (UseStatsCc)
        {
            try
            {
                var cat = await CatalogAsync(ct).ConfigureAwait(false);
                var json = await _cache.GetOrAddAsync($"enc:{profileId}:{season}:{playlist}", TimeSpan.FromMinutes(15),
                    t => _stats.EncountersAsync(profileId, Empty(season), Empty(playlist), t), ct).ConfigureAwait(false);
                return StatsParser.Encounters(json, cat);
            }
            catch (ApiException) { /* local encounters below */ }
        }
        return LocalEncounters.FromRosters(profileId, _store.Rosters(profileId))
            .Select(row => new EncounterRow
            {
                Player = new PlayerHeader { ProfileId = row.ProfileId ?? "", Username = row.Name, Platform = "pc" },
                Count = row.Matches,
                LastPlayed = row.LastPlayed,
            }).ToList();
    }

    public async Task<IReadOnlyList<SeasonRow>> SeasonsAsync(string profileId, CancellationToken ct)
    {
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is not null)
        {
            try
            {
                var current = await _ubi.FullProfilesAsync(session, [profileId], ct).ConfigureAwait(false);
                var archived = await _ubi.ArchivedAsync(session, profileId, ct).ConfigureAwait(false);
                var family = "pc";
                var flex = UbiSkillParser.Board(current, profileId, family, "ranked");
                var solo = UbiSkillParser.Board(current, profileId, family, "ranked_solo");
                return UbiSkillParser.Seasons(profileId, archived, flex, solo);
            }
            catch (ApiException) { /* optional sources next */ }
        }
        if (UseStatsCc)
        {
            var cat = await CatalogAsync(ct).ConfigureAwait(false);
            var root = JsonRead.ParseObj(await CachedStatsProfile(profileId, ct).ConfigureAwait(false));
            return StatsParser.SeasonRows(root, cat);
        }
        var header = await TryHeaderAsync(profileId, ct).ConfigureAwait(false);
        if (header?.Flex is null) return [];
        return [new SeasonRow { Season = "current", SeasonName = "Current", Flex = header.Flex, Solo = header.Solo }];
    }

    public async Task<IReadOnlyList<ChartPoint>> SessionsAsync(string profileId, string? playlist, CancellationToken ct)
    {
        if (UseStatsCc)
        {
            try
            {
                var json = await _cache.GetOrAddAsync($"sess:{profileId}:{playlist}", TimeSpan.FromMinutes(10),
                    t => _stats.SessionsAsync(profileId, Empty(playlist), t), ct).ConfigureAwait(false);
                return StatsParser.Sessions(json, await CatalogAsync(ct).ConfigureAwait(false));
            }
            catch (ApiException) { /* local history below */ }
        }
        return LocalHistory(profileId).Where(p => p.RankPoints is not null).Select(p => new ChartPoint
        {
            Label = p.At.ToLocalTime().ToString("M/d"),
            Value = p.RankPoints ?? 0,
            At = p.At,
        }).ToList();
    }

    public async Task<LeaderboardPage> LeaderboardAsync(string boardId, string stat, string platform, int page, CancellationToken ct)
    {
        if (HasArenyzeKey)
        {
            var json = await _arenyze.LeaderboardAsync(platform, page, ct).ConfigureAwait(false);
            var board = ArenyzeParser.Leaderboard(json);
            var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
            if (session?.Ticket is not null && board.Rows.Count > 0)
            {
                try
                {
                    var ids = board.Rows.Select(r => r.Player.ProfileId).Where(id => id.Length > 0).Take(50).ToList();
                    var names = await _ubi.ProfilesByIdsAsync(session, ids, ct).ConfigureAwait(false);
                    var byId = names.ToDictionary(n => n.ProfileId, StringComparer.OrdinalIgnoreCase);
                    board = new LeaderboardPage
                    {
                        Page = board.Page,
                        TotalPages = board.TotalPages,
                        TotalItems = board.TotalItems,
                        Rows = board.Rows.Select(row =>
                        {
                            if (!byId.TryGetValue(row.Player.ProfileId, out var named)) return row;
                            return new LeaderboardRow
                            {
                                Position = row.Position,
                                PositionDelta = row.PositionDelta,
                                Player = new PlayerHeader
                                {
                                    ProfileId = named.ProfileId,
                                    UserId = named.UserId,
                                    Username = named.Name,
                                    Platform = named.Platform,
                                    Flex = row.Player.Flex,
                                    Ranked = row.Player.Ranked,
                                },
                                Wr = row.Wr,
                                Kd = row.Kd,
                                Rp = row.Rp,
                                Value = row.Value,
                            };
                        }).ToList(),
                    };
                }
                catch (ApiException) { /* ids still identify the row */ }
            }
            return board;
        }
        if (!UseStatsCc)
            throw new ApiException("Leaderboards need a free Arenyze API key in Settings. Ubisoft does not publish a global board.", 401, "missing_leaderboard");
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var def = cat.Boards.FirstOrDefault(b => b.Id == boardId) ?? cat.Boards[0];
        var stats = await _cache.GetOrAddAsync($"lb:{def.Id}:{stat}:{platform}:{page}", TimeSpan.FromMinutes(3),
            t => _stats.LeaderboardAsync(def, stat, platform, cat.CurrentSeason, page, t), ct).ConfigureAwait(false);
        return StatsParser.Leaderboard(stats, cat);
    }

    public async Task<Distribution> DistributionAsync(string? season, string platform, string? playlist, CancellationToken ct)
    {
        if (!UseStatsCc) return new Distribution();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var json = await _cache.GetOrAddAsync($"dist:{season}:{platform}:{playlist}", TimeSpan.FromMinutes(15),
            t => _stats.DistributionAsync(season ?? cat.CurrentSeason, platform, Empty(playlist), t), ct).ConfigureAwait(false);
        return StatsParser.Distribution(json, cat);
    }

    public async Task<LiveMatch?> LatestMatchAsync(string profileId, CancellationToken ct)
    {
        var local = _store.Rosters(profileId).OrderByDescending(r => r.PlayedAt ?? DateTimeOffset.MinValue).FirstOrDefault();
        if (UseStatsCc)
        {
            try
            {
                var cat = await CatalogAsync(ct).ConfigureAwait(false);
                var list = (await MatchesAsync(profileId, null, null, null, ct).ConfigureAwait(false)).Take(1).ToList();
                if (list.Count > 0)
                {
                    var matchJson = await _cache.GetOrAddAsync("match:" + list[0].Id, TimeSpan.FromMinutes(10),
                        t => _stats.MatchAsync(list[0].Id, t), ct).ConfigureAwait(false);
                    var match = StatsParser.FromMatch(matchJson, cat, profileId);
                    match.StatusText = match.EndedAt is null
                        ? "Latest match on record."
                        : "Latest completed match · " + match.EndedAt.Value.ToLocalTime().ToString("MMM d, HH:mm");
                    return match;
                }
            }
            catch (ApiException) { /* local roster below */ }
        }
        if (local is null) return null;
        var names = local.Players.Select(p => p.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Take(10).ToList();
        if (names.Count == 0) return null;
        var live = await LookupNamesAsync(names, "local", ct).ConfigureAwait(false);
        live.StatusText = "Latest match stored on this PC.";
        return live;
    }

    public async Task<LiveMatch?> MatchAsync(string matchId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(matchId)) return null;
        if (UseStatsCc)
        {
            try
            {
                var cat = await CatalogAsync(ct).ConfigureAwait(false);
                var json = await _cache.GetOrAddAsync("match:" + matchId, TimeSpan.FromMinutes(10),
                    t => _stats.MatchAsync(matchId, t), ct).ConfigureAwait(false);
                var match = StatsParser.FromMatch(json, cat, SelfProfileId);
                match.StatusText = match.EndedAt is null
                    ? "Match on record."
                    : "Match · " + match.EndedAt.Value.ToLocalTime().ToString("MMM d, HH:mm");
                return match;
            }
            catch (ApiException) { /* local roster below */ }
        }
        var self = SelfProfileId;
        if (self is null) return null;
        var roster = _store.Rosters(self).FirstOrDefault(r => r.MatchKey == matchId);
        if (roster is null) return null;
        var names = roster.Players.Select(p => p.Name).Where(n => n.Length > 0).Take(10).ToList();
        return names.Count == 0 ? null : await LookupNamesAsync(names, "local", ct).ConfigureAwait(false);
    }

    public async Task<LiveMatch> LookupNamesAsync(IReadOnlyList<string> names, string source, CancellationToken ct, string platform = "pc", string? playlist = null, bool lookupPlayers = true)
    {
        var platformType = PlatformType(platform);
        var known = _store.AllPlayers()
            .Where(player => !string.IsNullOrWhiteSpace(player.Name))
            .Select(player => (player.Name, player.ProfileId))
            .ToList();
        var observed = names.Take(10).ToList();
        var resolved = new Dictionary<string, PlayerHeader>(StringComparer.OrdinalIgnoreCase);
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(12));
        var started = DateTime.UtcNow;
        var uplayMs = 0;
        var xblMs = 0;
        var psnMs = 0;
        var boardsMs = 0;
        var uplayCount = 0;
        var xblCount = 0;
        var psnCount = 0;
        if (lookupPlayers && session?.Ticket is not null && observed.Count > 0)
        {
            try
            {
                var queries = ScoreboardText.LookupNames(observed);
                var found = await LookupProfilesPhase1Async(session, queries, platformType, budget.Token, (platform, count, ms) =>
                {
                    if (platform == "uplay") { uplayCount = count; uplayMs = ms; }
                    else if (platform == "xbl") { xblCount = count; xblMs = ms; }
                    else if (platform == "psn") { psnCount = count; psnMs = ms; }
                }).ConfigureAwait(false);
                var ids = found.Select(p => p.ProfileId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var boardWatch = System.Diagnostics.Stopwatch.StartNew();
                var boards = ids.Count == 0
                    ? []
                    : UbiSkillParser.WithProfileIds(await TimedAsync(async () =>
                    {
                        using var boardsWait = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                        boardsWait.CancelAfter(TimeSpan.FromSeconds(6));
                        return await _ubi.FullProfilesAsync(session, ids, boardsWait.Token).ConfigureAwait(false);
                    }, "full_profiles", budget.Token).ConfigureAwait(false), ids);
                boardsMs = (int)boardWatch.ElapsedMilliseconds;
                var byId = new Dictionary<string, PlayerHeader>(StringComparer.OrdinalIgnoreCase);
                foreach (var profile in found)
                {
                    var header = UbiSkillParser.Header(profile, boards);
                    if (header.Ranked is null && boards.Count > 0)
                        header = UbiSkillParser.Header(profile, boards, 0, boards.FirstOrDefault(b => b.BoardId == "ranked")?.Hs);
                    header.MaxFlex = UbiSkillParser.LifetimePeak(profile.ProfileId, profile.Platform == "pc" ? "pc" : "console", boards) ?? header.MaxFlex;
                    header = Remember(header);
                    byId[profile.ProfileId] = header;
                    resolved[profile.Name] = header;
                }
                foreach (var observedName in observed)
                    BindObserved(observedName, found, byId, resolved);
            }
            catch (ApiException ex) { LobbyLog.Line("Lobby lookup: " + ex.Status + " " + ex.Message); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { LobbyLog.Line("Lobby lookup: phase 1 timed out"); }
        }
        var rows = new List<LiveRow>();
        var fuzzy = 0;
        foreach (var name in observed)
        {
            var (row, close) = ResolveCached(name, known, resolved, playlist);
            if (close) fuzzy++;
            rows.Add(ApplySelfCache(row, name, playlist));
        }
        LobbyLog.Line(
            "Lobby lookup (" + (playlist ?? "lobby") + "): input=" + ScoreboardText.LookupNames(observed).Count
            + ", uplay=" + uplayCount + " (" + uplayMs + "ms, HTTP 200)"
            + ", xbl=" + xblCount + " (" + xblMs + "ms, HTTP 200)"
            + ", psn=" + psnCount + " (" + psnMs + "ms, HTTP 200)"
            + ", full_profiles=" + resolved.Count + " (" + boardsMs + "ms, HTTP 200)"
            + ", lookup=" + (lookupPlayers ? "all" : "names")
            + ", phase1_done (" + (int)(DateTime.UtcNow - started).TotalMilliseconds + "ms)");
        var matched = rows.Count(row => !string.IsNullOrWhiteSpace(row.ProfileId) && row.Name != "?");
        var status = source == "ocr"
            ? $"Scoreboard region: {rows.Count} names, {matched} matched to a profile."
            : $"Entered {rows.Count} names, {matched} matched to a profile.";
        if (session?.Ticket is not null) status += " Ubisoft Direct.";
        else if (HasArenyzeKey) status += " Arenyze.";
        if (fuzzy > 0) status += $" {fuzzy} used a close spelling.";
        var match = StatsParser.FromNames(rows, source, status);
        match.Playlist = playlist ?? match.Playlist;
        match.FreeForAll = ScoreboardLayout.IsFreeForAllText(match.Playlist);
        return match;
    }

    public async Task<string?> ResolveProfileIdAsync(string name, CancellationToken ct, string platform = "pc")
    {
        if (!ScoreboardText.IsLookupName(name)) return null;
        var query = name.Trim();
        foreach (var player in _store.AllPlayers())
        {
            if (!player.Name.Equals(query, StringComparison.OrdinalIgnoreCase)) continue;
            if (PlayerLinks.KnownProfileId(player.ProfileId) is string cached) return cached;
        }
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is not null)
        {
            try
            {
                var found = await LookupProfilesPhase1Async(session, [query], PlatformType(platform), ct, (_, _, _) => { }).ConfigureAwait(false);
                var hit = found.FirstOrDefault(profile => profile.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
                    ?? found.FirstOrDefault();
                if (PlayerLinks.KnownProfileId(hit?.ProfileId) is string ubi) return ubi;
            }
            catch (Exception ex)
            {
                LobbyLog.Line("Profile id: " + query + " " + ex.Message);
            }
        }
        if (!UseStatsCc) return null;
        try
        {
            var cat = await CatalogAsync(ct).ConfigureAwait(false);
            var json = await _stats.ProfileByNameAsync("pc", query, ct).ConfigureAwait(false);
            var header = StatsParser.Player(JsonRead.ParseObj(json), cat);
            return PlayerLinks.KnownProfileId(header.ProfileId);
        }
        catch (Exception ex)
        {
            LobbyLog.Line("Profile id: " + query + " " + ex.Message);
            return null;
        }
    }

    public async Task<LiveRow> LookupPlayerAsync(string name, string? profileId, string? playlist, CancellationToken ct, string platform = "pc")
    {
        LookupProblem = null;
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is null)
        {
            LookupProblem = !HasUbisoftSession ? "Sign in with Ubisoft in Settings to load player stats."
                : UbisoftSessionExpired ? "Ubisoft session expired — sign in again in Settings"
                : "Could not reach Ubisoft. Try again in a moment.";
            return NamedUnknown(name, profileId);
        }
        var platformType = PlatformType(platform);
        try
        {
            List<UbiProfileRef> found;
            if (!string.IsNullOrWhiteSpace(profileId) && !profileId.StartsWith("sample-", StringComparison.Ordinal))
            {
                found = await _ubi.ProfilesByIdsAsync(session, [profileId], ct).ConfigureAwait(false);
            }
            else
            {
                found = await LookupProfilesPhase1Async(session, [name], platformType, ct, (_, _, _) => { }).ConfigureAwait(false);
            }
            var profile = found.FirstOrDefault();
            if (profile is null)
            {
                LookupProblem = "No Ubisoft account found for " + name + ". The scan may have misread the name.";
                return NamedUnknown(name, profileId);
            }
            var boards = UbiSkillParser.WithProfileIds(await _ubi.FullProfilesAsync(session, [profile.ProfileId], ct).ConfigureAwait(false), [profile.ProfileId]);
            var header = UbiSkillParser.Header(profile, boards);
            header.MaxFlex = UbiSkillParser.LifetimePeak(profile.ProfileId, profile.Platform == "pc" ? "pc" : "console", boards) ?? header.MaxFlex;
            header.Level = await _ubi.LevelSafeAsync(session, profile.ProfileId, ct).ConfigureAwait(false);
            await FetchPeaksAsync([header], TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            header = Remember(header);
            LobbyLog.Line("Player lookup: " + name + " ok");
            return CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden, playlist: playlist), header.ProfileId);
        }
        catch (Exception ex)
        {
            LobbyLog.Line("Player lookup: " + name + " " + ex.Message);
            LookupProblem = ex is ApiException ? ex.Message : "Could not load " + name + ". Try again in a moment.";
            return NamedUnknown(name, profileId);
        }
    }

    LiveRow ApplySelfCache(LiveRow row, string observed, string? playlist)
    {
        var selfName = UbisoftName ?? AccountName;
        if (string.IsNullOrWhiteSpace(selfName) || !observed.Equals(selfName, StringComparison.OrdinalIgnoreCase))
            return row;
        var header = CachedSelfHeader();
        if (header is null) return row;
        return CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden, playlist: playlist), header.ProfileId);
    }

    public async Task EnrichLobbyAsync(LiveMatch match, string? playlist, Action<LiveMatch> updated, CancellationToken ct)
    {
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is null) return;
        var rows = match.TeamA.Concat(match.TeamB).Where(row => !string.IsNullOrWhiteSpace(row.ProfileId) && row.Name != "?").ToList();
        if (rows.Count == 0) return;
        var started = DateTime.UtcNow;
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(12));
        var ids = rows.Select(row => row.ProfileId!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var peaks = FetchPeaksAsync(ids.Select(id => _headers.GetValueOrDefault(id)).OfType<PlayerHeader>().ToList(), TimeSpan.FromSeconds(20), ct);
        try
        {
            // One request covers the whole lobby. Asking per player is what gets an account slowed down.
            Dictionary<string, int> levels = new(StringComparer.OrdinalIgnoreCase);
            try { levels = await _ubi.LevelsAsync(session, ids, wait.Token).ConfigureAwait(false); }
            catch (ApiException ex) { LobbyLog.Line("Lobby lookup: levels HTTP " + ex.Status); }
            var archived = await _ubi.ArchivedSafeAsync(session, ids, wait.Token).ConfigureAwait(false);
            foreach (var row in rows)
            {
                if (!_headers.TryGetValue(row.ProfileId!, out var header)) continue;
                if (levels.GetValueOrDefault(row.ProfileId!) is > 0 and var level) header.Level = level;
                var peak = UbiSkillParser.LifetimePeak(row.ProfileId!, header.Platform == "pc" ? "pc" : "console", [], archived);
                if (peak is not null) header.MaxFlex = peak;
                Publish(row, header);
            }
            updated(match);
            foreach (var row in rows)
            {
                if (!_headers.TryGetValue(row.ProfileId!, out var header)) continue;
                var hs = await _ubi.SummarySafeAsync(session, row.ProfileId!, header.Platform, wait.Token).ConfigureAwait(false);
                var bans = await LookupBansAsync(row.ProfileId!, wait.Token).ConfigureAwait(false);
                if (hs is null && bans is null) continue;
                if (hs is not null) header.Hs = hs;
                if (bans is not null) header = WithBans(header, bans);
                Publish(row, header);
                updated(match);
            }
        }
        catch (OperationCanceledException) { /* the ranks already shown stay */ }
        await peaks.ConfigureAwait(false);
        if (ct.IsCancellationRequested) return;
        foreach (var row in match.TeamA.Concat(match.TeamB).ToList())
            if (!string.IsNullOrWhiteSpace(row.ProfileId) && _headers.TryGetValue(row.ProfileId, out var header))
                Publish(row, header);
        updated(match);

        void Publish(LiveRow row, PlayerHeader header)
        {
            Remember(header);
            ReplaceRow(match, CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden, playlist: playlist), header.ProfileId));
        }

        static PlayerHeader WithBans(PlayerHeader header, BanInfo bans) => new()
        {
            ProfileId = header.ProfileId,
            UserId = header.UserId,
            Username = header.Username,
            Platform = header.Platform,
            Level = header.Level,
            Hidden = header.Hidden,
            AvatarUrl = header.AvatarUrl,
            LastPlayed = header.LastPlayed,
            Bans = bans,
            Flex = header.Flex,
            Solo = header.Solo,
            MaxFlex = header.MaxFlex,
            MaxSolo = header.MaxSolo,
            SeasonId = header.SeasonId,
            SeasonLabel = header.SeasonLabel,
            Hs = header.Hs,
            Ranked = header.Ranked,
            RankedSolo = header.RankedSolo,
            Casual = header.Casual,
            Unranked = header.Unranked,
            Arcade = header.Arcade,
        };
        LobbyLog.Line("Lobby lookup: phase2_done (" + (int)(DateTime.UtcNow - started).TotalMilliseconds + "ms)");
    }

    static void ReplaceRow(LiveMatch match, LiveRow next)
    {
        for (var i = 0; i < match.TeamA.Count; i++)
        {
            if (match.TeamA[i].ProfileId == next.ProfileId || match.TeamA[i].Name.Equals(next.Name, StringComparison.OrdinalIgnoreCase))
            {
                match.TeamA[i] = next;
                return;
            }
        }
        for (var i = 0; i < match.TeamB.Count; i++)
        {
            if (match.TeamB[i].ProfileId == next.ProfileId || match.TeamB[i].Name.Equals(next.Name, StringComparison.OrdinalIgnoreCase))
            {
                match.TeamB[i] = next;
                return;
            }
        }
    }

    (LiveRow Row, bool Fuzzy) ResolveCached(string observed, List<(string Name, string? ProfileId)> known, Dictionary<string, PlayerHeader> resolved, string? playlist)
    {
        if (string.IsNullOrWhiteSpace(observed) || observed == "?")
            return (NamedUnknown("?", null), false);
        if (resolved.TryGetValue(observed, out var direct))
            return (RowAsync(direct, playlist), false);
        foreach (var variant in ScoreboardText.OcrVariants(observed))
        {
            if (resolved.TryGetValue(variant, out var hit))
                return (RowAsync(hit, playlist), !variant.Equals(observed, StringComparison.Ordinal));
        }
        var closeHit = resolved.FirstOrDefault(kv => ScoreboardText.TryMatch(observed, [(kv.Key, kv.Value.ProfileId)], out _, out _, out _));
        if (closeHit.Value is not null && ScoreboardText.TryMatch(observed, [(closeHit.Key, closeHit.Value.ProfileId)], out _, out _, out var closeFuzzy))
            return (RowAsync(closeHit.Value, playlist), closeFuzzy);
        var have = ScoreboardText.TryMatch(observed, known, out var matchedName, out var matchedId, out var fuzzy);
        if (have && !string.IsNullOrWhiteSpace(matchedId) && _headers.TryGetValue(matchedId, out var cached))
            return (RowAsync(cached, playlist), fuzzy);
        if (have && !string.IsNullOrWhiteSpace(matchedId))
            return (NamedUnknown(matchedName, matchedId), fuzzy);
        return (NamedUnknown(observed, null), false);
    }

    static async Task<T> TimedAsync<T>(Func<Task<T>> work, string name, CancellationToken ct)
    {
        try { return await work().ConfigureAwait(false); }
        catch (ApiException ex)
        {
            LobbyLog.Line("Lobby lookup: " + name + " HTTP " + ex.Status);
            throw;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            LobbyLog.Line("Lobby lookup: " + name + " timeout");
            throw;
        }
    }

    async Task FillLevelsAsync(UbiSession session, List<UbiProfileRef> found, Dictionary<string, PlayerHeader> resolved, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(4);
        var tasks = found.Select(async profile =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var one = CancellationTokenSource.CreateLinkedTokenSource(ct);
                one.CancelAfter(TimeSpan.FromSeconds(5));
                var level = await _ubi.LevelSafeAsync(session, profile.ProfileId, one.Token).ConfigureAwait(false);
                if (level <= 0 || !resolved.TryGetValue(profile.Name, out var header)) return;
                header.Level = level;
                resolved[profile.Name] = Remember(header);
            }
            catch (OperationCanceledException) { /* level is optional */ }
            catch (ApiException) { /* level is optional */ }
            finally { gate.Release(); }
        });
        try { await Task.WhenAll(tasks).ConfigureAwait(false); }
        catch (OperationCanceledException) { /* keep ranks even if levels stall */ }
    }

    async Task EnrichHeadersAsync(UbiSession session, List<UbiProfileRef> found, Dictionary<string, PlayerHeader> resolved, IReadOnlyList<SkillBoard> current, CancellationToken ct)
    {
        using var archiveWait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        archiveWait.CancelAfter(TimeSpan.FromSeconds(3));
        var archiveTask = _ubi.ArchivedSafeAsync(session, found.Select(p => p.ProfileId).ToList(), archiveWait.Token);
        var tasks = found.Select(async profile =>
        {
            using var slow = CancellationTokenSource.CreateLinkedTokenSource(ct);
            slow.CancelAfter(TimeSpan.FromSeconds(6));
            try
            {
                var level = await _ubi.LevelSafeAsync(session, profile.ProfileId, slow.Token).ConfigureAwait(false);
                var hs = await _ubi.SummarySafeAsync(session, profile.ProfileId, profile.Platform, slow.Token).ConfigureAwait(false);
                if (!resolved.TryGetValue(profile.Name, out var header)) return;
                header.Level = level > 0 ? level : header.Level;
                header.Hs = hs ?? header.Hs;
                resolved[profile.Name] = Remember(header);
            }
            catch (OperationCanceledException) { /* optional enrichment must not drop the lobby */ }
            catch (ApiException) { /* optional enrichment must not drop the lobby */ }
        });
        await Task.WhenAll(tasks).ConfigureAwait(false);
        List<SkillBoard> archived = [];
        try { archived = await archiveTask.ConfigureAwait(false); }
        catch (OperationCanceledException) { /* lifetime peak stays on current-season max */ }
        if (archived.Count == 0) return;
        foreach (var profile in found)
        {
            if (!resolved.TryGetValue(profile.Name, out var header)) continue;
            var peak = UbiSkillParser.LifetimePeak(profile.ProfileId, profile.Platform == "pc" ? "pc" : "console", current, archived);
            if (peak is not null) header.MaxFlex = peak;
            resolved[profile.Name] = Remember(header);
        }
    }

    async Task<(LiveRow Row, bool Fuzzy)> ResolveNameAsync(string observed, List<(string Name, string? ProfileId)> known, Dictionary<string, PlayerHeader> resolved, string platformType, string? playlist, CancellationToken ct)
    {
        if (resolved.TryGetValue(observed, out var direct))
            return (RowAsync(direct, playlist), false);
        foreach (var variant in ScoreboardText.OcrVariants(observed))
        {
            if (resolved.TryGetValue(variant, out var hit))
                return (RowAsync(hit, playlist), !variant.Equals(observed, StringComparison.Ordinal));
        }
        var closeHit = resolved.FirstOrDefault(kv => ScoreboardText.TryMatch(observed, [(kv.Key, kv.Value.ProfileId)], out _, out _, out _));
        if (closeHit.Value is not null && ScoreboardText.TryMatch(observed, [(closeHit.Key, closeHit.Value.ProfileId)], out _, out _, out var closeFuzzy))
            return (RowAsync(closeHit.Value, playlist), closeFuzzy);

        var have = ScoreboardText.TryMatch(observed, known, out var matchedName, out var matchedId, out var fuzzy);
        var query = have ? matchedName : observed;
        if (HasArenyzeKey)
        {
            try
            {
                using var slow = CancellationTokenSource.CreateLinkedTokenSource(ct);
                slow.CancelAfter(TimeSpan.FromSeconds(6));
                var json = await _arenyze.ProfileAsync(query, platformType, slow.Token).ConfigureAwait(false);
                var header = ArenyzeParser.Profile(json);
                if (header is not null)
                    return (CopySelf(StatsParser.RowFromProfile(Remember(header), header.Username, header.Hidden, playlist: playlist), header.ProfileId), fuzzy);
            }
            catch (ApiException) { /* fall through */ }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* optional source timed out */ }
        }
        if (UseStatsCc)
        {
            try
            {
                var cat = await CatalogAsync(ct).ConfigureAwait(false);
                var json = await _cache.GetOrAddAsync("byname:" + query.ToLowerInvariant(), TimeSpan.FromMinutes(10),
                    t => _stats.ProfileByNameAsync("pc", query, t), ct).ConfigureAwait(false);
                var header = StatsParser.Player(JsonRead.ParseObj(json), cat);
                return (CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden, playlist: playlist), header.ProfileId), fuzzy);
            }
            catch (ApiException) { /* name stays unmatched */ }
        }
        if (have && !string.IsNullOrWhiteSpace(matchedId) && _headers.TryGetValue(matchedId, out var cached))
            return (RowAsync(cached, playlist), fuzzy);
        if (have && !string.IsNullOrWhiteSpace(matchedId))
            return (NamedUnknown(matchedName, matchedId), fuzzy);
        return (NamedUnknown(observed, null), false);
    }

    async Task<List<UbiProfileRef>> LookupProfilesPhase1Async(UbiSession session, IReadOnlyList<string> queries, string platformType, CancellationToken ct, Action<string, int, int> timed)
    {
        var found = new List<UbiProfileRef>();
        if (queries.Count == 0) return found;
        var uplayWatch = System.Diagnostics.Stopwatch.StartNew();
        await LookupBatchOrParallelAsync(session, queries, platformType, found, ct).ConfigureAwait(false);
        timed(platformType, found.Count, (int)uplayWatch.ElapsedMilliseconds);

        var missing = UnmatchedQueries(queries, found);
        if (missing.Count > 0)
        {
            var others = new[] { "xbl", "psn" }.Where(platform => !platform.Equals(platformType, StringComparison.OrdinalIgnoreCase)).ToArray();
            var extra = await Task.WhenAll(others.Select(async platform =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var before = found.Count;
                var hits = await LookupBatchSafeAsync(session, missing, platform, ct).ConfigureAwait(false);
                timed(platform, hits.Count, (int)watch.ElapsedMilliseconds);
                _ = before;
                return hits;
            })).ConfigureAwait(false);
            foreach (var hits in extra)
                AddHits(found, hits);
        }

        missing = UnmatchedQueries(queries, found);
        var swaps = ScoreboardText.CommonOcrSwaps(missing)
            .Where(name => !queries.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Take(20)
            .ToList();
        if (swaps.Count > 0)
            await LookupBatchOrParallelAsync(session, swaps, "uplay", found, ct).ConfigureAwait(false);

        return found
            .GroupBy(p => p.ProfileId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    async Task LookupBatchOrParallelAsync(UbiSession session, IReadOnlyList<string> names, string platform, List<UbiProfileRef> found, CancellationToken ct)
    {
        var clean = ScoreboardText.LookupNames(names);
        if (clean.Count == 0) return;
        try
        {
            using var batch = CancellationTokenSource.CreateLinkedTokenSource(ct);
            batch.CancelAfter(TimeSpan.FromSeconds(5));
            AddHits(found, await _ubi.LookupNamesAsync(session, clean, platform, batch.Token).ConfigureAwait(false));
            return;
        }
        catch (ApiException ex)
        {
            LobbyLog.Line("Lobby lookup: namesOnPlatform " + platform + " HTTP " + ex.Status);
            if (clean.Count == 1) return;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return;
        }

        using var gate = new SemaphoreSlim(4);
        var tasks = clean.Select(async name =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var one = CancellationTokenSource.CreateLinkedTokenSource(ct);
                one.CancelAfter(TimeSpan.FromSeconds(5));
                return await _ubi.LookupNamesAsync(session, [name], platform, one.Token).ConfigureAwait(false);
            }
            catch (ApiException) { return []; }
            catch (OperationCanceledException) { return []; }
            finally { gate.Release(); }
        });
        foreach (var hits in await Task.WhenAll(tasks).ConfigureAwait(false))
            AddHits(found, hits);
    }

    async Task<List<UbiProfileRef>> LookupBatchSafeAsync(UbiSession session, IReadOnlyList<string> names, string platform, CancellationToken ct)
    {
        var found = new List<UbiProfileRef>();
        await LookupBatchOrParallelAsync(session, names, platform, found, ct).ConfigureAwait(false);
        return found;
    }

    static void AddHits(List<UbiProfileRef> found, IEnumerable<UbiProfileRef> hits)
    {
        foreach (var hit in hits)
        {
            if (found.Any(p => p.ProfileId.Equals(hit.ProfileId, StringComparison.OrdinalIgnoreCase))) continue;
            found.Add(hit);
        }
    }

    static List<string> UnmatchedQueries(IReadOnlyList<string> queries, IReadOnlyList<UbiProfileRef> found)
    {
        var known = found.Select(p => (p.Name, (string?)p.ProfileId)).ToList();
        return queries.Where(query => !ScoreboardText.TryMatch(query, known, out _, out _, out _)).ToList();
    }

    static void BindObserved(string observed, IReadOnlyList<UbiProfileRef> found, IReadOnlyDictionary<string, PlayerHeader> byId, Dictionary<string, PlayerHeader> resolved)
    {
        if (resolved.ContainsKey(observed)) return;
        var known = found.Select(p => (p.Name, (string?)p.ProfileId)).ToList();
        if (!ScoreboardText.TryMatch(observed, known, out _, out var id, out _) || string.IsNullOrWhiteSpace(id)) return;
        if (byId.TryGetValue(id, out var header))
            resolved[observed] = header;
    }

    LiveRow RowAsync(PlayerHeader header, string? playlist = null) =>
        CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden, playlist: playlist), header.ProfileId);

    static LiveRow NamedUnknown(string name, string? profileId) => new()
    {
        Name = string.IsNullOrWhiteSpace(name) ? "?" : name,
        ProfileId = profileId,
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
        ReputationUrl = string.IsNullOrWhiteSpace(profileId) ? "https://reputation.gg/" : ReputationLinks.Profile(name, profileId),
    };

    public async Task<PresenceSnapshot> PresenceAsync(CancellationToken ct)
    {
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is null)
            return new PresenceSnapshot { SignedIn = false, Phase = "signed-out", Activity = "Sign in with Ubisoft to detect whether you are in a match." };
        return await _ubi.PresenceAsync(session, ct).ConfigureAwait(false);
    }

    public Task RequestUpdateAsync(string profileId, CancellationToken ct)
    {
        _cache.Clear();
        _ubi.Cache.Invalidate();
        _arenyze.Cache.Invalidate();
        if (UseStatsCc)
        {
            _stats.Invalidate();
            return _stats.UpdateAsync(profileId, ct);
        }
        return Task.CompletedTask;
    }

    public IReadOnlyList<ProgressPoint> LocalHistory(string profileId) => _store.History(profileId);

    async Task<PlayerHeader> LoadHeaderAsync(string profileId, CancellationToken ct)
    {
        var header = await TryHeaderAsync(profileId, ct).ConfigureAwait(false);
        if (header is not null) return header;
        throw new ApiException(DataSources.Prompt, 401, "missing_source");
    }

    async Task<PlayerHeader?> TryHeaderAsync(string profileId, CancellationToken ct)
    {
        if (_headers.TryGetValue(profileId, out var cached)) return cached;
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is not null)
        {
            try
            {
                var profiles = await _ubi.ProfilesByIdsAsync(session, [profileId], ct).ConfigureAwait(false);
                var profile = profiles.FirstOrDefault();
                if (profile is not null)
                {
                    var boards = await _ubi.FullProfilesAsync(session, [profileId], ct).ConfigureAwait(false);
                    var level = await _ubi.LevelSafeAsync(session, profileId, ct).ConfigureAwait(false);
                    var hs = await _ubi.SummarySafeAsync(session, profileId, profile.Platform, ct).ConfigureAwait(false);
                    using var archiveWait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    archiveWait.CancelAfter(TimeSpan.FromSeconds(3));
                    var archived = await _ubi.ArchivedSafeAsync(session, [profileId], archiveWait.Token).ConfigureAwait(false);
                    var header = UbiSkillParser.Header(profile, boards, level, hs);
                    header.MaxFlex = UbiSkillParser.LifetimePeak(profile.ProfileId, profile.Platform == "pc" ? "pc" : "console", boards, archived) ?? header.MaxFlex;
                    await FetchPeaksAsync([header], TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                    return Remember(header);
                }
            }
            catch (ApiException) { /* optional sources next */ }
        }
        if (HasArenyzeKey)
        {
            var name = AccountName;
            if (!string.IsNullOrWhiteSpace(name) && (SelfProfileId is null || SelfProfileId == profileId))
            {
                try
                {
                    var json = await _arenyze.ProfileAsync(name, "uplay", ct).ConfigureAwait(false);
                    var header = ArenyzeParser.Profile(json);
                    if (header is not null) return Remember(header);
                }
                catch (ApiException) { /* optional */ }
            }
        }
        if (!UseStatsCc) return null;
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        return Remember(StatsParser.Player(JsonRead.ParseObj(await CachedStatsProfile(profileId, ct).ConfigureAwait(false)), cat));
    }

    async Task<List<PlayerHeader>> LinkedHeadersAsync(PlayerHeader header, CancellationToken ct)
    {
        var list = new List<PlayerHeader>();
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is null || string.IsNullOrWhiteSpace(header.UserId)) return list;
        try
        {
            var linked = await _ubi.LinkedProfilesAsync(session, header.UserId, ct).ConfigureAwait(false);
            var ids = linked.Select(p => p.ProfileId).ToList();
            var boards = ids.Count == 0 ? [] : await _ubi.FullProfilesAsync(session, ids, ct).ConfigureAwait(false);
            foreach (var profile in linked)
            {
                if (profile.ProfileId.Equals(header.ProfileId, StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(Remember(UbiSkillParser.Header(profile, boards)));
            }
        }
        catch (ApiException) { /* platform switcher can stay empty */ }
        return list;
    }

    async Task<string> CachedStatsProfile(string profileId, CancellationToken ct) =>
        await _cache.GetOrAddAsync("profile:" + profileId, TimeSpan.FromMinutes(10),
            t => _stats.ProfileAsync(profileId, t), ct).ConfigureAwait(false);

    List<MatchListItem> LocalMatches(string profileId) =>
        _store.Rosters(profileId)
            .OrderByDescending(r => r.PlayedAt ?? DateTimeOffset.MinValue)
            .Select(r => new MatchListItem
            {
                Id = r.MatchKey,
                Map = r.Map,
                Playlist = r.Playlist,
                Started = r.PlayedAt ?? DateTimeOffset.UtcNow,
                Ended = r.PlayedAt ?? DateTimeOffset.UtcNow,
            }).ToList();

    PlayerHeader Remember(PlayerHeader header)
    {
        if (!string.IsNullOrWhiteSpace(header.ProfileId))
        {
            if (header.MaxSolo is { Unknown: false } solo && (header.MaxFlex is null || header.MaxFlex.Unknown || (header.MaxFlex.Rp ?? 0) < (solo.Rp ?? 0)))
                header.MaxFlex = solo;
            if (SavedPeak.Parse(_store.Get(SavedPeak.Key(header.ProfileId))) is SavedPeak peak)
                header.MaxFlex = peak.Best(header.MaxFlex);
            _headers[header.ProfileId] = header;
        }
        SaveSelfCache(header);
        return header;
    }

    /// <summary>Saves the all-season peak of each player who does not have one for this season yet.</summary>
    async Task FetchPeaksAsync(IReadOnlyList<PlayerHeader> players, TimeSpan limit, CancellationToken ct)
    {
        if (!HasArenyzeKey) return;
        var due = players.Where(player => !string.IsNullOrWhiteSpace(player.ProfileId) && !player.Hidden
            && (SavedPeak.Parse(_store.Get(SavedPeak.Key(player.ProfileId))) is not SavedPeak saved || saved.Season < player.SeasonId)).ToList();
        if (due.Count == 0) return;
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(limit);
        var got = 0;
        await Task.WhenAll(due.Select(async player =>
        {
            try
            {
                var json = await _arenyze.ProfileAsync(player.Username, PlatformType(player.Platform), wait.Token, keep: false).ConfigureAwait(false);
                // Arenyze looks people up by name, so make sure it is the same account.
                if (ArenyzeParser.Profile(json)?.ProfileId.Equals(player.ProfileId, StringComparison.OrdinalIgnoreCase) != true) return;
                if (SavedPeak.FromArenyze(JsonRead.ParseObj(json), player.SeasonId) is not SavedPeak peak) return;
                _store.Set(SavedPeak.Key(player.ProfileId), peak.ToJson());
                Interlocked.Increment(ref got);
            }
            catch (Exception ex) when (ex is ApiException or OperationCanceledException or System.Text.Json.JsonException or HttpRequestException) { /* Max stays on this season */ }
        })).ConfigureAwait(false);
        LobbyLog.Line("Lifetime peaks: " + got + " of " + due.Count + " loaded");
    }

    LiveRow CopySelf(LiveRow row, string? id)
    {
        if (id is null || SelfProfileId is null || !id.Equals(SelfProfileId, StringComparison.OrdinalIgnoreCase)) return row;
        return new LiveRow
        {
            Name = row.Name,
            ProfileId = row.ProfileId,
            Unknown = row.Unknown,
            IsSelf = true,
            Level = row.Level,
            Flex = row.Flex,
            FlexColor = row.FlexColor,
            Solo = row.Solo,
            SoloColor = row.SoloColor,
            MaxRank = row.MaxRank,
            MaxColor = row.MaxColor,
            Matches = row.Matches,
            Wr = row.Wr,
            Kd = row.Kd,
            Kpm = row.Kpm,
            Hs = row.Hs,
            Atk1 = row.Atk1,
            Atk2 = row.Atk2,
            Def1 = row.Def1,
            Def2 = row.Def2,
            UbisoftBan = row.UbisoftBan,
            ReputationBan = row.ReputationBan,
            ReputationUrl = row.ReputationUrl,
            KdValue = row.KdValue,
            WrValue = row.WrValue,
            KpmValue = row.KpmValue,
            MatchesValue = row.MatchesValue,
        };
    }

    async Task<UbiSession?> EnsureSessionAsync(CancellationToken ct)
    {
        if (_session.IsFresh) return _session;
        if (string.IsNullOrEmpty(_session.RememberTicket)) return _session.Ticket is null ? null : _session;
        // Startup asks from several places at once. Renew once and let the others reuse it.
        await _sessionGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var current = _session;
            if (current.IsFresh) return current;
            if (string.IsNullOrEmpty(current.RememberTicket)) return null;
            var refreshed = await _ubi.RememberAsync(current.RememberTicket, ct).ConfigureAwait(false);
            if (!ReferenceEquals(current, _session)) return _session.Ticket is null ? null : _session;
            refreshed.Email = current.Email;
            Adopt(refreshed);
            return _session;
        }
        catch (ApiException ex) when (ex.Status is 401 or 403)
        {
            _ubi.MarkExpired();
            return null;
        }
        catch (ApiException)
        {
            return null;
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    void Adopt(UbiSession session, bool newLogin = false)
    {
        if (newLogin && string.IsNullOrWhiteSpace(session.ProfileId)) ForgetAccount();
        if (!newLogin)
        {
            // A renewal can leave these out. It is still the same account.
            session.UserId ??= _session.UserId;
            session.ProfileId ??= _session.ProfileId;
            session.Name ??= _session.Name;
        }
        _session = session;
        _ubi.MarkSignedIn();
        var blob = _secrets.Load();
        blob.UbiTicket = session.Ticket;
        blob.UbiSessionId = session.SessionId;
        blob.UbiRemember = session.RememberTicket;
        blob.UbiUserId = session.UserId;
        blob.UbiProfileId = session.ProfileId;
        blob.UbiName = session.Name;
        blob.UbiEmail = session.Email;
        blob.UbiExpiration = session.Expiration;
        _secrets.Save(blob);
        UseAccount(session.ProfileId);
        AccountChanged?.Invoke();
    }

    static string PlatformType(string? platform) => GamePlatforms.Normalize(platform) switch
    {
        "xbl" => "xbl",
        "psn" => "psn",
        _ => "uplay",
    };

    static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
