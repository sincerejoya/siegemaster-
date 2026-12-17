using System.Text.Json.Nodes;

namespace SiegeSlim.Core;

public interface ISiegeData
{
    bool HasStatsKey { get; }
    string? AccountName { get; }
    string? UbisoftName { get; }
    string? SelfProfileId { get; }
    AppPreferences Preferences { get; }
    event Action? AccountChanged;

    Task<GameCatalog> CatalogAsync(CancellationToken ct);
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, CancellationToken ct);
    Task<ProfilePageData> ProfileAsync(string profileId, CancellationToken ct);
    Task<PlayerHeader> HeaderAsync(string profileId, CancellationToken ct);
    Task<HomeDashboard> HomeAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct);
    Task<IReadOnlyList<MatchListItem>> MatchesAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct);
    Task<IReadOnlyList<OperatorStat>> OperatorsAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct);
    Task<IReadOnlyList<MapStat>> MapsAsync(string profileId, string? season, string? playlist, CancellationToken ct);
    Task<IReadOnlyList<EncounterRow>> EncountersAsync(string profileId, string? season, string? playlist, CancellationToken ct);
    Task<IReadOnlyList<SeasonRow>> SeasonsAsync(string profileId, CancellationToken ct);
    Task<IReadOnlyList<ChartPoint>> SessionsAsync(string profileId, string? playlist, CancellationToken ct);
    Task<LeaderboardPage> LeaderboardAsync(string boardId, string stat, string platform, int page, CancellationToken ct);
    Task<Distribution> DistributionAsync(string? season, string platform, string? playlist, CancellationToken ct);
    Task<LiveMatch?> LatestMatchAsync(string profileId, CancellationToken ct);
    Task<LiveMatch?> MatchAsync(string matchId, CancellationToken ct);
    Task<LiveMatch> LookupNamesAsync(IReadOnlyList<string> names, string source, CancellationToken ct);
    Task<PresenceSnapshot> PresenceAsync(CancellationToken ct);
    Task RequestUpdateAsync(string profileId, CancellationToken ct);
    Task SignInAsync(string email, string password, CancellationToken ct);
    Task CompleteTwoFactorAsync(string code, CancellationToken ct);
    Task SignOutAsync();
    void SetApiKey(string? key);
    void SetDisplayName(string? name);
    void SetSelf(string profileId);
    Task<PlayerHeader?> LookupPcUsernameAsync(string username, CancellationToken ct);
    Task<string?> LookupProfileNameAsync(string profileId, CancellationToken ct);
    void SavePreferences();
    IReadOnlyList<ProgressPoint> LocalHistory(string profileId);
    string Hotkey { get; set; }
    double OverlayOpacity { get; set; }
    bool NeedsTwoFactor { get; }
    string? StatsNotice { get; }
}

public sealed class SiegeData : ISiegeData
{
    readonly StatsCcClient _stats;
    readonly UbiClient _ubi;
    readonly LocalStore _store;
    readonly ISecretStore _secrets;
    readonly TtlCache _cache = new();
    UbiSession _session = new();
    string? _pendingTwoFactor;
    GameCatalog? _catalog;

    public SiegeData(StatsCcClient stats, UbiClient ubi, LocalStore store, ISecretStore secrets)
    {
        _stats = stats;
        _ubi = ubi;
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
    }

    public AppPreferences Preferences { get; private set; }

    public void SavePreferences() => Preferences.Save(_store);

    public bool HasStatsKey => !string.IsNullOrWhiteSpace(_secrets.Load().StatsCcApiKey);
    public string? UbisoftName => _session.Name ?? Blank(_secrets.Load().UbiName);
    public string? AccountName => UbisoftName ?? Blank(_store.Get("display-name"));
    public string? SelfProfileId => _store.Get("self") ?? _session.ProfileId;
    public bool NeedsTwoFactor => _pendingTwoFactor is not null;
    public string? StatsNotice => _stats.Notice;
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

    public void SetDisplayName(string? name)
    {
        _store.Set("display-name", string.IsNullOrWhiteSpace(name) ? null : name.Trim());
        AccountChanged?.Invoke();
    }

    public async Task<PlayerHeader?> LookupPcUsernameAsync(string username, CancellationToken ct)
    {
        if (!HasStatsKey || string.IsNullOrWhiteSpace(username)) return null;
        var json = await _stats.ProfileByNameAsync("pc", username.Trim(), ct).ConfigureAwait(false);
        var header = StatsParser.PlayerFromProfileJson(json, await CatalogAsync(ct).ConfigureAwait(false));
        return string.IsNullOrWhiteSpace(header.ProfileId) ? null : header;
    }

    public async Task<string?> LookupProfileNameAsync(string profileId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return null;
        if (HasStatsKey)
        {
            try
            {
                var json = await _stats.ProfileAsync(profileId, ct).ConfigureAwait(false);
                var header = StatsParser.PlayerFromProfileJson(json, null);
                if (ProfileNames.IsAccountName(header.Username)) return header.Username.Trim();
            }
            catch (ApiException) { /* try the signed-in Ubisoft session next */ }
        }
        if (_session.Ticket is null) return null;
        try
        {
            var header = await _ubi.LookupProfileAsync(_session, profileId, ct).ConfigureAwait(false);
            return header is not null && ProfileNames.IsAccountName(header.Username) ? header.Username.Trim() : null;
        }
        catch (ApiException) { return null; }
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
            return;
        }
        _pendingTwoFactor = null;
        Adopt(session);
    }

    public async Task CompleteTwoFactorAsync(string code, CancellationToken ct)
    {
        if (_pendingTwoFactor is null) throw new ApiException("Enter your email and password first.", 400);
        var session = await _ubi.CompleteTwoFactorAsync(_pendingTwoFactor, code, ct).ConfigureAwait(false);
        session.Email = _session.Email;
        _pendingTwoFactor = null;
        Adopt(session);
    }

    public Task SignOutAsync()
    {
        _pendingTwoFactor = null;
        _session = new UbiSession();
        var blob = _secrets.Load();
        blob.UbiTicket = blob.UbiSessionId = blob.UbiRemember = blob.UbiUserId = blob.UbiProfileId = blob.UbiName = blob.UbiEmail = null;
        blob.UbiExpiration = null;
        _secrets.Save(blob);
        AccountChanged?.Invoke();
        return Task.CompletedTask;
    }

    public async Task<GameCatalog> CatalogAsync(CancellationToken ct)
    {
        if (_catalog is not null) return _catalog;
        if (!HasStatsKey)
        {
            _catalog = new GameCatalog
            {
                Seasons = [new() { Slug = "", Name = "Current" }],
                Playlists = StatsParser.DefaultBoards().Count == 0 ? [] : FallbackPlaylists(),
                Maps = [new() { Slug = "", Name = "All" }],
                Boards = StatsParser.DefaultBoards(),
            };
            return _catalog;
        }
        try
        {
            var json = await _cache.GetOrAddAsync("config", TimeSpan.FromHours(6), t => _stats.GetConfigAsync(t), ct).ConfigureAwait(false);
            _catalog = StatsParser.Catalog(json);
        }
        catch (ApiException)
        {
            _catalog = new GameCatalog
            {
                Seasons = [new() { Slug = "", Name = "Current" }],
                Playlists = FallbackPlaylists(),
                Maps = [new() { Slug = "", Name = "All" }],
                Boards = StatsParser.DefaultBoards(),
            };
        }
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
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        if (HasStatsKey)
        {
            var json = await _cache.GetOrAddAsync("search:" + query.ToLowerInvariant(), TimeSpan.FromMinutes(5),
                t => _stats.SearchAsync(query, t), ct).ConfigureAwait(false);
            return StatsParser.Search(json, cat);
        }
        var session = await EnsureSessionAsync(ct).ConfigureAwait(false);
        if (session?.Ticket is null) return [];
        var one = await _ubi.LookupAsync(session, query, cat, ct).ConfigureAwait(false);
        return one is null ? [] : [new SearchHit { Player = one }];
    }

    public async Task<PlayerHeader> HeaderAsync(string profileId, CancellationToken ct)
    {
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        RequireKey();
        var json = await CachedProfile(profileId, ct).ConfigureAwait(false);
        return StatsParser.Player(JsonRead.ParseObj(json), cat);
    }

    public async Task<ProfilePageData> ProfileAsync(string profileId, CancellationToken ct)
    {
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        RequireKey();
        var json = await _cache.GetOrAddAsync("profile:" + profileId, TimeSpan.FromMinutes(10),
            t => _stats.ProfileAsync(profileId, t), ct).ConfigureAwait(false);
        var root = JsonRead.ParseObj(json);
        var header = StatsParser.Player(root, cat);
        var past = await SummarySafe(profileId, null, DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow, ct).ConfigureAwait(false);
        var sessions = await SessionsAsync(profileId, "ranked", ct).ConfigureAwait(false);
        var ops = await OperatorsAsync(profileId, null, null, null, ct).ConfigureAwait(false);
        if (SelfProfileId is not null && profileId == SelfProfileId)
            _store.Remember(profileId, header);
        var modes = new List<ModeRate>();
        if (header.Ranked is not null) modes.Add(new ModeRate { Name = "Ranked Flex", Kd = header.Ranked.Kd, Wr = header.Ranked.Wr });
        if (header.RankedSolo is not null) modes.Add(new ModeRate { Name = "Ranked Solo/Duo", Kd = header.RankedSolo.Kd, Wr = header.RankedSolo.Wr });
        return new ProfilePageData
        {
            Header = header,
            OtherPlatforms = ReadPlatforms(root, cat),
            Modes = modes,
            TopAttack = ops.Where(o => o.Side == "attack").Take(3).ToList(),
            TopDefense = ops.Where(o => o.Side == "defense").Take(3).ToList(),
            Past7Days = past,
            SessionRank = sessions.ToList(),
            Aliases = ReadAliases(root),
        };
    }

    public async Task<HomeDashboard> HomeAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct)
    {
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        RequireKey();
        var window = season is not null && cat.SeasonWindows.TryGetValue(season, out var w) ? w : ((DateTimeOffset Start, DateTimeOffset End)?)null;
        var prev = PreviousWindow(cat, season);
        var current = await SummarySafe(profileId, playlist, window?.Start, window?.End, ct).ConfigureAwait(false);
        RateLine? previous = null;
        if (prev is not null)
            previous = await SummarySafe(profileId, playlist, prev.Value.Start, prev.Value.End, ct).ConfigureAwait(false);
        var matches = await MatchesAsync(profileId, season, playlist, map, ct).ConfigureAwait(false);
        var ops = await OperatorsAsync(profileId, season, playlist, map, ct).ConfigureAwait(false);
        var maps = await MapsAsync(profileId, season, playlist, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(map))
            maps = maps.Where(m => m.Slug == map).ToList();
        var header = StatsParser.Player(JsonRead.ParseObj(await CachedProfile(profileId, ct).ConfigureAwait(false)), cat);
        if (SelfProfileId == profileId) _store.Remember(profileId, header);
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
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var key = $"matches:{profileId}:{season}:{playlist}:{map}";
        var json = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(5),
            t => _stats.MatchesAsync(profileId, Empty(season), Empty(playlist), Empty(map), 20, t), ct).ConfigureAwait(false);
        return StatsParser.Matches(json, cat);
    }

    public async Task<IReadOnlyList<OperatorStat>> OperatorsAsync(string profileId, string? season, string? playlist, string? map, CancellationToken ct)
    {
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var key = $"ops:{profileId}:{season}:{playlist}:{map}";
        var json = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(15),
            t => _stats.OperatorsAsync(profileId, Empty(season), Empty(playlist), Empty(map), t), ct).ConfigureAwait(false);
        return StatsParser.Operators(json, cat);
    }

    public async Task<IReadOnlyList<MapStat>> MapsAsync(string profileId, string? season, string? playlist, CancellationToken ct)
    {
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var key = $"maps:{profileId}:{season}:{playlist}";
        var json = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(15),
            t => _stats.MapsAsync(profileId, Empty(season), Empty(playlist), t), ct).ConfigureAwait(false);
        return StatsParser.Maps(json, cat);
    }

    public async Task<IReadOnlyList<EncounterRow>> EncountersAsync(string profileId, string? season, string? playlist, CancellationToken ct)
    {
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var json = await _cache.GetOrAddAsync($"enc:{profileId}:{season}:{playlist}", TimeSpan.FromMinutes(15),
            t => _stats.EncountersAsync(profileId, Empty(season), Empty(playlist), t), ct).ConfigureAwait(false);
        return StatsParser.Encounters(json, cat);
    }

    public async Task<IReadOnlyList<SeasonRow>> SeasonsAsync(string profileId, CancellationToken ct)
    {
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var root = JsonRead.ParseObj(await CachedProfile(profileId, ct).ConfigureAwait(false));
        return StatsParser.SeasonRows(root, cat);
    }

    public async Task<IReadOnlyList<ChartPoint>> SessionsAsync(string profileId, string? playlist, CancellationToken ct)
    {
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var json = await _cache.GetOrAddAsync($"sess:{profileId}:{playlist}", TimeSpan.FromMinutes(10),
            t => _stats.SessionsAsync(profileId, Empty(playlist), t), ct).ConfigureAwait(false);
        return StatsParser.Sessions(json, cat);
    }

    public async Task<LeaderboardPage> LeaderboardAsync(string boardId, string stat, string platform, int page, CancellationToken ct)
    {
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var board = cat.Boards.FirstOrDefault(b => b.Id == boardId) ?? cat.Boards[0];
        var json = await _cache.GetOrAddAsync($"lb:{board.Id}:{stat}:{platform}:{page}", TimeSpan.FromMinutes(3),
            t => _stats.LeaderboardAsync(board, stat, platform, cat.CurrentSeason, page, t), ct).ConfigureAwait(false);
        return StatsParser.Leaderboard(json, cat);
    }

    public async Task<Distribution> DistributionAsync(string? season, string platform, string? playlist, CancellationToken ct)
    {
        RequireKey();
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var json = await _cache.GetOrAddAsync($"dist:{season}:{platform}:{playlist}", TimeSpan.FromMinutes(15),
            t => _stats.DistributionAsync(season ?? cat.CurrentSeason, platform, Empty(playlist), t), ct).ConfigureAwait(false);
        return StatsParser.Distribution(json, cat);
    }

    public async Task<LiveMatch?> LatestMatchAsync(string profileId, CancellationToken ct)
    {
        if (!HasStatsKey) return null;
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var list = (await MatchesAsync(profileId, null, null, null, ct).ConfigureAwait(false)).Take(1).ToList();
        if (list.Count == 0) return null;
        var matchJson = await _cache.GetOrAddAsync("match:" + list[0].Id, TimeSpan.FromMinutes(10),
            t => _stats.MatchAsync(list[0].Id, t), ct).ConfigureAwait(false);
        var match = StatsParser.FromMatch(matchJson, cat, profileId);
        match.StatusText = match.EndedAt is null
            ? "Latest match on record."
            : "Latest completed match · " + match.EndedAt.Value.ToLocalTime().ToString("MMM d, HH:mm");
        return match;
    }

    public async Task<LiveMatch?> MatchAsync(string matchId, CancellationToken ct)
    {
        if (!HasStatsKey || string.IsNullOrWhiteSpace(matchId)) return null;
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var json = await _cache.GetOrAddAsync("match:" + matchId, TimeSpan.FromMinutes(10),
            t => _stats.MatchAsync(matchId, t), ct).ConfigureAwait(false);
        var match = StatsParser.FromMatch(json, cat, SelfProfileId);
        match.StatusText = match.EndedAt is null
            ? "Match on record."
            : "Match · " + match.EndedAt.Value.ToLocalTime().ToString("MMM d, HH:mm");
        return match;
    }

    public async Task<LiveMatch> LookupNamesAsync(IReadOnlyList<string> names, string source, CancellationToken ct)
    {
        var cat = await CatalogAsync(ct).ConfigureAwait(false);
        var known = _store.AllPlayers()
            .Where(player => !string.IsNullOrWhiteSpace(player.Name))
            .Select(player => (player.Name, player.ProfileId))
            .ToList();
        var rows = new List<LiveRow>();
        var fuzzy = 0;
        foreach (var name in names.Take(10))
        {
            var (row, close) = await ResolveNameAsync(name, cat, known, ct).ConfigureAwait(false);
            if (close) fuzzy++;
            rows.Add(row);
        }
        var matched = rows.Count(row => !string.IsNullOrWhiteSpace(row.ProfileId));
        var status = source == "ocr"
            ? $"Scoreboard region: {rows.Count} names, {matched} matched to a profile."
            : $"Entered {rows.Count} names, {matched} matched to a profile.";
        if (fuzzy > 0) status += $" {fuzzy} used a close spelling.";
        status += " Paste names if one is wrong.";
        return StatsParser.FromNames(rows, source, status);
    }

    async Task<(LiveRow Row, bool Fuzzy)> ResolveNameAsync(string observed, GameCatalog cat, List<(string Name, string? ProfileId)> known, CancellationToken ct)
    {
        var have = ScoreboardText.TryMatch(observed, known, out var matchedName, out var matchedId, out var fuzzy);
        var query = have ? matchedName : observed;
        if (!HasStatsKey)
        {
            if (have && !string.IsNullOrWhiteSpace(matchedId))
                return (NamedUnknown(matchedName, matchedId), fuzzy);
            var ubi = await SearchAsync(query, ct).ConfigureAwait(false);
            var header = ubi.FirstOrDefault()?.Player;
            if (header is not null && ScoreboardText.TryMatch(observed, [(header.Username, header.ProfileId)], out _, out _, out var ubiFuzzy))
                return (CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden), header.ProfileId), fuzzy || ubiFuzzy);
            return (NamedUnknown(observed, null), false);
        }
        try
        {
            PlayerHeader? header = null;
            if (have && !string.IsNullOrWhiteSpace(matchedId))
            {
                header = StatsParser.Player(JsonRead.ParseObj(await CachedProfile(matchedId, ct).ConfigureAwait(false)), cat);
            }
            else
            {
                try
                {
                    var json = await _cache.GetOrAddAsync("byname:" + query.ToLowerInvariant(), TimeSpan.FromMinutes(10),
                        t => _stats.ProfileByNameAsync("pc", query, t), ct).ConfigureAwait(false);
                    header = StatsParser.Player(JsonRead.ParseObj(json), cat);
                }
                catch (ApiException)
                {
                    var hits = await SearchAsync(observed, ct).ConfigureAwait(false);
                    var pool = hits.Select(hit => (hit.Player.Username, (string?)hit.Player.ProfileId)).ToList();
                    if (ScoreboardText.TryMatch(observed, pool, out _, out var hitId, out var hitFuzzy) && !string.IsNullOrWhiteSpace(hitId))
                    {
                        header = hits.First(hit => string.Equals(hit.Player.ProfileId, hitId, StringComparison.OrdinalIgnoreCase)).Player;
                        fuzzy = true;
                    }
                }
            }
            if (header is null)
                return (have && !string.IsNullOrWhiteSpace(matchedId) ? NamedUnknown(matchedName, matchedId) : NamedUnknown(observed, null), fuzzy);
            var ops = await OperatorsAsync(header.ProfileId, cat.CurrentSeason, "ranked", null, ct).ConfigureAwait(false);
            return (CopySelf(StatsParser.RowFromProfile(header, header.Username, header.Hidden, ops), header.ProfileId), fuzzy);
        }
        catch (ApiException)
        {
            if (have && !string.IsNullOrWhiteSpace(matchedId)) return (NamedUnknown(matchedName, matchedId), fuzzy);
            return (NamedUnknown(observed, null), false);
        }
    }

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
        RequireKey();
        _cache.Clear();
        _stats.Invalidate();
        return _stats.UpdateAsync(profileId, ct);
    }

    public IReadOnlyList<ProgressPoint> LocalHistory(string profileId) => _store.History(profileId);

    async Task<string> CachedProfile(string profileId, CancellationToken ct)
    {
        RequireKey();
        return await _cache.GetOrAddAsync("profile:" + profileId, TimeSpan.FromMinutes(10),
            t => _stats.ProfileAsync(profileId, t), ct).ConfigureAwait(false);
    }

    async Task<RateLine> SummarySafe(string id, string? playlist, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct)
    {
        var key = $"sum:{id}:{playlist}:{start:yyyyMMddHH}:{end:yyyyMMddHH}";
        var json = await _cache.GetOrAddAsync(key, TimeSpan.FromMinutes(10),
            t => _stats.SummaryAsync(id, Empty(playlist), start, end, t), ct).ConfigureAwait(false);
        return StatsParser.Summary(json);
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

    static List<PlayerHeader> ReadPlatforms(JsonObject root, GameCatalog cat)
    {
        var list = new List<PlayerHeader>();
        foreach (var item in JsonRead.Arr(root, "platform_profiles") ?? [])
            if (item is JsonObject o) list.Add(StatsParser.Player(o, cat));
        return list;
    }

    static List<string> ReadAliases(JsonObject root)
    {
        var list = new List<string>();
        foreach (var item in JsonRead.Arr(root, "username_history") ?? [])
        {
            if (item is JsonObject o && JsonRead.Str(o, "username") is { } name) list.Add(name);
            else if (item is JsonValue v && v.TryGetValue<string>(out var s)) list.Add(s);
        }
        return list;
    }

    static (DateTimeOffset Start, DateTimeOffset End)? PreviousWindow(GameCatalog cat, string? season)
    {
        if (season is null || cat.Seasons.Count < 2) return null;
        var idx = cat.Seasons.FindIndex(s => s.Slug == season);
        if (idx <= 0) return null;
        var prev = cat.Seasons[idx - 1].Slug;
        return cat.SeasonWindows.TryGetValue(prev, out var w) ? w : null;
    }

    async Task<UbiSession?> EnsureSessionAsync(CancellationToken ct)
    {
        if (_session.IsFresh) return _session;
        if (string.IsNullOrEmpty(_session.RememberTicket)) return _session.Ticket is null ? null : _session;
        try
        {
            var refreshed = await _ubi.RememberAsync(_session.RememberTicket, ct).ConfigureAwait(false);
            refreshed.Email = _session.Email;
            Adopt(refreshed);
            return _session;
        }
        catch (ApiException)
        {
            return null;
        }
    }

    void Adopt(UbiSession session)
    {
        _session = session;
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
        if (!string.IsNullOrEmpty(session.ProfileId) && _store.Get("self") is null)
            _store.Set("self", session.ProfileId);
        AccountChanged?.Invoke();
    }

    void RequireKey()
    {
        if (!HasStatsKey)
            throw new ApiException("Paste a stats.cc API key with the gear next to Account. A Ubisoft password is not required.", 401, "missing_key");
    }

    static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
