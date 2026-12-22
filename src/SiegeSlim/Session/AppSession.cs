using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

public sealed class AppSession : IDisposable
{
    public static AppSession? Current { get; private set; }
    public ShellModel Shell { get; } = new();
    public SettingsModel Settings { get; } = new();
    public ISiegeData Data { get; }
    public OverlayWindow Overlay { get; }
    public MainWindow? Main { get; set; }
    readonly LocalStore _store;
    readonly PlayerNotesStore _notes = new(PlayerNotesStore.DefaultPath());
    readonly ISecretStore _secrets;
    readonly AppUpdates _updates;
    readonly HotkeyService _hotkeys = new();
    readonly ProcessWatch _watch = new();
    readonly MatchScanController _scan = new();
    readonly MatchTabWatch _tabs;
    readonly IScoreboardOcr _ocr;
    readonly DiscordLink _discord = new();
    readonly CancellationTokenSource _life = new();
    Timer? _rollback;
    Timer? _presence;
    Timer? _updateTimer;
    bool _overlayHeld;
    int _historyOffered;
    Window? _settings;
    int _rollbackBusy;
    int _namePass;

    AppSession(ISiegeData data, LocalStore store, ISecretStore secrets)
    {
        Data = data;
        _store = store;
        _secrets = secrets;
        _updates = new AppUpdates(data, secrets, () => _life.Token);
        _updates.Changed += PublishUpdate;
        _ocr = OcrFactory.Create();
        _tabs = new MatchTabWatch(_scan);
        _tabs.ScanRequested += () => Ui(() => _ = DelayedScanAsync());
        _tabs.Changed += () => Ui(PublishScan);
        Overlay = new OverlayWindow { DataContext = Shell.Live };
        Wire();
        LoadSettings();
        if (!Data.CanLoadRemote)
        {
            var sample = PreviewData.Shell();
            CopySample(sample);
            Shell.Home.Status = "Local matches stay on this PC. Sign in to Ubisoft Connect or add an Arenyze key to load live ranks.";
        }
        PublishAccountLabel();
        PublishSourceNotice();
        Data.AccountChanged += () => Ui(PublishSourceNotice);
        RefreshDetected();
        if (string.IsNullOrWhiteSpace(Data.AccountName))
        {
            Shell.Setup.Open = true;
            Shell.Setup.Status = "Pick the Siege profile on this PC, or type your Ubisoft username.";
            Shell.Setup.Refresh();
        }
        ApplyRuntime();
        _updateTimer = new Timer(_ => _ = _updates.QuietCheckAsync(), null, TimeSpan.FromHours(4), TimeSpan.FromHours(4));
        _ = _updates.ResumeOrCheckAsync();
        _ = LoadLiveAsync();
        if (Data.SelfProfileId is not null) _ = ShowHomeAsync();
    }

    public static AppSession Create()
    {
        var store = new LocalStore(LocalStore.DefaultDbPath());
        var secrets = new DpapiSecretStore(ImageCache.LocalDir());
        var cache = StatsCache.CacheDirectory();
        var data = new SiegeData(
            new StatsCcClient(() => secrets.Load().StatsCcApiKey, cacheDirectory: cache),
            new UbiClient(cacheDirectory: Path.Combine(cache, "ubi")),
            store,
            secrets,
            new ArenyzeClient(() => secrets.Load().ArenyzeApiKey, cacheDirectory: Path.Combine(cache, "arenyze")));
        var session = new AppSession(data, store, secrets);
        Current = session;
        return session;
    }

    void Wire()
    {
        Shell.ShowHomeCommand = new RelayCommand(_ => _ = ShowHomeAsync());
        Shell.ShowBoardsCommand = new RelayCommand(_ => _ = ShowBoardsAsync());
        Shell.ShowProfileCommand = new RelayCommand(_ => _ = OpenPlayerAsync(Data.SelfProfileId));
        Shell.ShowLiveCommand = new RelayCommand(_ => _ = ShowLiveAsync());
        Shell.ShowRollbacksCommand = new RelayCommand(_ => ShowRollbacks());
        Shell.ShowSettingsCommand = new RelayCommand(_ => OpenSettings("Account"));
        Settings.Appearance = Shell.Appearance;
        Shell.Appearance.Changed = () => ApplyLook(true);
        Shell.ToggleAppearanceCommand = new RelayCommand(_ =>
        {
            Shell.AppearanceOpen = !Shell.AppearanceOpen;
            if (Shell.AppearanceOpen) Shell.Setup.Open = false;
            Shell.Refresh();
        });
        Shell.Setup.ToggleCommand = new RelayCommand(_ => ToggleAccount());
        Shell.Setup.CloseCommand = new RelayCommand(_ => { Shell.Setup.Open = false; Shell.Setup.Refresh(); });
        Shell.Setup.PickCommand = new RelayCommand(p => ChooseLocal(p as string));
        Shell.Setup.UseUsernameCommand = new RelayCommand(_ => _ = UseUsernameAsync());
        Shell.Setup.SignInCommand = new RelayCommand(_ =>
        {
            Settings.Email = Shell.Setup.Email;
            Settings.Password = Shell.Setup.Password;
            _ = SignInAsync();
        });
        Shell.Setup.TwoFactorCommand = new RelayCommand(_ =>
        {
            Settings.TwoFactor = Shell.Setup.TwoFactor;
            _ = TwoFactorAsync();
        });
        Shell.Setup.SignOutCommand = new RelayCommand(_ => _ = SignOutAsync());
        Shell.Setup.BackLoginCommand = new RelayCommand(_ => BackToLogin());
        Shell.OpenLoginCommand = new RelayCommand(_ => OpenLogin());
        Shell.Setup.OpenUbisoftCommand = new RelayCommand(_ => OpenUbisoftAccount());
        Settings.OpenUbisoftCommand = new RelayCommand(_ => OpenUbisoftAccount());
        Shell.SearchCommand = new RelayCommand(p => _ = SearchAsync(p as string));
        Shell.OpenPlayerCommand = new RelayCommand(p => _ = OpenPlayerAsync(p as string));
        Shell.OpenLivePlayerCommand = new RelayCommand(p => _ = OpenLivePlayerAsync(p as LivePlayer));
        Shell.Profile.OpenLinkCommand = new RelayCommand(_ => OpenHttps(Shell.Profile.ReputationUrl));
        Shell.Profile.OpenStatsCommand = new RelayCommand(_ => OpenStats(StatsCcLinks.Profile(Shell.Profile.Name, Shell.Profile.ProfileId)));
        Shell.Profile.OpenMatchLinkCommand = new RelayCommand(p => OpenStats(p as string));
        Shell.Profile.ExpandMatchAsync = ExpandMatchAsync;
        Shell.Profile.GraphChanged = SaveGraph;
        Shell.OpenStatsCommand = new RelayCommand(p => OpenStats(p as string));
        Shell.Live.PasteCommand = new RelayCommand(_ => _ = PasteAsync());
        Shell.Live.ScanCommand = new RelayCommand(_ => _ = ScanAsync());
        Shell.Live.ArmTabCommand = new RelayCommand(_ =>
        {
            _scan.ArmNextTab();
            PublishScan();
        });
        Shell.Live.ToggleAutoScanCommand = new RelayCommand(_ =>
        {
            _scan.SetAutoScan(!_scan.AutoScan);
            Settings.AutoScanOnMatch = _scan.AutoScan;
            Data.Preferences.AutoScanOnMatch = _scan.AutoScan;
            Data.SavePreferences();
            PublishScan();
        });
        Shell.Live.SetStatsModeCommand = new RelayCommand(p =>
        {
            Shell.Live.StatsMode = LiveStatsMode.Normalize(p as string);
            Data.Preferences.LiveStatsMode = Shell.Live.StatsMode;
            Data.SavePreferences();
            Shell.Live.Refresh();
        });
        Shell.RemoveReactionCommand = new RelayCommand(p => RemoveReaction(p as ReactionChip));
        Shell.Profile.RemoveReactionCommand = Shell.RemoveReactionCommand;
        foreach (var player in _store.AllPlayers())
            _notes.RecordMatch(player.ProfileId, player.Name);
        Shell.Profile.SetPlatformCommand = new RelayCommand(p => SelectPlatform(p as string));
        Shell.SearchPlatformCommand = new RelayCommand(p =>
        {
            Shell.SearchPlatform = GamePlatforms.Normalize(p as string);
            if (Shell.SearchPlatform is not ("pc" or "xbl" or "psn" or "all")) Shell.SearchPlatform = "all";
            Shell.Refresh();
        });
        Settings.Edited = SaveSettings;
        Settings.SignInCommand = new RelayCommand(_ => _ = SignInAsync());
        Settings.TwoFactorCommand = new RelayCommand(_ => _ = TwoFactorAsync());
        Settings.SignOutCommand = new RelayCommand(_ => _ = SignOutAsync());
        Settings.BackLoginCommand = new RelayCommand(_ => BackToLogin());
        Settings.SaveAccountCommand = new RelayCommand(_ => SaveKey());
        Settings.SaveArenyzeCommand = new RelayCommand(_ => SaveArenyze());
        Settings.OpenArenyzeCommand = new RelayCommand(_ => OpenArenyze());
        Settings.DetectProfilesCommand = new RelayCommand(_ => ReloadProfiles());
        Settings.ViewIniCommand = new RelayCommand(_ => ViewIni());
        Settings.CopyIniCommand = new RelayCommand(_ => CopyIni());
        Settings.AddProfileCommand = new RelayCommand(_ => AddProfile());
        Settings.RemoveProfileCommand = new RelayCommand(_ => RemoveProfile(false));
        Settings.DeleteProfileCommand = new RelayCommand(_ => RemoveProfile(true));
        Settings.CheckUpdateCommand = new RelayCommand(_ => _ = CheckUpdateAsync());
        Settings.ApplyUpdateCommand = new RelayCommand(_ => _ = _updates.ApplyAsync());
        Shell.ApplyUpdateCommand = Settings.ApplyUpdateCommand;
        Shell.DismissUpdateCommand = new RelayCommand(_ => _updates.Dismiss());
        Settings.ImportHistoryCommand = new RelayCommand(_ => _ = ImportFromSettingsAsync());
        Settings.BrowseHistoryCommand = new RelayCommand(_ => _ = BrowseHistoryAsync());
        Settings.ZipLogsCommand = new RelayCommand(_ => ZipLogs());
        Settings.RecordMainCommand = new RelayCommand(_ => Settings.Section = "record-main");
        Settings.RecordScoreCommand = new RelayCommand(_ => Settings.Section = "record-score");
        _hotkeys.MainPressed += () => Ui(() => ToggleMain());
        _hotkeys.ScoreboardPressed += () => Ui(() => ToggleOverlay());
        _hotkeys.ScoreboardHeld += down => Ui(() => HoldOverlay(down));
        _watch.Changed += running => Ui(() => { if (running && Data.Preferences.OpenOverlayOnGameLaunch) ShowOverlay(); });
    }

    void CopySample(ShellModel sample)
    {
        Shell.Home.Season = sample.Home.Season;
        Shell.Home.Playlist = sample.Home.Playlist;
        Shell.Home.Map = sample.Home.Map;
        Shell.Home.MatchesPlayed = sample.Home.MatchesPlayed;
        Shell.Home.MatchesCompare = sample.Home.MatchesCompare;
        Shell.Home.MatchesUp = sample.Home.MatchesUp;
        Shell.Home.WinRate = sample.Home.WinRate;
        Shell.Home.WinCompare = sample.Home.WinCompare;
        Shell.Home.WinUp = sample.Home.WinUp;
        Shell.Home.Kd = sample.Home.Kd;
        Shell.Home.KdCompare = sample.Home.KdCompare;
        Shell.Home.KdUp = sample.Home.KdUp;
        Shell.Home.Damage = sample.Home.Damage;
        Shell.Home.DamageCompare = sample.Home.DamageCompare;
        Shell.Home.MatchesTrend = sample.Home.MatchesTrend;
        Shell.Home.KdTrend = sample.Home.KdTrend;
        Shell.Home.Operators = sample.Home.Operators;
        Shell.Home.Maps = sample.Home.Maps;
        Shell.Boards.Board = sample.Boards.Board;
        Shell.Boards.Stat = sample.Boards.Stat;
        Shell.Boards.Platform = sample.Boards.Platform;
        Shell.Boards.PageLabel = sample.Boards.PageLabel;
        Shell.Boards.Bars = sample.Boards.Bars;
        Shell.Boards.Rows = sample.Boards.Rows;
        Shell.Profile.Name = sample.Profile.Name;
        Shell.Profile.Level = sample.Profile.Level;
        Shell.Profile.LastPlayed = sample.Profile.LastPlayed;
        Shell.Profile.Platform = sample.Profile.Platform;
        Shell.Profile.RankName = sample.Profile.RankName;
        Shell.Profile.RankColor = sample.Profile.RankColor;
        Shell.Profile.Rp = sample.Profile.Rp;
        Shell.Profile.Kd = sample.Profile.Kd;
        Shell.Profile.WinRate = sample.Profile.WinRate;
        Shell.Profile.Headshot = sample.Profile.Headshot;
        Shell.Profile.TopOps = sample.Profile.TopOps;
        Shell.Profile.BanText = sample.Profile.BanText;
        Shell.Profile.BanColor = sample.Profile.BanColor;
        Shell.Profile.ReputationUrl = sample.Profile.ReputationUrl;
        Shell.Profile.Url = sample.Profile.Url;
        Shell.Profile.TopOperators = sample.Profile.TopOperators;
        Shell.Profile.Modes = sample.Profile.Modes;
        Shell.Profile.Sessions = sample.Profile.Sessions;
        Shell.Profile.WeekMatches = sample.Profile.WeekMatches;
        Shell.Profile.WeekStreak = sample.Profile.WeekStreak;
        Shell.Profile.WeekRp = sample.Profile.WeekRp;
        Shell.Profile.WeekWr = sample.Profile.WeekWr;
        Shell.Profile.WeekKd = sample.Profile.WeekKd;
        Shell.Profile.WeekKpm = sample.Profile.WeekKpm;
        Shell.Profile.Seasons = sample.Profile.Seasons;
        Shell.Profile.Encounters = sample.Profile.Encounters;
        Shell.Profile.Operators = sample.Profile.Operators;
        Shell.Profile.Maps = sample.Profile.Maps;
        Shell.Profile.Alts = sample.Profile.Alts;
        Shell.Profile.SeasonEmpty = sample.Profile.SeasonEmpty;
        Shell.Profile.OperatorEmpty = sample.Profile.OperatorEmpty;
        Shell.Profile.MapEmpty = sample.Profile.MapEmpty;
        Shell.Profile.AltEmpty = sample.Profile.AltEmpty;
        Shell.Profile.Matches = sample.Profile.Matches;
        Shell.Profile.GraphSamples = sample.Profile.GraphSamples;
        Shell.Profile.ReloadGraph();
        Shell.Profile.PlatformKey = sample.Profile.PlatformKey;
        Shell.Profile.PlatformNote = sample.Profile.PlatformNote;
        Shell.Profile.Slices = sample.Profile.Slices;
        Shell.Live.Playlist = sample.Live.Playlist;
        Shell.Live.Map = sample.Live.Map;
        Shell.Live.Status = sample.Live.Status;
        Shell.Live.TeamA = sample.Live.TeamA;
        Shell.Live.TeamB = sample.Live.TeamB;
        Shell.Live.AvgA = sample.Live.AvgA;
        Shell.Live.AvgB = sample.Live.AvgB;
        Shell.Live.Rounds = sample.Live.Rounds;
        Shell.Live.StatsMode = sample.Live.StatsMode;
        Shell.Live.ScanStatus = sample.Live.ScanStatus;
        Shell.Live.AutoScan = sample.Live.AutoScan;
        Shell.Rollbacks.Rows = sample.Rollbacks.Rows;
        Shell.Nav = "home";
        Shell.Current = Shell.Home;
    }

    public void LoadSettings()
    {
        var p = Data.Preferences;
        Settings.Zoom = p.OverlayZoom.ToString("0.00");
        Settings.MainHotkey = p.MainHotkey;
        Settings.ScoreboardHotkey = p.ScoreboardHotkey;
        Settings.ScoreboardHold = p.ScoreboardHold;
        Settings.ScoreboardMode = p.ScoreboardHold ? "Hold" : "Toggle";
        Settings.ScoreboardEnabled = p.ScoreboardEnabled;
        Settings.ProfilesRoot = string.IsNullOrWhiteSpace(p.ProfilesRoot) ? GameProfiles.DefaultRoot() : p.ProfilesRoot;
        Settings.StartWithWindows = p.StartWithWindows;
        Settings.StartMinimized = p.StartMinimized;
        Settings.OpenOverlayOnGameLaunch = p.OpenOverlayOnGameLaunch;
        Settings.StreamerMode = p.StreamerMode;
        Settings.RollbackAlerts = p.RollbackAlerts;
        Settings.OpponentBanAlerts = p.OpponentBanAlerts;
        Settings.AutoShowOnMatch = p.AutoShowOnMatch;
        Settings.SwapToLiveOnMatch = p.SwapToLiveOnMatch;
        Settings.UppercaseNames = p.UppercaseNames;
        Settings.DiscordEnabled = p.DiscordEnabled;
        Settings.DiscordApplicationId = p.DiscordApplicationId;
        Settings.DiscordShowQueue = p.DiscordShowQueue;
        Settings.DiscordShowRank = p.DiscordShowRank;
        Settings.DiscordShowScore = p.DiscordShowScore;
        Settings.DiscordShowMap = p.DiscordShowMap;
        Settings.UpdateRepository = p.UpdateRepository;
        Settings.UpdateFeedUrl = p.UpdateFeedUrl;
        Settings.BetaChannel = string.Equals(p.UpdateChannel, "beta", StringComparison.OrdinalIgnoreCase);
        Settings.Version = AppUpdates.AssemblyVersion;
        Shell.Appearance.Load(p.Skin, p.SkinHue, p.SkinGlow);
        Settings.AutoScanOnMatch = p.AutoScanOnMatch;
        Settings.ReduceMotion = p.ReduceMotion;
        SiegeSlim.Controls.MotionBehaviors.ReduceMotion = p.ReduceMotion;
        Shell.Live.StatsMode = LiveStatsMode.Normalize(p.LiveStatsMode);
        Shell.Profile.GraphMetric = p.GraphMetric;
        Shell.Profile.GraphRange = p.GraphRange;
        Shell.Profile.GraphSeason = p.GraphSeason;
        ApplyLook(false);
        Settings.UpdateTokenHint = _secrets.Load().UpdateToken is { Length: > 0 }
            ? "A token is saved for this Windows user."
            : "Optional. A public repository does not need a token. A private one needs read access to releases. It stays on this PC.";
        Settings.HistoryFolder = string.IsNullOrWhiteSpace(p.HistoryImportFolder)
            ? StatsCcHistory.BackupFolder()
            : p.HistoryImportFolder;
        if (p.HistoryImported)
            Settings.HistoryStatus = "History was imported. Running it again skips matches already stored.";
        Settings.Email = p.StreamerMode ? "" : _store.Get("email-display") ?? "";
        Settings.AccountStatus = Data.UbisoftName is null
            ? "Not signed in. Ubisoft Direct is the primary source for ranks and Live Match."
            : "Signed in as " + Data.UbisoftName + ". Ubisoft Direct is the primary stats source.";
        Shell.Setup.PresenceStatus = Settings.AccountStatus;
        Settings.ApiKey = "";
        Settings.ArenyzeKey = "";
        Settings.StatsCcFallback = Data.StatsCcFallback;
    }

    void SaveSettings()
    {
        var p = Data.Preferences;
        if (double.TryParse(Settings.Zoom, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zoom))
            p.OverlayZoom = Math.Clamp(zoom, 0.8, 1.6);
        p.MainHotkey = Settings.MainHotkey;
        p.ScoreboardHotkey = Settings.ScoreboardHotkey;
        p.ScoreboardHold = Settings.ScoreboardHold;
        p.ScoreboardEnabled = Settings.ScoreboardEnabled;
        p.ProfilesRoot = Settings.ProfilesRoot;
        p.StartWithWindows = Settings.StartWithWindows;
        p.StartMinimized = Settings.StartMinimized;
        p.OpenOverlayOnGameLaunch = Settings.OpenOverlayOnGameLaunch;
        p.StreamerMode = Settings.StreamerMode;
        p.Skin = Shell.Appearance.Skin;
        p.SkinHue = Shell.Appearance.Hue;
        p.SkinGlow = Shell.Appearance.Glow;
        p.AutoScanOnMatch = Settings.AutoScanOnMatch;
        p.ReduceMotion = Settings.ReduceMotion;
        SiegeSlim.Controls.MotionBehaviors.ReduceMotion = Settings.ReduceMotion;
        p.LiveStatsMode = LiveStatsMode.Normalize(Shell.Live.StatsMode);
        p.GraphMetric = Shell.Profile.GraphMetric;
        p.GraphRange = Shell.Profile.GraphRange;
        p.GraphSeason = Shell.Profile.GraphSeason;
        p.RollbackAlerts = Settings.RollbackAlerts;
        p.OpponentBanAlerts = Settings.OpponentBanAlerts;
        p.StatsCcFallback = Settings.StatsCcFallback;
        p.AutoShowOnMatch = Settings.AutoShowOnMatch;
        p.SwapToLiveOnMatch = Settings.SwapToLiveOnMatch;
        p.UppercaseNames = Settings.UppercaseNames;
        p.DiscordEnabled = Settings.DiscordEnabled;
        p.DiscordApplicationId = Settings.DiscordApplicationId.Trim();
        p.DiscordShowQueue = Settings.DiscordShowQueue;
        p.DiscordShowRank = Settings.DiscordShowRank;
        p.DiscordShowScore = Settings.DiscordShowScore;
        p.DiscordShowMap = Settings.DiscordShowMap;
        p.UpdateRepository = Settings.UpdateRepository.Trim();
        p.UpdateFeedUrl = Settings.UpdateFeedUrl.Trim();
        p.UpdateChannel = Settings.BetaChannel ? "beta" : "stable";
        if (!string.IsNullOrWhiteSpace(Settings.UpdateToken))
        {
            var blob = _secrets.Load();
            blob.UpdateToken = Settings.UpdateToken.Trim();
            _secrets.Save(blob);
            Settings.UpdateToken = "";
            Settings.UpdateTokenHint = "A token is saved for this Windows user.";
        }
        p.HistoryImportFolder = Settings.HistoryFolder.Trim();
        Data.SavePreferences();
        ApplyRuntime();
    }

    void ApplyRuntime()
    {
        var p = Data.Preferences;
        _hotkeys.Apply(p);
        _watch.Apply(p.OpenOverlayOnGameLaunch);
        StartupRegistration.Apply(p.StartWithWindows);
        Overlay.Opacity = Math.Clamp(Data.OverlayOpacity, 0.55, 1);
        var minutes = 15;
        _rollback?.Dispose();
        if (p.RollbackAlerts || p.OpponentBanAlerts)
        {
            _rollback = new Timer(_ => _ = RollbackPollAsync(), null, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(minutes));
        }
        var wantPresence = p.DiscordEnabled || p.AutoShowOnMatch || p.SwapToLiveOnMatch || p.AutoScanOnMatch;
        _scan.SetAutoScan(p.AutoScanOnMatch);
        PublishScan();
        _presence?.Dispose();
        _presence = wantPresence ? new Timer(_ => _ = PresenceAsync(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(75)) : null;
    }

    async Task ShowHomeAsync()
    {
        Shell.Nav = "home";
        Shell.Current = Shell.Home;
        Shell.Home.Loading = true;
        Shell.Home.Refresh();
        Shell.Refresh();
        if (Data.SelfProfileId is null)
        {
            Shell.Home.Status = "Search for your account and open it once so SiegeMaster knows which profile is yours.";
            Shell.Home.Loading = false;
            Shell.Home.Refresh();
            return;
        }
        try
        {
            var dash = await Data.HomeAsync(Data.SelfProfileId, null, null, null, _life.Token);
            UiMap.ApplyHome(Shell.Home, dash, dash.PreviousSeason);
            UiMap.ApplyMatches(Shell.Home, dash.Matches);
            Shell.Home.Status = "";
            Shell.Home.Notice = Data.StatsNotice ?? "";
        }
        catch (Exception ex) { Note(ex, text => Shell.Home.Notice = text, text => Shell.Home.Status = text); }
        Shell.Home.Loading = false;
        Shell.Home.Refresh();
    }

    async Task ShowBoardsAsync()
    {
        Shell.Nav = "boards";
        Shell.Current = Shell.Boards;
        Shell.Boards.Loading = true;
        Shell.Boards.Refresh();
        Shell.Refresh();
        if (!Data.HasArenyzeKey && !(Data.StatsCcFallback && Data.HasStatsKey))
        {
            Shell.Boards.Notice = "Leaderboards need a free Arenyze API key in Settings. Ubisoft does not publish a global board.";
            Shell.Boards.Loading = false;
            Shell.Boards.Refresh();
            return;
        }
        try
        {
            var cat = await Data.CatalogAsync(_life.Token);
            var board = cat.Boards.FirstOrDefault();
            if (board is null) return;
            var page = await Data.LeaderboardAsync(board.Id, board.Stats.FirstOrDefault()?.Slug ?? "rp", "pc", 1, _life.Token);
            var dist = await Data.DistributionAsync(cat.CurrentSeason, "pc", board.Playlist, _life.Token);
            UiMap.ApplyBoard(Shell.Boards, page, dist);
            Shell.Boards.Loading = false;
            Shell.Boards.Refresh();
        }
        catch (Exception ex)
        {
            Shell.Boards.Loading = false;
            AppLog.Write(ex.Message);
            Note(ex, text => Shell.Boards.Notice = text, _ => { });
        }
    }

    async Task ShowLiveAsync()
    {
        Shell.Nav = "live";
        Shell.Current = Shell.Live;
        Shell.Refresh();
        await LoadLiveAsync();
    }

    async Task LoadLiveAsync()
    {
        if (Data.SelfProfileId is null) return;
        Shell.Live.Loading = true;
        Shell.Live.Refresh();
        try
        {
            var match = await Data.LatestMatchAsync(Data.SelfProfileId, _life.Token);
            if (match is null)
            {
                Shell.Live.Loading = false;
                Shell.Live.Refresh();
                return;
            }
            match.Source = "api";
            UiMap.ApplyLive(Shell.Live, match);
            StampLive();
            if (!string.IsNullOrEmpty(match.MatchId))
                _store.SaveRoster(Data.SelfProfileId, UiMap.RosterFrom(match, match.MatchId, ""));
            Shell.Live.Refresh();
        }
        catch (Exception ex)
        {
            AppLog.Write(ex.Message);
            Note(ex, text => Shell.Live.Status = text, _ => { });
        }
        Shell.Live.Loading = false;
        Shell.Live.Refresh();
    }

    async Task OpenLivePlayerAsync(LivePlayer? player)
    {
        if (player is null || !PlayerLinks.IsKnown(player.Name)) return;
        var id = LiveProfileTarget.ProfileId(player.ProfileId, Data.SelfProfileId);
        if (string.IsNullOrWhiteSpace(id))
        {
            try
            {
                var hits = await Data.SearchAsync(player.Name, _life.Token);
                id = hits.Select(hit => hit.Player).FirstOrDefault(hit =>
                    hit.Username.Equals(player.Name, StringComparison.OrdinalIgnoreCase))?.ProfileId
                    ?? hits.FirstOrDefault()?.Player.ProfileId;
            }
            catch (Exception ex)
            {
                Shell.Profile.Notice = ex.Message;
            }
        }
        if (string.IsNullOrWhiteSpace(id))
        {
            Shell.Nav = "profile";
            Shell.Current = Shell.Profile;
            Shell.Profile.Name = player.Name;
            Shell.Profile.ProfileId = "";
            Shell.Profile.Notice = "No profile id is known for " + player.Name + " yet.";
            Shell.Refresh();
            Shell.Profile.Refresh();
            return;
        }
        await OpenPlayerAsync(id, player.Name);
    }

    async Task OpenPlayerAsync(string? id, string? expectedName = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        Shell.SearchHits = [];
        Shell.Nav = "profile";
        Shell.Current = Shell.Profile;
        Shell.Profile.Tab = "Home";
        Shell.Profile.ProfileId = id;
        if (!string.IsNullOrWhiteSpace(expectedName)) Shell.Profile.Name = expectedName;
        UiMap.ApplyMet(Shell.Profile, LocalEncounters.FromRosters(id, _store.Rosters(id)));
        Shell.Profile.Loading = true;
        Shell.Profile.Refresh();
        Shell.Refresh();
        if (!Data.CanLoadRemote)
        {
            Shell.Profile.Loading = false;
            Shell.Profile.BanText = DataSources.Prompt;
            Shell.Profile.SeasonEmpty = Shell.Profile.OperatorEmpty = Shell.Profile.MapEmpty = Shell.Profile.AltEmpty = DataSources.Prompt;
            Shell.Profile.Refresh();
            return;
        }
        try
        {
            var page = await Data.ProfileAsync(id, _life.Token);
            if (!string.IsNullOrWhiteSpace(page.Header.ProfileId)
                && !page.Header.ProfileId.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                Shell.Profile.Notice = "Ubisoft returned a different profile than the player you clicked.";
                Shell.Profile.Loading = false;
                Shell.Profile.Refresh();
                return;
            }
            UiMap.ApplyProfile(Shell.Profile, page);
            StampProfile();
            UiMap.ApplyPlatforms(Shell.Profile, page);
            UiMap.ApplyAlts(Shell.Profile, page);
            UiMap.ApplySeasons(Shell.Profile, await Data.SeasonsAsync(id, _life.Token));
            UiMap.ApplyOperatorList(Shell.Profile, await Data.OperatorsAsync(id, null, null, null, _life.Token));
            UiMap.ApplyMapList(Shell.Profile, await Data.MapsAsync(id, null, null, _life.Token));
            IReadOnlyList<MatchListItem> matches = [];
            try { matches = await Data.MatchesAsync(id, null, null, null, _life.Token); }
            catch (Exception ex) { AppLog.Write("Matches: " + ex.Message); }
            var history = HistoryMatch.FromItems(matches, page.Header.Username, id);
            if (history.Count == 0)
                history = HistoryMatch.FromRosters(_store.Rosters(id), page.Header.Username, id);
            Shell.Profile.Matches = history;
            Shell.Profile.GraphSamples = ProfileGraph.From(page.SessionRank, matches, page.Header.Flex?.Name);
            Shell.Profile.ReloadGraph();
            Shell.Profile.SeasonEmpty = "No season records on this profile.";
            Shell.Profile.OperatorEmpty = "No operator stats on this profile.";
            Shell.Profile.MapEmpty = "No map stats on this profile.";
            Shell.Profile.AltEmpty = "No other platforms or previous names on this profile.";
            if (Data.SelfProfileId is null) Data.SetSelf(id);
        }
        catch (Exception ex) { Note(ex, text => Shell.Profile.Notice = text, text => Shell.Profile.BanText = text); }
        Shell.Profile.Loading = false;
        Shell.Profile.Refresh();
    }

    void ShowRollbacks()
    {
        Shell.Nav = "rollbacks";
        Shell.Current = Shell.Rollbacks;
        var id = Data.SelfProfileId;
        if (id is not null)
        {
            Shell.Rollbacks.Rows = _store.Rollbacks(id).Select(row => new RollbackRow
            {
                When = row.At.ToLocalTime().ToString("MMM d HH:mm"),
                Certainty = row.Finding.Certainty.ToString(),
                CertaintyColor = row.Finding.Certainty switch
                {
                    AttributionCertainty.Confirmed => "#3dcc7a",
                    AttributionCertainty.Likely => "#e0c48a",
                    _ => "#9a9aa3",
                },
                Headline = row.Finding.Headline,
                Detail = row.Finding.Detail,
                ProfileId = row.Finding.PlayerId,
            }).ToList();
        }
        Shell.Refresh();
    }

    async Task SearchAsync(string? text)
    {
        try
        {
            var hits = await Data.SearchAsync(text ?? "", _life.Token);
            var platform = Shell.SearchPlatform;
            if (platform is not "all")
                hits = hits.Where(h => GamePlatforms.Normalize(h.Player.Platform) == platform).ToList();
            Shell.SearchHits = hits.Take(8).Select(h => new SearchRow
            {
                Name = h.Player.Username,
                ProfileId = h.Player.ProfileId,
                Url = AvatarUrls.ForProfile(h.Player.UserId) ?? AvatarUrls.ForProfile(h.Player.ProfileId) ?? "",
                Detail = h.Player.PlatformLabel + "  " + (h.Player.Flex?.Name ?? ""),
                StatsUrl = StatsCcLinks.Profile(h.Player.Username, h.Player.ProfileId),
            }).ToList();
        }
        catch (Exception ex)
        {
            Shell.SearchHits = [];
            Shell.Home.Status = ex.Message;
        }
        Shell.Refresh();
    }

    async Task PasteAsync()
    {
        var names = ScoreboardText.ParsePasted(Shell.Live.PasteText);
        if (names.Count == 0)
        {
            Shell.Live.Status = "Paste up to ten names, one per line.";
            Shell.Live.Refresh();
            return;
        }
        await FillNames(names, "manual");
    }

    async Task ScanAsync()
    {
        if (!OperatingSystem.IsWindows() || !_ocr.Available)
        {
            Shell.Live.Status = "Desktop capture and Windows OCR run in the Windows build. Paste names in the box until then.";
            Shell.Live.Refresh();
            return;
        }
        byte[]? png;
        try { png = DesktopCapture.CaptureScoreboardPng(); }
        catch (Exception ex)
        {
            AppLog.Write("Capture: " + ex.Message);
            png = null;
        }
        if (png is null)
        {
            Shell.Live.Status = "Could not capture the desktop. Paste the names instead.";
            Shell.Live.Refresh();
            return;
        }
        string text;
        try { text = await _ocr.ReadAsync(png, _life.Token); }
        catch (Exception ex)
        {
            AppLog.Write("OCR: " + ex.Message);
            Shell.Live.Status = "Windows OCR could not read that capture. Paste the names instead.";
            Shell.Live.Refresh();
            return;
        }
        var names = ScoreboardText.ExtractNames(text);
        if (names.Count == 0)
        {
            Shell.Live.Status = "OCR did not find player names in the scoreboard region. Paste them instead. The capture reads the desktop, not the game.";
            Shell.Live.Refresh();
            return;
        }
        await FillNames(names, "ocr");
        _scan.MarkScanned();
        PublishScan();
    }

    async Task DelayedScanAsync()
    {
        try { await Task.Delay(250, _life.Token); }
        catch (OperationCanceledException) { return; }
        await ScanAsync();
    }

    void PublishScan()
    {
        Shell.Live.AutoScan = _scan.AutoScan;
        Shell.Live.ScanStatus = _scan.Status;
        Shell.Live.Refresh();
    }

    async Task ExpandMatchAsync(HistoryMatch match)
    {
        if (!match.Expanded || match.TeamA.Count > 0 || match.Id.Length == 0) return;
        try
        {
            var detail = await Data.MatchAsync(match.Id, _life.Token);
            if (detail is null) return;
            match.Apply(detail);
            Shell.Profile.Matches = Shell.Profile.Matches.ToList();
            Shell.Profile.Refresh();
        }
        catch (Exception ex) { AppLog.Write("Match: " + ex.Message); }
    }

    void SaveGraph()
    {
        Data.Preferences.GraphMetric = Shell.Profile.GraphMetric;
        Data.Preferences.GraphRange = Shell.Profile.GraphRange;
        Data.Preferences.GraphSeason = Shell.Profile.GraphSeason;
        Data.SavePreferences();
    }

    void SelectPlatform(string? raw)
    {
        var key = GamePlatforms.Normalize(raw);
        if (key is not ("pc" or "xbl" or "psn")) key = "pc";
        var slice = Shell.Profile.Slices.FirstOrDefault(s => s.Key == key);
        if (!Data.CanLoadRemote || slice is null || !slice.Linked || string.IsNullOrWhiteSpace(slice.ProfileId) || slice.ProfileId == Shell.Profile.ProfileId)
        {
            Shell.Profile.ShowPlatform(key);
            return;
        }
        _ = OpenPlayerAsync(slice.ProfileId);
    }

    async Task FillNames(IReadOnlyList<string> names, string source)
    {
        Shell.Live.Loading = true;
        Shell.Live.Refresh();
        try
        {
            var match = await Data.LookupNamesAsync(names, source, _life.Token);
            UiMap.ApplyLive(Shell.Live, match);
            StampLive();
            var self = Data.SelfProfileId ?? "local";
            _store.SaveRoster(self, UiMap.RosterFrom(match, source + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), ""));
        }
        catch (Exception ex) { Shell.Live.Status = ex.Message; }
        Shell.Live.Loading = false;
        Shell.Live.Refresh();
    }

    public async Task OfferHistoryImport()
    {
        if (Interlocked.Exchange(ref _historyOffered, 1) == 1 || Main is null) return;
        var prefs = Data.Preferences;
        if (prefs.HistoryImported || prefs.HistoryImportDismissed) return;
        var folder = StatsCcHistory.FolderWithFiles(string.IsNullOrWhiteSpace(prefs.HistoryImportFolder) ? null : prefs.HistoryImportFolder);
        if (folder is null) return;
        var count = StatsCcHistory.CountFiles(folder);
        if (count == 0) return;
        try
        {
            HistoryImportWindow? prompt = null;
            prompt = new HistoryImportWindow(ImportHistoryAsync, () => PickFolderAsync(prompt));
            prompt.Prepare(folder, count);
            await prompt.ShowDialog(Main);
            if (!Data.Preferences.HistoryImported)
            {
                Data.Preferences.HistoryImportDismissed = true;
                Data.SavePreferences();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("History prompt: " + ex.Message);
        }
    }

    async Task ImportFromSettingsAsync()
    {
        var folder = Settings.HistoryFolder.Trim();
        Data.Preferences.HistoryImportFolder = folder;
        Data.SavePreferences();
        var result = await ImportHistoryAsync(folder);
        Settings.HistoryStatus = result.Summary();
        Settings.Refresh();
    }

    async Task BrowseHistoryAsync()
    {
        var picked = await PickFolderAsync(_settings is { IsVisible: true } ? _settings : Main);
        if (string.IsNullOrWhiteSpace(picked)) return;
        Settings.HistoryFolder = picked;
        Data.Preferences.HistoryImportFolder = picked;
        Data.SavePreferences();
        Settings.Refresh();
    }

    async Task<HistoryImportResult> ImportHistoryAsync(string folder)
    {
        HistoryImportResult result;
        try
        {
            result = await Task.Run(() => StatsCcHistory.ImportFolder(folder, _store)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLog.Write("History import failed: " + ex.Message);
            result = new HistoryImportResult { Folder = folder };
        }
        if (result.Imported > 0 || result.Duplicates > 0)
        {
            Data.Preferences.HistoryImported = true;
            Data.Preferences.HistoryImportFolder = folder;
            Data.SavePreferences();
        }
        Ui(() =>
        {
            Settings.HistoryFolder = folder;
            Settings.HistoryStatus = result.Summary();
            if (result.Imported > 0) Shell.Home.Status = result.Summary();
            Settings.Refresh();
            Shell.Home.Refresh();
        });
        return result;
    }

    async Task<string?> PickFolderAsync(Window? owner)
    {
        if (owner?.StorageProvider is not { CanOpen: true } storage) return null;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "stats.cc match folder",
            AllowMultiple = false,
        });
        return picked.Count == 0 ? null : picked[0].TryGetLocalPath();
    }

    async Task RollbackPollAsync()
    {
        if (Interlocked.Exchange(ref _rollbackBusy, 1) == 1) return;
        try
        {
            var id = Data.SelfProfileId;
            if (id is null || !Data.CanLoadRemote) return;
            if (!Data.Preferences.RollbackAlerts && !Data.Preferences.OpponentBanAlerts) return;
            var header = await Data.HeaderAsync(id, _life.Token);
            var recent = await Data.MatchesAsync(id, null, null, null, _life.Token);
            foreach (var item in recent.Take(3))
            {
                var match = await Data.MatchAsync(item.Id, _life.Token);
                if (match?.MatchId is null) continue;
                match.Source = "api";
                _store.SaveRoster(id, UiMap.RosterFrom(match, match.MatchId, item.ScoreFor + "-" + item.ScoreAgainst));
            }
            var current = RollbackDetect.FromStats(header, recent, DateTimeOffset.UtcNow);
            var previous = _store.LatestSample(id);
            _store.SaveSample(id, current);
            if (previous is null || !Data.Preferences.RollbackAlerts) 
            {
                if (Data.Preferences.OpponentBanAlerts) await WatchOpponentsAsync(id);
                return;
            }
            var signal = RollbackDetect.Compare(previous, current);
            if (signal is null)
            {
                if (Data.Preferences.OpponentBanAlerts) await WatchOpponentsAsync(id);
                return;
            }
            var rosters = _store.Rosters(id);
            var focus = signal.MissingMatchIds.Count == 0 ? rosters : rosters.Where(r => signal.MissingMatchIds.Contains(r.MatchKey)).ToList();
            var bans = await BansForAsync(focus);
            var finding = RollbackExplain.Explain(signal, rosters, bans);
            _store.AddRollback(id, DateTimeOffset.UtcNow, finding);
            WinToast.Show("SiegeMaster", finding.Headline);
            AppLog.Write(finding.Headline);
            if (Data.Preferences.OpponentBanAlerts) await WatchOpponentsAsync(id);
        }
        catch (Exception ex) { AppLog.Write("Rollback poll: " + ex.Message); }
        finally { Interlocked.Exchange(ref _rollbackBusy, 0); }
    }

    async Task<List<BanSnapshot>> BansForAsync(IReadOnlyList<StoredRoster> rosters)
    {
        var list = new List<BanSnapshot>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var player in rosters.SelectMany(r => r.Players).Where(p => !p.Self))
        {
            var key = player.ProfileId ?? player.Name;
            if (!seen.Add(key) || string.IsNullOrWhiteSpace(player.ProfileId)) continue;
            try
            {
                var header = await Data.HeaderAsync(player.ProfileId, _life.Token);
                list.Add(new BanSnapshot
                {
                    ProfileId = header.ProfileId,
                    Name = header.Username,
                    UbisoftBanned = header.Bans.UbisoftActive,
                    ReputationListed = header.Bans.ReputationListed,
                });
            }
            catch (Exception) { /* one player should not stop the check */ }
        }
        return list;
    }

    async Task WatchOpponentsAsync(string self)
    {
        var players = _store.Rosters(self).SelectMany(r => r.Players)
            .Where(p => !p.Self && !string.IsNullOrWhiteSpace(p.ProfileId))
            .GroupBy(p => p.ProfileId!, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Where(p => !_store.OpponentFlagged(self, p.ProfileId!))
            .Take(8);
        foreach (var player in players)
        {
            try
            {
                var header = await Data.HeaderAsync(player.ProfileId!, _life.Token);
                if (!header.Bans.UbisoftActive && !header.Bans.ReputationListed) continue;
                _store.FlagOpponent(self, player.ProfileId!);
                var text = "Past opponent " + header.Username + " is banned. No rollback on your RP was detected in this check.";
                WinToast.Show("SiegeMaster", text);
                _store.AddRollback(self, DateTimeOffset.UtcNow, new RollbackFinding
                {
                    Certainty = AttributionCertainty.Likely,
                    Headline = text,
                    Detail = "This is the optional past-opponent alert. It is not itself a ranked rollback. Ban status is from stats.cc.",
                    PlayerId = header.ProfileId,
                    PlayerName = header.Username,
                });
            }
            catch (Exception) { /* keep going */ }
        }
    }

    async Task PresenceAsync()
    {
        try
        {
            var snap = await Data.PresenceAsync(_life.Token);
            var p = Data.Preferences;
            _scan.ObservePresence(snap.Phase == "match");
            Ui(PublishScan);
            if (p.AutoShowOnMatch && snap.Phase == "match") Ui(() => ShowOverlay());
            if (p.SwapToLiveOnMatch && snap.Phase == "match") Ui(() => { Shell.Nav = "live"; Shell.Current = Shell.Live; Shell.Refresh(); });
            if (!p.DiscordEnabled) return;
            var details = snap.Phase switch
            {
                "queue" when p.DiscordShowQueue => "In queue",
                "match" when p.DiscordShowScore => snap.Activity,
                "menu" => "In menu",
                _ => "Rainbow Six Siege",
            };
            var state = p.DiscordShowRank ? Shell.Profile.RankName : "";
            if (p.DiscordShowMap && !string.IsNullOrWhiteSpace(snap.Activity)) state = snap.Activity;
            _discord.Update(p, string.IsNullOrWhiteSpace(details) ? "SiegeMaster" : details, state);
        }
        catch (Exception ex) { AppLog.Write("Presence: " + ex.Message); }
    }

    void OpenLogin()
    {
        Shell.Setup.Open = true;
        Shell.Setup.Refresh();
        OpenSettings("Account");
    }

    void BackToLogin()
    {
        Data.CancelTwoFactor();
        Settings.TwoFactorNeeded = false;
        Shell.Setup.TwoFactorNeeded = false;
        Settings.TwoFactor = "";
        Shell.Setup.TwoFactor = "";
        Settings.AccountStatus = "Enter your Ubisoft email and password, then click Login.";
        Shell.Setup.PresenceStatus = Settings.AccountStatus;
        Settings.Refresh();
        Shell.Setup.Refresh();
    }

    static string TwoFactorPrompt(string? preference) => preference switch
    {
        "Email" => "Enter your 6-digit Ubisoft 2FA code from email.",
        "GoogleAuthenticator" => "Enter your 6-digit Ubisoft 2FA code from your authenticator app.",
        _ => "Enter your 6-digit Ubisoft 2FA code.",
    };

    async Task SignInAsync()
    {
        Settings.SigningIn = true;
        Shell.Setup.SigningIn = true;
        Settings.AccountStatus = "Signing in…";
        Shell.Setup.PresenceStatus = "Signing in…";
        Settings.Refresh();
        Shell.Setup.Refresh();
        try
        {
            var email = string.IsNullOrWhiteSpace(Settings.Email) ? Shell.Setup.Email : Settings.Email;
            var password = string.IsNullOrWhiteSpace(Settings.Password) ? Shell.Setup.Password : Settings.Password;
            await Data.SignInAsync(email, password, _life.Token);
            Settings.Password = "";
            Shell.Setup.Password = "";
            var needsCode = Data.NeedsTwoFactor;
            Settings.TwoFactorNeeded = needsCode;
            Shell.Setup.TwoFactorNeeded = needsCode;
            var prompt = TwoFactorPrompt(Data.TwoFactorPreference);
            Settings.TwoFactorPrompt = prompt;
            Shell.Setup.TwoFactorPrompt = prompt;
            Settings.AccountStatus = needsCode
                ? prompt
                : "Signed in as " + (Data.UbisoftName ?? "your account") + ".";
            Shell.Setup.PresenceStatus = Settings.AccountStatus;
            if (!needsCode)
            {
                PublishAccountLabel();
                if (Data.SelfProfileId is not null) _ = ShowHomeAsync();
                _ = LoadLiveAsync();
            }
        }
        catch (Exception ex)
        {
            Settings.AccountStatus = ex.Message;
            Shell.Setup.PresenceStatus = ex.Message;
        }
        Settings.SigningIn = false;
        Shell.Setup.SigningIn = false;
        Settings.Refresh();
        Shell.Setup.Refresh();
        Shell.Refresh();
    }

    async Task TwoFactorAsync()
    {
        Settings.SigningIn = true;
        Shell.Setup.SigningIn = true;
        Settings.Refresh();
        Shell.Setup.Refresh();
        try
        {
            var code = string.IsNullOrWhiteSpace(Settings.TwoFactor) ? Shell.Setup.TwoFactor : Settings.TwoFactor;
            await Data.CompleteTwoFactorAsync(code, _life.Token);
            Settings.TwoFactor = "";
            Shell.Setup.TwoFactor = "";
            Settings.TwoFactorNeeded = false;
            Shell.Setup.TwoFactorNeeded = false;
            Settings.AccountStatus = "Signed in as " + (Data.UbisoftName ?? "your account") + ".";
            Shell.Setup.PresenceStatus = Settings.AccountStatus;
            PublishAccountLabel();
            if (Data.SelfProfileId is not null) _ = ShowHomeAsync();
            _ = LoadLiveAsync();
        }
        catch (Exception ex)
        {
            Settings.AccountStatus = ex.Message;
            Shell.Setup.PresenceStatus = ex.Message;
            Settings.TwoFactorNeeded = Data.NeedsTwoFactor;
            Shell.Setup.TwoFactorNeeded = Data.NeedsTwoFactor;
        }
        Settings.SigningIn = false;
        Shell.Setup.SigningIn = false;
        Settings.Refresh();
        Shell.Setup.Refresh();
        Shell.Refresh();
    }

    async Task SignOutAsync()
    {
        await Data.SignOutAsync();
        Settings.AccountStatus = "Signed out. Local matches stay on this PC. Add an Arenyze key if you want lookups without Ubisoft.";
        Shell.Setup.PresenceStatus = Settings.AccountStatus;
        PublishAccountLabel();
        Settings.Refresh();
        Shell.Setup.Refresh();
    }

    void ToggleAccount()
    {
        Shell.Setup.Open = !Shell.Setup.Open;
        if (Shell.Setup.Open)
        {
            Shell.Setup.Email = Settings.Email;
            Shell.Setup.Password = "";
            Shell.Setup.PresenceStatus = Settings.AccountStatus;
            RefreshDetected();
        }
        Shell.Setup.Refresh();
    }

    void ApplyLook(bool save)
    {
        var look = Shell.Appearance;
        SkinTheme.Apply(look.Skin, look.Hue, look.Glow);
        Data.Preferences.Skin = look.Skin;
        Data.Preferences.SkinHue = look.Hue;
        Data.Preferences.SkinGlow = look.Glow;
        Settings.Skin = look.Skin;
        Settings.SkinName = look.SkinName;
        if (save) Data.SavePreferences();
        Shell.Refresh();
        Settings.Refresh();
    }

    void PublishAccountLabel()
    {
        Shell.AccountName = GameProfiles.ButtonLabel(Data.AccountName, Data.SelfProfileId);
        Shell.Refresh();
    }

    void RefreshDetected()
    {
        var root = string.IsNullOrWhiteSpace(Settings.ProfilesRoot) ? GameProfiles.DefaultRoot() : Settings.ProfilesRoot;
        Settings.ProfilesRoot = root;
        Shell.Setup.ProfilesRoot = root;
        var profiles = GameProfiles.Discover(root);
        var names = ProfileNames.Load(_store);
        var cached = names.Count;
        ProfileNames.CollectPlayers(_store.AllPlayers(), names);
        if (names.Count != cached) ProfileNames.Save(_store, names);
        ShowDetected(profiles, names);
        var pass = ++_namePass;
        var ids = profiles.Select(p => p.Id).ToList();
        _ = EnrichNamesAsync(ids, names, pass);
    }

    void ShowDetected(IReadOnlyList<LocalGameProfile> profiles, IReadOnlyDictionary<string, string> names)
    {
        var selected = Data.SelfProfileId;
        Shell.Setup.Detected = profiles
            .Select(p =>
            {
                names.TryGetValue(p.Id, out var username);
                return new AccountPickVm
                {
                    Id = p.Id,
                    Title = ProfileNames.Display(p.Id, username),
                    Detail = "",
                    Selected = string.Equals(p.Id, selected, StringComparison.OrdinalIgnoreCase),
                };
            })
            .ToList();
        Shell.Setup.EmptyDetected = "No profile folders in " + Shell.Setup.ProfilesRoot + ". Each local Siege account is a UUID folder. Type your Ubisoft username if the game lives somewhere else.";
        Shell.Setup.Refresh();
    }

    async Task EnrichNamesAsync(List<string> ids, Dictionary<string, string> names, int pass)
    {
        var found = new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
        var wanted = ids.Where(id => !found.ContainsKey(id)).ToList();
        if (wanted.Count > 0)
        {
            await Task.Run(() =>
            {
                ProfileNames.CollectStatsCcFolder(StatsCcHistory.OriginalFolder(), found, wanted);
                ProfileNames.CollectLauncher(ProfileNames.LauncherRoot(), found, wanted);
            }).ConfigureAwait(false);
        }
        foreach (var id in ids)
        {
            if (pass != _namePass || found.ContainsKey(id)) continue;
            try
            {
                var live = await Data.LookupProfileNameAsync(id, _life.Token).ConfigureAwait(false);
                if (live is not null) ProfileNames.Add(found, id, live);
            }
            catch (Exception) { /* a missing name stays as the short fallback */ }
        }
        if (pass != _namePass) return;
        var learned = found.Count > names.Count;
        if (learned) ProfileNames.Save(_store, found);
        Ui(() =>
        {
            if (pass != _namePass) return;
            if (learned)
            {
                var selected = ProfileNames.Canonical(Data.SelfProfileId);
                if (selected is not null && found.TryGetValue(selected, out var selectedName) && ShouldReplaceLabel(Data.AccountName))
                    Data.SetDisplayName(selectedName);
                var root = string.IsNullOrWhiteSpace(Settings.ProfilesRoot) ? GameProfiles.DefaultRoot() : Settings.ProfilesRoot;
                ShowDetected(GameProfiles.Discover(root), found);
                PublishAccountLabel();
            }
        });
    }

    static bool ShouldReplaceLabel(string? current) =>
        string.IsNullOrWhiteSpace(current)
        || current == "Account"
        || current.EndsWith('…')
        || current.StartsWith("Unknown profile", StringComparison.Ordinal);

    void ChooseLocal(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || !Guid.TryParse(id, out var guid)) return;
        var profileId = guid.ToString();
        var row = Shell.Setup.Detected.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
        var known = row is not null && !row.Title.StartsWith("Unknown profile", StringComparison.Ordinal) ? row.Title : null;
        Data.SetSelf(profileId);
        if (known is not null) Data.SetDisplayName(known);
        else if (ShouldReplaceLabel(Data.AccountName)) Data.SetDisplayName(ProfileNames.UnknownLabel(profileId));
        PublishAccountLabel();
        Shell.Setup.Status = known is null
            ? "Using this Siege profile. The username is not in the local files yet."
            : "Using " + known + ". Stats, profiles, and matches work without a Ubisoft password.";
        RefreshDetected();
        _ = ShowHomeAsync();
    }

    async Task UseUsernameAsync()
    {
        var raw = Shell.Setup.Username.Trim();
        if (Guid.TryParse(raw, out _))
        {
            ChooseLocal(raw);
            Shell.Setup.Username = "";
            Shell.Setup.Refresh();
            return;
        }
        if (raw.Contains('@'))
        {
            Shell.Setup.Status = "Type the Ubisoft username, not an email or password. Stats work without a Ubisoft password.";
            Shell.Setup.Refresh();
            return;
        }
        if (!GameProfiles.TryUsername(raw, out var name))
        {
            Shell.Setup.Status = "Type the Ubisoft username (letters, numbers, dot, dash, or underscore).";
            Shell.Setup.Refresh();
            return;
        }
        Data.SetDisplayName(name);
        PublishAccountLabel();
        Shell.Setup.Username = "";
        if (!Data.CanLoadRemote)
        {
            Shell.Setup.Status = "Saved " + name + ". " + DataSources.Prompt;
            Shell.Setup.Refresh();
            return;
        }
        try
        {
            var header = await Data.LookupPcUsernameAsync(name, _life.Token);
            if (header is null)
            {
                Shell.Setup.Status = "Saved " + name + ", but that PC profile was not returned yet.";
            }
            else
            {
                Data.SetSelf(header.ProfileId);
                Data.SetDisplayName(header.Username);
                PublishAccountLabel();
                Shell.Setup.Status = "Using " + header.Username + ".";
                RefreshDetected();
                _ = ShowHomeAsync();
            }
        }
        catch (Exception ex)
        {
            Shell.Setup.Status = ex.Message;
        }
        Shell.Setup.Refresh();
    }

    void SaveKey()
    {
        if (!string.IsNullOrWhiteSpace(Settings.ApiKey)) Data.SetApiKey(Settings.ApiKey);
        Data.SetStatsCcFallback(Settings.StatsCcFallback);
        Settings.ApiKey = "";
        Settings.AccountStatus = Data.StatsCcFallback && Data.HasStatsKey
            ? "stats.cc fallback is on. The key stays on this PC with Windows DPAPI."
            : "stats.cc stays off. SiegeMaster will not call api.stats.cc.";
        Settings.Refresh();
        PublishSourceNotice();
    }

    void SaveArenyze()
    {
        if (!string.IsNullOrWhiteSpace(Settings.ArenyzeKey)) Data.SetArenyzeKey(Settings.ArenyzeKey);
        Settings.ArenyzeKey = "";
        Settings.AccountStatus = Data.HasArenyzeKey ? "Arenyze key saved on this PC with Windows DPAPI." : "No Arenyze key saved.";
        Settings.Refresh();
        PublishSourceNotice();
    }

    void PublishSourceNotice()
    {
        Shell.SourceNoticeVisible = Data.NeedsSourcePrompt;
        Shell.SourceNotice = Data.NeedsSourcePrompt ? DataSources.Prompt : "";
        Shell.Refresh();
    }

    void StampLive()
    {
        foreach (var row in Shell.Live.TeamA.Concat(Shell.Live.TeamB))
        {
            _notes.RecordMatch(row.ProfileId, row.Name);
            var change = _notes.Change(row.ProfileId, row.Name);
            row.NameBadge = change.Badge;
            row.NameTip = change.Tip;
            row.Reactions = _notes.Chips(row.ProfileId, row.Name);
            row.ReactionTip = _notes.Tip(row.ProfileId, row.Name);
            row.ReactionChips = ChipsFor(row.Name, row.ProfileId);
        }
    }

    void StampProfile()
    {
        var change = _notes.Change(Shell.Profile.ProfileId, Shell.Profile.Name);
        Shell.Profile.NameBadge = change.Badge;
        Shell.Profile.NameTip = change.Tip;
        Shell.Profile.Reactions = _notes.Chips(Shell.Profile.ProfileId, Shell.Profile.Name);
        Shell.Profile.ReactionTip = _notes.Tip(Shell.Profile.ProfileId, Shell.Profile.Name);
        Shell.Profile.ReactionChips = ChipsFor(Shell.Profile.Name, Shell.Profile.ProfileId);
        Shell.Profile.MenuPlayer = new LivePlayer { Name = Shell.Profile.Name, ProfileId = Shell.Profile.ProfileId };
    }

    List<ReactionChip> ChipsFor(string? name, string? profileId) =>
        _notes.Reactions(profileId, name).Select(id => new ReactionChip
        {
            Id = id,
            Emoji = PlayerNotesStore.Label(id),
            Tip = PlayerNotesStore.FullLabel(id) + " · click to remove",
            Name = name ?? "",
            ProfileId = profileId ?? "",
        }).ToList();

    public bool HasReaction(string? name, string? profileId, string reaction) =>
        _notes.Has(profileId, name, reaction);

    public void ToggleReaction(string? name, string? profileId, string reaction)
    {
        if (!PlayerLinks.IsKnown(name) || string.IsNullOrWhiteSpace(reaction)) return;
        _notes.Toggle(profileId, name, reaction);
        StampLive();
        StampProfile();
        Shell.Live.Refresh();
        Shell.Profile.Refresh();
    }

    public void ClearReactions(string? name, string? profileId)
    {
        if (!PlayerLinks.IsKnown(name)) return;
        _notes.Clear(profileId, name);
        StampLive();
        StampProfile();
        Shell.Live.Refresh();
        Shell.Profile.Refresh();
    }

    void RemoveReaction(ReactionChip? chip)
    {
        if (chip is null || string.IsNullOrWhiteSpace(chip.Id)) return;
        if (_notes.Has(chip.ProfileId, chip.Name, chip.Id))
            ToggleReaction(chip.Name, chip.ProfileId, chip.Id);
    }

    public void OpenStatsLink(string? url) => OpenStats(url);

    public void OpenReputationLink(string? url) => OpenHttps(url);

    public async void CopyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || Main?.Clipboard is null) return;
        try { await Main.Clipboard.SetTextAsync(name.Trim()); }
        catch (Exception ex) { AppLog.Write("Copy: " + ex.Message); }
    }

    void ReloadProfiles()
    {
        var root = string.IsNullOrWhiteSpace(Settings.ProfilesRoot) ? GameProfiles.DefaultRoot() : Settings.ProfilesRoot;
        Settings.ProfilesRoot = root;
        var hidden = new HashSet<string>(Data.Preferences.HiddenProfileIds, StringComparer.OrdinalIgnoreCase);
        var removed = new HashSet<string>(Data.Preferences.RemovedProfileIds, StringComparer.OrdinalIgnoreCase);
        Settings.Profiles = GameProfiles.Discover(root)
            .Where(p => !removed.Contains(p.Id))
            .Select(p => new ProfilePick { Id = p.Id, Label = (hidden.Contains(p.Id) ? "Hidden  " : "") + p.Id })
            .ToList();
        Settings.Refresh();
        SaveSettings();
    }

    void ViewIni()
    {
        var profile = Selected();
        Settings.IniText = profile is null ? "Select a profile." : GameProfiles.ReadIni(profile.IniPath);
        Settings.Refresh();
    }

    void CopyIni()
    {
        var profile = Selected();
        if (profile is null || Settings.Profiles.Count < 2) return;
        var target = Settings.Profiles.FirstOrDefault(p => p.Id != profile.Id);
        if (target is null) return;
        var root = Settings.ProfilesRoot;
        var dest = Path.Combine(root, target.Id);
        if (!GameProfiles.IsInsideRoot(root, dest)) return;
        GameProfiles.CopyIni(profile.IniPath, dest);
        Settings.AccountStatus = "Copied GameSettings.ini. A backup was written next to the target if it already existed.";
        Settings.Refresh();
    }

    void AddProfile()
    {
        if (!Guid.TryParse(Settings.NewProfileId, out var id))
        {
            Settings.AccountStatus = "New profile folder must be the account UUID.";
            Settings.Refresh();
            return;
        }
        var root = Settings.ProfilesRoot;
        var dest = Path.Combine(root, id.ToString());
        if (!GameProfiles.IsInsideRoot(root, dest)) return;
        var source = Selected();
        Directory.CreateDirectory(dest);
        if (source?.HasIni == true) GameProfiles.CopyIni(source.IniPath, dest);
        Settings.NewProfileId = "";
        ReloadProfiles();
    }

    void RemoveProfile(bool deleteFiles)
    {
        var profile = Selected();
        if (profile is null) return;
        if (deleteFiles)
        {
            if (!Settings.ConfirmDelete || !GameProfiles.IsInsideRoot(Settings.ProfilesRoot, profile.DirectoryPath))
            {
                Settings.AccountStatus = "Turn on the delete confirmation, and the folder must stay inside the Siege settings root.";
                Settings.Refresh();
                return;
            }
            Directory.Delete(profile.DirectoryPath, recursive: true);
        }
        Data.Preferences.RemovedProfileIds.Add(profile.Id);
        Data.SavePreferences();
        Settings.ConfirmDelete = false;
        ReloadProfiles();
    }

    LocalGameProfile? Selected()
    {
        var id = Settings.SelectedProfileId ?? Settings.Profiles.FirstOrDefault()?.Id;
        return GameProfiles.Discover(Settings.ProfilesRoot).FirstOrDefault(p => p.Id == id);
    }

    async Task CheckUpdateAsync()
    {
        SaveSettings();
        await _updates.CheckAsync(quiet: false);
    }

    void PublishUpdate()
    {
        Ui(() =>
        {
            Shell.UpdateNotice = _updates.Notice;
            Shell.UpdateNoticeVisible = _updates.NoticeVisible;
            Settings.Version = _updates.Current;
            Settings.LatestVersion = string.IsNullOrEmpty(_updates.Latest) ? "—" : _updates.Latest;
            Settings.ReleaseNotes = string.IsNullOrEmpty(_updates.Notes) ? "—" : _updates.Notes;
            Settings.UpdateStatus = _updates.Status;
            Settings.CanApplyUpdate = _updates.CanApply;
            Settings.UpdateTokenHint = _updates.TokenSaved
                ? "A token is saved for this Windows user."
                : "Optional. A public repository does not need a token. A private one needs read access to releases. It stays on this PC.";
            Shell.Refresh();
            Settings.Refresh();
        });
    }

    void ZipLogs()
    {
        var dir = Path.Combine(ImageCache.LocalDir(), "logs");
        Settings.LogStatus = "Saved " + AppLog.ZipTo(dir);
        Settings.Refresh();
    }

    public void ToggleMain()
    {
        if (Main is null) return;
        if (Main.IsVisible) Main.Hide();
        else { Main.Show(); Main.Activate(); }
    }

    public void ToggleOverlay()
    {
        if (Overlay.IsVisible) Overlay.Hide();
        else ShowOverlay();
    }

    void HoldOverlay(bool down)
    {
        _overlayHeld = down;
        if (down) ShowOverlay();
        else if (!Data.Preferences.ScoreboardHold || !_overlayHeld) Overlay.Hide();
    }

    void ShowOverlay()
    {
        Overlay.Topmost = true;
        Overlay.ShowActivated = false;
        if (!Overlay.IsVisible) Overlay.Show();
    }

    public void OpenSettings(string? section = null)
    {
        if (!string.IsNullOrEmpty(section))
        {
            Settings.Section = section;
            Settings.Refresh();
        }
        if (_settings is not null)
        {
            _settings.Show();
            _settings.Activate();
            return;
        }
        var window = new SettingsWindow { DataContext = Settings };
        window.KeyDown += (_, e) =>
        {
            if (Settings.Section is not ("record-main" or "record-score")) return;
            var mods = "";
            if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control)) mods += "Ctrl+";
            if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt)) mods += "Alt+";
            if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift)) mods += "Shift+";
            var key = e.Key == Avalonia.Input.Key.OemTilde ? "`" : e.Key.ToString();
            if (key is "LeftCtrl" or "RightCtrl" or "LeftAlt" or "RightAlt" or "LeftShift" or "RightShift") return;
            var chord = mods + key;
            if (!HotkeyChord.TryParse(chord.Replace("OemTilde", "`"), out var parsed)) return;
            if (Settings.Section == "record-main") Settings.MainHotkey = parsed.Canonical;
            else
            {
                Settings.ScoreboardHotkey = parsed.Canonical;
                Settings.ScoreboardMode = Settings.ScoreboardHold ? "Hold" : "Toggle";
            }
            Settings.Section = Settings.Section == "record-main" ? "Hotkeys" : "Hotkeys";
            SaveSettings();
            Settings.Refresh();
            e.Handled = true;
        };
        window.Closed += (_, _) =>
        {
            SaveSettings();
            if (ReferenceEquals(_settings, window)) _settings = null;
        };
        _settings = window;
        window.Show();
    }

    public void Exit()
    {
        _updates.ApplyOnExitIfReady();
        Shell.ExitRequested = true;
        Overlay.Close();
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    static void Note(Exception ex, Action<string> notice, Action<string> hard)
    {
        if (ex is ApiException api && api.Status == 429)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling((api.RetryAfter ?? TimeSpan.FromSeconds(15)).TotalSeconds));
            notice(api.Message.Contains("Rate limited", StringComparison.OrdinalIgnoreCase)
                ? api.Message
                : "Rate limited — showing cached data (retry in " + seconds + "s)");
            return;
        }
        hard(ex.Message);
    }

    static void OpenUbisoftAccount()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://account.ubisoft.com") { UseShellExecute = true });
        }
        catch (Exception ex) { AppLog.Write("Link: " + ex.Message); }
    }

    static void OpenArenyze()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://workbench.arenyze.com") { UseShellExecute = true });
        }
        catch (Exception ex) { AppLog.Write("Link: " + ex.Message); }
    }

    static void OpenStats(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        if (!uri.Host.Equals("stats.cc", StringComparison.OrdinalIgnoreCase)) return;
        if (!uri.AbsolutePath.StartsWith("/siege/", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
        catch (Exception ex) { AppLog.Write("Link: " + ex.Message); }
    }

    static void OpenHttps(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        if (!uri.Host.Equals("reputation.gg", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }
        catch (Exception ex) { AppLog.Write("Link: " + ex.Message); }
    }

    static void Ui(Action action)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) action();
        else Avalonia.Threading.Dispatcher.UIThread.Post(action);
    }

    public void Dispose()
    {
        _life.Cancel();
        _rollback?.Dispose();
        _presence?.Dispose();
        _updateTimer?.Dispose();
        _hotkeys.Dispose();
        _watch.Dispose();
        _tabs.Dispose();
        _discord.Dispose();
        _store.Dispose();
    }
}
