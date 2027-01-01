using Avalonia.Controls;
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
    public MinimapWindow Minimap { get; }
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
    readonly CancellationTokenSource _life = new();
    Timer? _presence;
    Timer? _updateTimer;
    Window? _settings;
    DateTime _recordedAt;
    CancellationTokenSource? _lobbyCts;
    int _lobbyGen;
    string? _seenMatch;
    string _previousNav = MainViewState.Home;
    int _noticeBusy;
    bool _inMatch;
    string _seasonLabel = "This season";
    readonly AccountScreens _account;
    readonly PlanDesk _plan;
    (SideScan Side, string? MatchId) _planScan = (new SideScan(null, null, null), null);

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
        _tabs.ReplayReady += path => Ui(() => _ = LoadReplayAsync(path));
        Overlay = new OverlayWindow { DataContext = Shell };
        Overlay.Moved += SaveOverlaySpot;
        Minimap = new MinimapWindow { DataContext = Shell };
        Minimap.Moved += SaveMinimapSpot;
        LobbyLog.Write = AppLog.Write;
        _account = new AccountScreens(Shell, data, ShowSampleLobby, Ui);
        _plan = new PlanDesk(Shell.Plan, data.Preferences, data.SavePreferences, () => data.UbisoftName, Ui, plays: new PlanPlays(Path.Combine(ImageCache.LocalDir(), "plays.json")));
        Wire();
        LoadSettings();
        PublishSourceNotice();
        Data.AccountChanged += () => Ui(() =>
        {
            PublishSourceNotice();
            PublishNotices();
            _ = _account.ChangedAsync(_life.Token);
        });
        ApplyRuntime();
        _updateTimer = new Timer(_ => _ = _updates.QuietCheckAsync(), null, TimeSpan.FromHours(4), TimeSpan.FromHours(4));
        _ = _updates.ResumeOrCheckAsync();
        _ = StartupChecksAsync();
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
        Shell.ShowSettingsCommand = new RelayCommand(_ => OpenSettings("Account"));
        Shell.ShowAppearanceCommand = new RelayCommand(_ => OpenSettings("Appearance"));
        Shell.ShowLiveCommand = new RelayCommand(_ => ShowTab("live"));
        Shell.ShowPlanCommand = new RelayCommand(_ => ShowTab(MainViewState.Plan));
        Shell.ShowNotificationsCommand = new RelayCommand(_ => ShowTab(MainViewState.ToggleNotifications(Shell.Nav, _previousNav)));
        Shell.ShowSeasonCommand = new RelayCommand(_ =>
        {
            ShowTab("season");
            _ = LoadSeasonStatsAsync();
        });
        Shell.OpenNoticePlayerCommand = new RelayCommand(p => OpenNoticePlayer(p as NoticeItem));
        Shell.Notifications.CheckNowCommand = new RelayCommand(_ => _ = CheckNowAsync());
        Settings.Appearance = Shell.Appearance;
        Shell.Appearance.Changed = () => ApplyLook(true);
        Shell.RemoveReactionCommand = new RelayCommand(p => RemoveReaction(p as ReactionChip));
        Shell.ToggleOverlayCommand = new RelayCommand(_ => ToggleOverlay());
        Shell.OpenLoginCommand = new RelayCommand(_ => OpenSettings("Account"));
        Shell.Live.ScanCommand = new RelayCommand(_ => _ = ScanAsync());
        Shell.Live.ArmTabCommand = new RelayCommand(_ =>
        {
            var armed = _tabs.ToggleArm();
            if (armed)
            {
                AppLog.Write("Scan armed — waiting for Tab in Rainbow Six Siege");
                Shell.Live.Status = "Armed · Press Tab in Siege";
            }
            else
            {
                AppLog.Write("Scan arm cancelled");
                Shell.Live.Status = "Scan arm cancelled.";
            }
            PublishScan();
        });
        Shell.Live.LoadAllCommand = new RelayCommand(_ => _ = LoadAllPlayersAsync());
        Shell.Live.ScanPlayerCommand = new RelayCommand(p => _ = ScanPlayerAsync(p as LivePlayer));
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
            if (Shell.Live.StatsMode == "lightweight") Shell.Live.Lightweight = true;
            Data.Preferences.LiveStatsMode = Shell.Live.StatsMode;
            Data.SavePreferences();
            Shell.Live.Refresh();
        });
        Settings.Edited = () => SaveSettings();
        Settings.AcceptNoticeCommand = new RelayCommand(_ => AcceptSignInNotice());
        Settings.OpenCodeCommand = new RelayCommand(_ => OpenCode());
        Settings.SignInCommand = new RelayCommand(_ => _ = SignInAsync());
        Settings.TwoFactorCommand = new RelayCommand(_ => _ = TwoFactorAsync());
        Settings.SignOutCommand = new RelayCommand(_ => _ = SignOutAsync());
        Settings.BackLoginCommand = new RelayCommand(_ => BackToLogin());
        Settings.SaveAccountCommand = new RelayCommand(_ => SaveKey());
        Settings.SaveArenyzeCommand = new RelayCommand(_ => SaveArenyze());
        Settings.ToggleOverlayCommand = Shell.ToggleOverlayCommand;
        Settings.OverlayChanged = () => Overlay.SetLook(Settings.OverlayScale, Settings.OverlayBackdrop / 100);
        Settings.MoveOverlayCommand = new RelayCommand(_ => SetOverlayUnlocked(true));
        Shell.Live.LockOverlayCommand = new RelayCommand(_ => SetOverlayUnlocked(false));
        Settings.OpenArenyzeCommand = new RelayCommand(_ => OpenArenyze());
        Settings.OpenUbisoftCommand = new RelayCommand(_ => OpenUbisoftAccount());
        Settings.CheckUpdateCommand = new RelayCommand(_ => _ = CheckUpdateAsync());
        Settings.ApplyUpdateCommand = new RelayCommand(_ =>
        {
            SaveSettings();
            _ = _updates.ApplyAsync();
        });
        Shell.ApplyUpdateCommand = Settings.ApplyUpdateCommand;
        Shell.DismissUpdateCommand = new RelayCommand(_ => _updates.Dismiss());
        Settings.RecordMainCommand = new RelayCommand(_ => RecordHotkey("main"));
        Settings.RecordScoreCommand = new RelayCommand(_ => RecordHotkey("overlay"));
        Settings.RecordMinimapCommand = new RelayCommand(_ => RecordHotkey("minimap"));
        Settings.RecordMinimapFloorCommand = new RelayCommand(_ => RecordHotkey("floor"));
        Settings.MinimapChanged = () => Minimap.SetLook(Settings.MinimapScale, Settings.MinimapOpacity / 100);
        Settings.MoveMinimapCommand = new RelayCommand(_ => SetMinimapUnlocked(true));
        Settings.ToggleMinimapCommand = Shell.Plan.ToggleMinimapCommand = new RelayCommand(_ => ToggleMinimap());
        Shell.Plan.LockMinimapCommand = new RelayCommand(_ => SetMinimapUnlocked(false));
        _hotkeys.MinimapPressed += () => Ui(ToggleMinimap);
        _hotkeys.MinimapFloorPressed += () => Ui(() => { if (Shell.Plan.MinimapShown) _plan.NextFloor(); });
        _hotkeys.MainPressed += () => Ui(() => ToggleMain());
        _hotkeys.ScoreboardPressed += () => Ui(() => ToggleOverlay());
        _hotkeys.ScoreboardHeld += down => Ui(() => HoldOverlay(down));
        _watch.Changed += running => Ui(() => { if (running && Data.Preferences.OpenOverlayOnGameLaunch) ShowOverlay(); });
    }

    public void LoadSettings()
    {
        var p = Data.Preferences;
        Settings.OverlayScale = p.OverlayZoom;
        Settings.OverlayBackdrop = p.OverlayBackdrop;
        Settings.MainHotkey = p.MainHotkey;
        Settings.ScoreboardHotkey = p.ScoreboardHotkey;
        Settings.MinimapHotkey = p.MinimapHotkey;
        Settings.MinimapFloorHotkey = p.MinimapFloorHotkey;
        Settings.MinimapScale = p.MinimapScale;
        Settings.MinimapOpacity = p.MinimapOpacity;
        Settings.ScoreboardHold = p.ScoreboardHold;
        Settings.ScoreboardEnabled = p.ScoreboardEnabled;
        Settings.StartWithWindows = p.StartWithWindows;
        Settings.StartMinimized = p.StartMinimized;
        Settings.OpenOverlayOnGameLaunch = p.OpenOverlayOnGameLaunch;
        Settings.StreamerMode = p.StreamerMode;
        Settings.AutoShowOnMatch = p.AutoShowOnMatch;
        Settings.UpdateRepository = p.UpdateRepository;
        Settings.UpdateFeedUrl = p.UpdateFeedUrl;
        Settings.BetaChannel = string.Equals(p.UpdateChannel, "beta", StringComparison.OrdinalIgnoreCase);
        Settings.Version = AppUpdates.AssemblyVersion;
        var opacity = p.SkinOpacity < 0 ? SkinTheme.GlassOpacity : p.SkinOpacity;
        Shell.Appearance.Load(p.Skin, p.SkinHue, p.SkinGlow, opacity, p.UiDesign);
        Settings.AutoScanOnMatch = p.AutoScanOnMatch;
        Settings.LiveLookupMode = LiveLookup.Normalize(p.LiveLookupMode);
        Shell.Live.ClickToScan = !LiveLookup.AutoLoadAll(p.LiveLookupMode);
        Settings.ReduceMotion = p.ReduceMotion;
        Settings.Lightweight = p.LiveLightweight;
        SiegeSlim.Controls.MotionBehaviors.ReduceMotion = p.ReduceMotion;
        Shell.Live.StatsMode = "lifetime";
        Shell.Live.Lightweight = p.LiveLightweight;
        ApplyLook(false);
        ShowSampleLobby();
        ShowPatchNotes();
        Shell.Nav = "season";
        _ = LoadSeasonStatsAsync();
        Settings.UpdateTokenHint = _secrets.Load().UpdateToken is { Length: > 0 }
            ? "A token is saved for this Windows user."
            : "Optional. A public repository does not need a token. A private one needs read access to releases. It stays on this PC.";
        Settings.Email = p.StreamerMode ? "" : _store.Get("email-display") ?? "";
        Settings.AccountStatus = Data.UbisoftName is null
            ? "Not signed in. Ubisoft Direct is the primary source for Live Match ranks."
            : "Signed in as " + Data.UbisoftName + ". Ubisoft Direct is the primary stats source.";
        Settings.NoticeNeeded = SignInNotice.ShouldShow(p, Data.HasUbisoftSession);
        Settings.ApiKey = "";
        Settings.ArenyzeKey = "";
        Settings.StatsCcFallback = Data.StatsCcFallback;
        Settings.Section = "Account";
    }

    /// <summary>Saves what changed. The token is left alone while it may still be half typed.</summary>
    void SaveSettings(bool token = true)
    {
        var p = Data.Preferences;
        var before = System.Text.Json.JsonSerializer.Serialize(p);
        p.OverlayZoom = Settings.OverlayScale;
        p.OverlayBackdrop = Settings.OverlayBackdrop;
        p.MainHotkey = Settings.MainHotkey;
        p.ScoreboardHotkey = Settings.ScoreboardHotkey;
        p.MinimapHotkey = Settings.MinimapHotkey;
        p.MinimapFloorHotkey = Settings.MinimapFloorHotkey;
        p.MinimapScale = Settings.MinimapScale;
        p.MinimapOpacity = Settings.MinimapOpacity;
        p.ScoreboardHold = Settings.ScoreboardHold;
        p.ScoreboardEnabled = Settings.ScoreboardEnabled;
        p.StartWithWindows = Settings.StartWithWindows;
        p.StartMinimized = Settings.StartMinimized;
        p.OpenOverlayOnGameLaunch = Settings.OpenOverlayOnGameLaunch;
        p.StreamerMode = Settings.StreamerMode;
        p.Skin = Shell.Appearance.Skin;
        p.UiDesign = Shell.Appearance.UiDesign;
        p.SkinHue = Shell.Appearance.Hue;
        p.SkinGlow = Shell.Appearance.Glow;
        p.SkinOpacity = Shell.Appearance.Opacity;
        p.AutoScanOnMatch = Settings.AutoScanOnMatch;
        p.LiveLookupMode = LiveLookup.Normalize(Settings.LiveLookupMode);
        Shell.Live.ClickToScan = !LiveLookup.AutoLoadAll(p.LiveLookupMode);
        p.ReduceMotion = Settings.ReduceMotion;
        p.LiveLightweight = Settings.Lightweight;
        Shell.Live.Lightweight = Settings.Lightweight;
        SiegeSlim.Controls.MotionBehaviors.ReduceMotion = Settings.ReduceMotion;
        p.LiveStatsMode = LiveStatsMode.Normalize(Shell.Live.StatsMode);
        p.StatsCcFallback = Settings.StatsCcFallback;
        p.AutoShowOnMatch = Settings.AutoShowOnMatch;
        p.UpdateRepository = Settings.UpdateRepository.Trim();
        p.UpdateFeedUrl = Settings.UpdateFeedUrl.Trim();
        p.UpdateChannel = Settings.BetaChannel ? "beta" : "stable";
        if (token && !string.IsNullOrWhiteSpace(Settings.UpdateToken))
        {
            var blob = _secrets.Load();
            blob.UpdateToken = Settings.UpdateToken.Trim();
            _secrets.Save(blob);
            Settings.UpdateToken = "";
            Settings.UpdateTokenHint = "A token is saved for this Windows user.";
        }
        if (System.Text.Json.JsonSerializer.Serialize(p) == before) return;
        Data.SavePreferences();
        ApplyRuntime();
        Shell.Live.Refresh();
    }

    void ApplyRuntime()
    {
        var p = Data.Preferences;
        _hotkeys.Apply(p);
        _watch.Apply(p.OpenOverlayOnGameLaunch);
        StartupRegistration.Apply(p.StartWithWindows);
        Overlay.SetLook(p.OverlayZoom, p.OverlayBackdrop / 100);
        Minimap.SetLook(p.MinimapScale, p.MinimapOpacity / 100);
        Shell.Plan.MinimapTip = "Shows this floor over the game" + (HotkeyChord.TryParse(p.MinimapHotkey, out _) ? ". Hotkey: " + HotkeyService.Label(p.MinimapHotkey) : "");
        Shell.Plan.Refresh();
        _scan.SetAutoScan(p.AutoScanOnMatch);
        PublishScan();
        var wantPresence = p.AutoShowOnMatch || p.AutoScanOnMatch;
        _presence?.Dispose();
        _presence = wantPresence ? new Timer(_ => _ = PresenceAsync(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(75)) : null;
    }

    async Task LoadLiveAsync()
    {
        // Stored history stays off Live Match. Startup keeps the RNG sample lobby
        // until this session scans or loads a replay.
        await Task.CompletedTask;
    }

    async Task ScanAsync()
    {
        AppLog.Write("Scan triggered");
        if (!OperatingSystem.IsWindows() || !_ocr.Available)
        {
            _scan.FailScan();
            AppLog.Write("OCR read 0 names");
            Shell.Live.Status = "Desktop capture and Windows OCR run in the Windows build.";
            Shell.Live.Refresh();
            PublishScan();
            return;
        }
        var scan = await ReadScoreboardAsync();
        if (scan.Names.All(name => name is "?" or "") && _tabs.TabHeld)
        {
            try { await Task.Delay(100, _life.Token); }
            catch (OperationCanceledException) { return; }
            scan = await ReadScoreboardAsync();
        }
        else if (scan.LooksLikeScoreboard && ScoreboardLayout.NeedsRowFallback(scan) && _tabs.TabHeld)
        {
            // Somebody is missing. Look once more while the scoreboard is still up and keep the fuller one.
            try { await Task.Delay(150, _life.Token); }
            catch (OperationCanceledException) { return; }
            if (_tabs.TabHeld)
            {
                var again = await ReadScoreboardAsync();
                if (again.Names.Count(name => name is not ("?" or "")) > scan.Names.Count(name => name is not ("?" or ""))) scan = again;
            }
        }
        var read = scan.Names.Count(name => name is not ("?" or ""));
        AppLog.Write("OCR read " + read + " names");
        if (!scan.LooksLikeScoreboard)
        {
            AppLog.Write("Scan ignored: scoreboard not detected");
            _scan.FailScan();
            Shell.Live.Status = "Scoreboard not detected. Hold Tab and try again.";
            Shell.Live.Refresh();
            PublishScan();
            return;
        }
        if (scan.Names.All(name => name is "?" or ""))
        {
            _scan.FailScan();
            Shell.Live.Status = "No scoreboard read — hold Tab a moment (use Borderless)";
            Shell.Live.Refresh();
            PublishScan();
            return;
        }
        if (!scan.FreeForAll) _plan.Scanned(scan.Names, scan.Map, _planScan.Side, _planScan.MatchId);
        await FillNames(scan.Names, "ocr", scan.Playlist, scan.Map, scan.FreeForAll, scan.Ranks);
        _scan.MarkScanned();
        _tabs.Gate.Cancel();
        PublishScan();
    }

    async Task<ScoreboardScan> ReadRowsAsync(byte[] rgb, int width, int height, ScoreboardPreset preset, ScoreboardScan scan, CancellationToken ct, bool overwrite)
    {
        var slots = overwrite ? Enumerable.Range(0, 10) : ScoreboardLayout.MissingSlots(scan.Names);
        foreach (var slot in slots)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var band = ScoreboardLayout.RowBand(slot, preset);
                var crop = PngRgb.CropUpscaleContrast(rgb, width, height, band.Left, band.Top, band.Right, band.Bottom);
                var text = await _ocr.ReadAsync(crop, ct);
                var texts = new List<string> { text };
                foreach (var sheet in NameGlyphs.Sheets(rgb, width, height, preset, slot)) texts.Add(await _ocr.ReadAsync(sheet, ct));
                var name = NameGlyphs.Vote(texts, rgb, width, height, preset, slot);
                if (name is null)
                {
                    foreach (var line in text.Split('\n'))
                    {
                        name = ScoreboardText.PlayerName(line);
                        if (name is not null) break;
                    }
                }
                if (name is null) continue;
                if (overwrite)
                {
                    var names = scan.Names.Concat(Enumerable.Repeat("?", 10)).Take(10).ToList();
                    names[slot] = name;
                    scan = new ScoreboardScan
                    {
                        Names = names,
                        Map = scan.Map,
                        Mode = scan.Mode,
                        Playlist = scan.Playlist,
                        FreeForAll = scan.FreeForAll,
                        LooksLikeScoreboard = scan.LooksLikeScoreboard,
                        Ranks = scan.Ranks,
                        Layout = scan.Layout,
                    };
                }
                else scan = ScoreboardLayout.WithSlot(scan, slot, name);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                AppLog.Write("Row OCR: " + ex.Message);
            }
        }
        return scan;
    }

    async Task<ScoreboardScan> ReadScoreboardAsync()
    {
        if (!OperatingSystem.IsWindows()) return new ScoreboardScan();
        byte[]? png;
        // The overlay sits on top of the game, so clear it out of the picture first.
        var covered = CaptureSafeWindow.IsShown(Overlay);
        if (covered)
        {
            Overlay.Opacity = 0;
            await Task.Delay(60);
        }
        try { png = DesktopCapture.CaptureScoreboardPng(); }
        catch (Exception ex)
        {
            AppLog.Write("Capture: " + ex.Message);
            return new ScoreboardScan();
        }
        finally
        {
            if (covered) Overlay.Opacity = 1;
        }
        if (png is null) return new ScoreboardScan();
        try
        {
            var (rgb, width, height) = PngRgb.Read(png);
            var lines = await _ocr.ReadLinesAsync(png, _life.Token);
            var preset = ScoreboardLayouts.Refine(ScoreboardLayouts.Detect(rgb, width, height, lines), lines);
            preset = ScoreboardLayouts.FindBoxes(preset, rgb, width, height);
            ScoreboardScan scan;
            if (lines.Count > 0)
                scan = ScoreboardLayout.Read(lines, preset);
            else
                scan = ScoreboardLayout.ReadText(await _ocr.ReadAsync(png, _life.Token));
            if (!scan.FreeForAll)
            {
                var hits = await Task.Run(() => RankScan.Read(rgb, width, height, preset), _life.Token);
                AppLog.Write("Ranks read " + hits.Count(hit => hit is not null) + " of 10");
                _planScan = await PlanScan.ReadAsync(_ocr, rgb, width, height, preset, lines, _life.Token);
                AppLog.Write("Side: " + (_planScan.Side.Side ?? "not read") + ", Match ID " + (_planScan.MatchId is null ? "not read" : "read"));
                var headerBand = preset.HeaderBand;
                var headerCrop = PngRgb.CropUpscaleContrast(rgb, width, height, headerBand.Left, headerBand.Top, headerBand.Right, headerBand.Bottom);
                var headerText = await _ocr.ReadAsync(headerCrop, _life.Token);
                var (mode, map, playlist) = ScoreboardLayout.ParseHeader(headerText.Split('\n'));
                scan = new ScoreboardScan
                {
                    Names = scan.Names,
                    Map = string.IsNullOrWhiteSpace(map) ? scan.Map : map,
                    Mode = string.IsNullOrWhiteSpace(mode) ? scan.Mode : mode,
                    Playlist = string.IsNullOrWhiteSpace(playlist) ? scan.Playlist : playlist,
                    FreeForAll = scan.FreeForAll,
                    LooksLikeScoreboard = scan.LooksLikeScoreboard,
                    Ranks = hits.Select(hit => hit?.Slug).ToArray(),
                    Layout = preset.Name,
                };
                scan = await ReadRowsAsync(ScannedRanks.KeepNames(ScannedRanks.HideEmblems(rgb, width, height, preset, hits), width, height, preset), width, height, preset, scan, _life.Token, overwrite: true);
            }
            var named = scan.Names.Count(name => name is not ("?" or ""));
            AppLog.Write("Layout: " + preset.Name);
            AppLog.Write("OCR read " + named + " names");
            return scan;
        }
        catch (Exception ex)
        {
            AppLog.Write("OCR: " + ex.Message);
            return new ScoreboardScan();
        }
    }

    async Task LoadReplayAsync(string path)
    {
        var lobby = await Task.Run(() => MatchReplayParser.TryRead(path)).ConfigureAwait(true);
        if (lobby is null || lobby.Players.Count == 0) return;
        var selfTeam = lobby.Players.GroupBy(p => p.TeamIndex).OrderByDescending(g => g.Count()).First().Key;
        var yours = lobby.Players.Where(p => p.TeamIndex == selfTeam).Select(p => p.Username).ToList();
        var enemy = lobby.Players.Where(p => p.TeamIndex != selfTeam).Select(p => p.Username).ToList();
        var names = yours.Concat(enemy).Take(10).ToList();
        if (names.Count == 0) return;
        await FillNames(names, "replay", lobby.Playlist, lobby.Map, ScoreboardLayout.IsFreeForAllText(lobby.Playlist));
        ApplyReplayStats(lobby);
        Shell.Live.Status = "Replay · " + lobby.TeamScore0 + "-" + lobby.TeamScore1;
        Shell.Live.Refresh();
        _scan.MarkScanned();
        _tabs.Gate.Cancel();
        PublishScan();
    }

    void ApplyReplayStats(ReplayLobby lobby)
    {
        foreach (var row in Shell.Live.TeamA.Concat(Shell.Live.TeamB))
        {
            var player = lobby.Players.FirstOrDefault(p => p.Username.Equals(row.Name, StringComparison.OrdinalIgnoreCase));
            if (player is null) continue;
            if (!string.IsNullOrWhiteSpace(player.Operator)) row.Operator = player.Operator;
            if (!string.IsNullOrWhiteSpace(player.Kills)) row.Kills = player.Kills;
            if (!string.IsNullOrWhiteSpace(player.Deaths)) row.Deaths = player.Deaths;
            if (!string.IsNullOrWhiteSpace(player.Assists)) row.Assists = player.Assists;
            if (!string.IsNullOrWhiteSpace(player.Score)) row.Score = player.Score;
            if (!string.IsNullOrWhiteSpace(player.ProfileId)) row.ProfileId = player.ProfileId!;
        }
    }

    void ShowPlaceholderLobby(IReadOnlyList<string> names)
    {
        var slots = names.Take(10).Select(name => string.IsNullOrWhiteSpace(name) ? "?" : name.Trim()).ToList();
        while (slots.Count < 10) slots.Add("?");
        var teamA = slots.Take(5).Where(name => name != "?").Select(Placeholder).ToList();
        var teamB = slots.Skip(5).Take(5).Where(name => name != "?").Select(Placeholder).ToList();
        var rows = teamA.Concat(teamB).ToList();
        if (Shell.Live.FreeForAll)
        {
            Shell.Live.TeamA = rows;
            Shell.Live.TeamB = [];
        }
        else
        {
            Shell.Live.TeamA = teamA;
            Shell.Live.TeamB = teamB;
        }
        Shell.Live.IsSample = false;
        Shell.Live.Map = "";
        Shell.Live.HasMap = false;
        Shell.Live.Rounds = [];
        Shell.Live.StatsMode = "lifetime";
        Shell.Live.Status = "Loading lobby stats…";
        Shell.Live.MatchNote = "";
        Shell.Live.Refresh();
    }

    static LivePlayer Placeholder(string name) => new()
    {
        Name = name,
        Level = "—",
        Matches = "—",
        WinRate = "—",
        Kd = "—",
        Hs = "—",
        Flex = "—",
        Kills = "—",
        Deaths = "—",
        Assists = "—",
        MatchKd = "—",
        Score = "—",
        Ping = "—",
        Operator = "—",
    };

    void ClearLobbyForNewMatch()
    {
        _lobbyCts?.Cancel();
        Shell.Live.TeamA = [];
        Shell.Live.TeamB = [];
        Shell.Live.Map = "";
        Shell.Live.HasMap = false;
        Shell.Live.Rounds = [];
        Shell.Live.StatsMode = "lifetime";
        Shell.Live.Status = "New match detected. Press Tab to scan the lobby.";
        Shell.Live.MatchNote = "";
        Shell.Live.Loading = false;
        Shell.Live.Refresh();
    }

    async Task DelayedScanAsync()
    {
        try { await Task.Delay(250, _life.Token); }
        catch (OperationCanceledException) { return; }
        await ScanAsync();
    }

    void PublishScan()
    {
        if (!string.Equals(_seenMatch, _scan.MatchId, StringComparison.Ordinal))
        {
            var previous = _seenMatch;
            _seenMatch = _scan.MatchId;
            if (previous is not null && _scan.MatchId is not null)
                ClearLobbyForNewMatch();
        }
        Shell.Live.Armed = _tabs.Gate.Armed || _scan.ManualArm;
        Shell.Live.ArmScanLabel = Shell.Live.Armed ? "Armed · Press Tab in Siege" : "Arm next scan";
        Shell.Live.AutoScan = _scan.AutoScan;
        Shell.Live.ScanStatus = _scan.Status;
        Shell.Live.StatusLabel = Shell.Live.Loading ? "Scanning…" : _scan.Scanned ? "Live" : "Ready";
        Shell.Live.Refresh();
        Shell.Refresh();
    }

    async Task FillNames(IReadOnlyList<string> names, string source, string? playlist = null, string? map = null, bool freeForAll = false, IReadOnlyList<string?>? scannedRanks = null)
    {
        var gen = Interlocked.Increment(ref _lobbyGen);
        _lobbyCts?.Cancel();
        _lobbyCts = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        var ct = _lobbyCts.Token;
        Shell.Live.FreeForAll = freeForAll || ScoreboardLayout.IsFreeForAllText(playlist);
        ShowPlaceholderLobby(names);
        // A scan made while planning updates the plan. It should not pull you off it.
        if (Shell.Nav != MainViewState.Plan) ShowTab("live");
        if (!string.IsNullOrWhiteSpace(playlist)) Shell.Live.Playlist = playlist;
        if (!string.IsNullOrWhiteSpace(map))
        {
            Shell.Live.Map = map;
            Shell.Live.HasMap = MapThumbnails.Key(map) is not null;
        }
        Shell.Live.Loading = true;
        Shell.Live.IsSample = false;
        Shell.Live.StatusLabel = "Scanning…";
        Shell.Live.Refresh();
        Shell.Refresh();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(12));
        LiveMatch? match = null;
        var self = Data.SelfProfileId ?? "local";
        try
        {
            var lookupAll = LiveLookup.AutoLoadAll(Data.Preferences.LiveLookupMode);
            match = await Data.LookupNamesAsync(names, source, budget.Token, Shell.Live.Platform, playlist ?? Shell.Live.Playlist, lookupAll);
            if (!lookupAll)
                match.StatusText = "Lobby names loaded. Click the scan button beside a player to load their stats.";
            else
                match.StatusText = LobbyStatus.Describe(match, Data.StatsNotice);
            if (!string.IsNullOrWhiteSpace(map)) match.Map = map;
            if (!string.IsNullOrWhiteSpace(playlist)) match.Playlist = playlist;
            match.FreeForAll = Shell.Live.FreeForAll;
            ApplyScannedRanks(match, names, scannedRanks);
            if (gen != _lobbyGen) return;
            UiMap.ApplyLive(Shell.Live, match);
            Shell.Live.IsSample = false;
            StampLive();
            _store.SaveRoster(self, UiMap.RosterFrom(match, source + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), ""));
        }
        catch (OperationCanceledException) when (gen != _lobbyGen || _life.IsCancellationRequested)
        {
            return;
        }
        catch (OperationCanceledException)
        {
            if (gen != _lobbyGen) return;
            Shell.Live.Status = "Lobby lookup timed out. Names that resolved are shown.";
        }
        catch (Exception ex)
        {
            if (gen != _lobbyGen) return;
            Shell.Live.Status = Data.UbisoftSessionExpired
                ? "Ubisoft session expired — sign in again in Settings"
                : Friendly(ex);
        }
        finally
        {
            if (gen == _lobbyGen)
            {
                Shell.Live.Loading = false;
                Shell.Live.StatusLabel = _scan.Scanned || source == "ocr" ? "Live" : "Ready";
                Shell.Live.Refresh();
                Shell.Refresh();
            }
        }
        if (Data.UbisoftSessionExpired)
            Shell.Live.Status = "Ubisoft session expired — sign in again in Settings";
        if (match is null || gen != _lobbyGen) return;
        _ = Data.RefreshSelfCacheAsync(ct);
        if (LiveLookup.AutoLoadAll(Data.Preferences.LiveLookupMode))
            _ = EnrichLobbyInBackground(match, playlist ?? Shell.Live.Playlist, gen, ct);
    }

    static void ApplyScannedRanks(LiveMatch match, IReadOnlyList<string> names, IReadOnlyList<string?>? ranks)
    {
        if (ranks is null || ranks.Count == 0) return;
        Apply(match.TeamA, ScannedRanks.ForTeam(names, ranks, 0));
        Apply(match.TeamB, ScannedRanks.ForTeam(names, ranks, 1));

        static void Apply(List<LiveRow> rows, IReadOnlyList<string?> ranks)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var slug = i < ranks.Count ? ranks[i] : null;
                if (string.IsNullOrWhiteSpace(slug)) continue;
                var row = rows[i];
                if (!string.IsNullOrWhiteSpace(row.Flex) && row.Flex is not ("?" or "—" or "")) continue;
                rows[i] = new LiveRow
                {
                    Name = row.Name,
                    ProfileId = row.ProfileId,
                    Unknown = row.Unknown,
                    IsSelf = row.IsSelf,
                    Level = row.Level,
                    Flex = RankStyle.Humanize(slug),
                    FlexColor = RankStyle.ColorFor(slug),
                    Solo = row.Solo,
                    SoloColor = row.SoloColor,
                    MaxRank = row.MaxRank,
                    MaxColor = row.MaxColor,
                    MaxTip = row.MaxTip,
                    Matches = row.Matches,
                    Wr = row.Wr,
                    Kd = row.Kd,
                    Kpm = row.Kpm,
                    Hs = row.Hs,
                    Atk1 = row.Atk1,
                    Atk2 = row.Atk2,
                    Def1 = row.Def1,
                    Def2 = row.Def2,
                    Kills = row.Kills,
                    Deaths = row.Deaths,
                    Assists = row.Assists,
                    MatchKd = row.MatchKd,
                    Score = row.Score,
                    Ping = row.Ping,
                    Operator = row.Operator,
                    UbisoftBan = row.UbisoftBan,
                    ReputationBan = row.ReputationBan,
                    ReputationUrl = row.ReputationUrl,
                    KdValue = row.KdValue,
                    WrValue = row.WrValue,
                    KpmValue = row.KpmValue,
                    MatchesValue = row.MatchesValue,
                    Team = row.Team,
                };
            }
        }
    }

    async Task LoadAllPlayersAsync()
    {
        // Pad your team to five, or a missing name would push an enemy onto it.
        var your = Shell.Live.TeamA.Select(row => row.Name);
        if (!Shell.Live.FreeForAll && Shell.Live.TeamA.Count < 5) your = your.Concat(Enumerable.Repeat("?", 5 - Shell.Live.TeamA.Count));
        var names = your.Concat(Shell.Live.TeamB.Select(row => row.Name)).ToList();
        if (names.All(name => string.IsNullOrWhiteSpace(name) || name == "?")) return;
        AppLog.Write("Scan triggered (load all)");
        var previous = Data.Preferences.LiveLookupMode;
        Data.Preferences.LiveLookupMode = LiveLookup.Auto;
        try { await FillNames(names, "manual", Shell.Live.Playlist, Shell.Live.Map, Shell.Live.FreeForAll); }
        finally { Data.Preferences.LiveLookupMode = previous; }
    }

    async Task ScanPlayerAsync(LivePlayer? player)
    {
        if (player is null || string.IsNullOrWhiteSpace(player.Name) || player.Name == "?" || Shell.Live.IsSample) return;
        if (player.Scanning) return;
        player.Scanning = true;
        player.Refresh();
        AppLog.Write("Player scan: " + player.Name);
        try
        {
            var row = await Data.LookupPlayerAsync(player.Name, player.ProfileId, Shell.Live.Playlist, _life.Token, Shell.Live.Platform);
            if (row.Unknown)
            {
                // Keep the row, including a rank read from the scoreboard, and say what went wrong.
                Shell.Live.Status = Data.LookupProblem ?? "No stats found for " + player.Name + ".";
                return;
            }
            ReplaceLivePlayer(player, UiMap.Row(row));
            Shell.Live.Status = "Loaded " + row.Name + ".";
            StampLive();
        }
        catch (Exception ex)
        {
            AppLog.Write("Player scan: " + ex.Message);
            Shell.Live.Status = Friendly(ex);
        }
        finally
        {
            player.Scanning = false;
            player.Refresh();
            Shell.Live.Refresh();
        }
    }

    void ReplaceLivePlayer(LivePlayer current, LivePlayer next)
    {
        for (var i = 0; i < Shell.Live.TeamA.Count; i++)
        {
            if (!ReferenceEquals(Shell.Live.TeamA[i], current) && Shell.Live.TeamA[i].Name != current.Name) continue;
            next.ReactionChips = Shell.Live.TeamA[i].ReactionChips;
            Shell.Live.TeamA[i] = next;
            Shell.Live.TeamA = [.. Shell.Live.TeamA];
            return;
        }
        for (var i = 0; i < Shell.Live.TeamB.Count; i++)
        {
            if (!ReferenceEquals(Shell.Live.TeamB[i], current) && Shell.Live.TeamB[i].Name != current.Name) continue;
            next.ReactionChips = Shell.Live.TeamB[i].ReactionChips;
            Shell.Live.TeamB[i] = next;
            Shell.Live.TeamB = [.. Shell.Live.TeamB];
            return;
        }
    }

    async Task EnrichLobbyInBackground(LiveMatch match, string? playlist, int gen, CancellationToken ct)
    {
        try
        {
            await Data.EnrichLobbyAsync(match, playlist, next =>
            {
                if (gen != _lobbyGen) return;
                Ui(() =>
                {
                    if (gen != _lobbyGen) return;
                    UiMap.ApplyLive(Shell.Live, next);
                    StampLive();
                    Shell.Live.Refresh();
                });
            }, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLog.Write("Lobby enrich: " + ex.Message);
        }
    }

    void ShowSampleLobby()
    {
        var match = LiveMatchStartup.InitialBoard(Data.UbisoftName ?? Data.AccountName);
        UiMap.ApplyLive(Shell.Live, match);
        Shell.Live.IsSample = true;
        Shell.Live.Playlist = match.Playlist ?? "Ranked";
        Shell.Live.Map = match.Map ?? "Clubhouse";
        Shell.Live.HasMap = MapThumbnails.Key(Shell.Live.Map) is not null;
        Shell.Live.Status = LiveMatchStartup.SampleStatus;
        Shell.Live.Loading = false;
        if (Shell.Live.TeamB.Count > 0)
        {
            Shell.Live.TeamB[0].ReactionChips =
            [
                new ReactionChip { Id = "good", Emoji = "🐐", Tip = "Good tm8", Name = Shell.Live.TeamB[0].Name, ProfileId = Shell.Live.TeamB[0].ProfileId },
            ];
        }
        Shell.Live.Refresh();
    }

    internal static string Friendly(Exception ex)
    {
        var text = ex.Message ?? "";
        if (ex is OperationCanceledException or TimeoutException
            || text.Contains("HttpClient.Timeout", StringComparison.OrdinalIgnoreCase)
            || text.Contains("canceled", StringComparison.OrdinalIgnoreCase)
            || text.Contains("cancelled", StringComparison.OrdinalIgnoreCase))
            return "Lobby stats took too long. Names are shown; ranks will fill in on the next scan.";
        if (ex is ApiException api) return api.Friendly;
        return string.IsNullOrWhiteSpace(text) ? "Lobby lookup failed." : text;
    }

    readonly PresenceBackoff _presenceBackoff = new();

    async Task PresenceAsync()
    {
        if (!_presenceBackoff.ShouldPoll) return;
        try
        {
            var snap = await Data.PresenceAsync(_life.Token);
            var p = Data.Preferences;
            var inMatch = snap.Phase == "match";
            var ended = _inMatch && !inMatch;
            _inMatch = inMatch;
            _scan.ObservePresence(inMatch);
            Ui(PublishScan);
            if (p.AutoShowOnMatch && inMatch) Ui(() => ShowOverlay());
            if (ended) _ = CheckRollbacksAsync();
        }
        catch (Exception ex)
        {
            if (_presenceBackoff.NoteFailure(ex.Message))
            {
                _presence?.Change(Timeout.Infinite, Timeout.Infinite);
                AppLog.Write("Presence: Ubisoft returned 405. Presence polling stopped for this session.");
                return;
            }
            AppLog.Write("Presence: " + ex.Message);
        }
    }

    void BackToLogin()
    {
        Data.CancelTwoFactor();
        Settings.TwoFactorNeeded = false;
        Settings.TwoFactor = "";
        Settings.AccountStatus = "Enter your Ubisoft email and password, then click Login.";
        Settings.Refresh();
    }

    static string TwoFactorPrompt(string? preference) => preference switch
    {
        "Email" => "Enter your 6-digit Ubisoft 2FA code from email.",
        "GoogleAuthenticator" => "Enter your 6-digit Ubisoft 2FA code from your authenticator app.",
        _ => "Enter your 6-digit Ubisoft 2FA code.",
    };

    void AcceptSignInNotice()
    {
        Data.Preferences.SignInNoticeAccepted = true;
        Data.SavePreferences();
        Settings.NoticeNeeded = false;
        Settings.Refresh();
    }

    async Task SignInAsync()
    {
        if (Settings.NoticeNeeded) return;
        Settings.SigningIn = true;
        Settings.AccountStatus = "Signing in…";
        Settings.Refresh();
        try
        {
            await Data.SignInAsync(Settings.Email, Settings.Password, _life.Token);
            Settings.Password = "";
            var needsCode = Data.NeedsTwoFactor;
            Settings.TwoFactorNeeded = needsCode;
            Settings.TwoFactorPrompt = TwoFactorPrompt(Data.TwoFactorPreference);
            Settings.AccountStatus = needsCode
                ? Settings.TwoFactorPrompt
                : "Signed in as " + (Data.UbisoftName ?? "your account") + ".";
            if (!needsCode)
            {
                PublishAccountLabel();
                _ = StartupChecksAsync();
            }
        }
        catch (Exception ex)
        {
            Settings.AccountStatus = ex.Message;
        }
        Settings.SigningIn = false;
        Settings.Refresh();
        Shell.Refresh();
        PublishSourceNotice();
    }

    async Task TwoFactorAsync()
    {
        Settings.SigningIn = true;
        Settings.Refresh();
        try
        {
            await Data.CompleteTwoFactorAsync(Settings.TwoFactor, _life.Token);
            Settings.TwoFactor = "";
            Settings.TwoFactorNeeded = false;
            Settings.AccountStatus = "Signed in as " + (Data.UbisoftName ?? "your account") + ".";
            PublishAccountLabel();
            _ = StartupChecksAsync();
        }
        catch (Exception ex)
        {
            Settings.AccountStatus = ex.Message;
            Settings.TwoFactorNeeded = Data.NeedsTwoFactor;
        }
        Settings.SigningIn = false;
        Settings.Refresh();
        Shell.Refresh();
        PublishSourceNotice();
    }

    async Task SignOutAsync()
    {
        await Data.SignOutAsync();
        Settings.NoticeNeeded = SignInNotice.ShouldShow(Data.Preferences, Data.HasUbisoftSession);
        Settings.Email = "";
        Settings.AccountStatus = "Signed out. Local matches stay on this PC. Add an Arenyze key if you want lookups without Ubisoft.";
        PublishAccountLabel();
        Settings.Refresh();
        PublishSourceNotice();
    }

    void ApplyLook(bool save)
    {
        var look = Shell.Appearance;
        SkinTheme.Apply(look.Skin, look.Hue, look.Glow, look.Opacity);
        UiDesignTheme.Apply(look.UiDesign);
        Data.Preferences.Skin = look.Skin;
        Data.Preferences.UiDesign = look.UiDesign;
        Data.Preferences.SkinHue = look.Hue;
        Data.Preferences.SkinGlow = look.Glow;
        Data.Preferences.SkinOpacity = look.Opacity;
        Settings.Skin = look.Skin;
        Settings.SkinName = look.SkinName;
        if (save) Data.SavePreferences();
        Shell.Refresh();
        Shell.Live.Refresh();
        Settings.Refresh();
    }

    void PublishAccountLabel()
    {
        Shell.AccountName = GameProfiles.ButtonLabel(Data.AccountName, Data.SelfProfileId);
        Shell.Refresh();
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
        Shell.Live.NoPeakKey = !Data.HasArenyzeKey;
        Shell.Live.Refresh();
        Shell.Refresh();
    }

    async Task StartupChecksAsync()
    {
        await LoadLiveAsync();
        await CheckRollbacksAsync();
        await MaybeBanCheckAsync(force: false);
        Ui(PublishNotices);
    }

    async Task CheckNowAsync()
    {
        await CheckRollbacksAsync();
        await MaybeBanCheckAsync(force: true);
        Ui(PublishNotices);
    }

    async Task CheckRollbacksAsync()
    {
        if (Interlocked.Exchange(ref _noticeBusy, 1) == 1) return;
        try
        {
            var id = Data.SelfProfileId;
            if (id is null || !Data.CanLoadRemote) return;
            var header = await Data.RefreshHeaderAsync(id, _life.Token);
            _seasonLabel = SeasonNotifications.Label(header);
            var recent = await Data.MatchesAsync(id, null, null, null, _life.Token);
            var current = RollbackDetect.FromStats(header, recent, DateTimeOffset.UtcNow);
            var previous = _store.LatestSample(id);
            _store.SaveSample(id, current);
            if (previous is null) return;
            var signal = RollbackDetect.Compare(previous, current);
            if (signal is null) return;
            var finding = RollbackExplain.Explain(signal, _store.Rosters(id), []);
            finding = new RollbackFinding
            {
                Certainty = finding.Certainty,
                Headline = finding.Headline,
                Detail = finding.Detail,
                PlayerId = finding.PlayerId,
                PlayerName = finding.PlayerName,
                MatchKey = finding.MatchKey,
                MatchLabel = finding.MatchLabel,
                RpDelta = signal.RpDelta,
                SeasonLabel = current.SeasonLabel,
            };
            _store.AddRollback(id, DateTimeOffset.UtcNow, finding);
            _store.AddNotice(id, DateTimeOffset.UtcNow, SeasonNotifications.RollbackNotice(signal, finding, previous, current));
        }
        catch (Exception ex) { AppLog.Write("Rollback check: " + ex.Message); }
        finally { Interlocked.Exchange(ref _noticeBusy, 0); }
    }

    async Task MaybeBanCheckAsync(bool force)
    {
        var today = SeasonNotifications.Today(DateTime.Now);
        if (!force && !SeasonNotifications.BanCheckDue(Data.Preferences.LastBanCheckDate, DateTime.Now)) return;
        var id = Data.SelfProfileId ?? "local";
        var recent = SeasonNotifications.RecentOpponents(_store.Rosters(id), Data.SelfProfileId, DateTimeOffset.UtcNow);
        if (!Data.StatsCcFallback || !Data.HasStatsKey)
        {
            Ui(() =>
            {
                Shell.Notifications.Status = "Turn on stats.cc fallback in Settings to check the last 2 days of players for reputation.gg listings. SiegeMaster does not scrape reputation.gg.";
                Shell.Notifications.Refresh();
            });
            if (!force) return;
        }
        Ui(() =>
        {
            Shell.Notifications.Checking = true;
            Shell.Notifications.Status = "Checking recent players…";
            Shell.Notifications.Refresh();
        });
        var found = 0;
        try
        {
            foreach (var opponent in recent)
            {
                if (_life.IsCancellationRequested) return;
                if (string.IsNullOrWhiteSpace(opponent.ProfileId)) continue;
                BanInfo? bans;
                try { bans = await Data.LookupBansAsync(opponent.ProfileId, _life.Token); }
                catch (Exception) { bans = null; }
                if (bans is { ReputationListed: true })
                {
                    if (_store.AddNotice(id, DateTimeOffset.UtcNow, SeasonNotifications.BanNotice(opponent, bans, null, _seasonLabel)))
                        found++;
                }
                try { await Task.Delay(350, _life.Token); }
                catch (OperationCanceledException) { return; }
            }
            Data.Preferences.LastBanCheckDate = today;
            Data.SavePreferences();
        }
        catch (Exception ex) { AppLog.Write("Ban check: " + ex.Message); }
        Ui(() =>
        {
            Shell.Notifications.Checking = false;
            Shell.Notifications.Status = found > 0
                ? found + " new banned player" + (found == 1 ? "" : "s") + " from the last 2 days."
                : "This season's RP adjustments and recent banned players.";
            Shell.Notifications.Refresh();
        });
    }

    void ShowTab(string nav)
    {
        if (nav == MainViewState.Notifications && Shell.Nav != MainViewState.Notifications)
            _previousNav = Shell.Nav;
        Shell.Nav = nav;
        if (nav == MainViewState.Notifications)
        {
            var id = Data.SelfProfileId ?? "local";
            _store.MarkNoticesSeen(id);
        }
        PublishNotices();
        Shell.Refresh();
    }

    Task LoadSeasonStatsAsync() => _account.LoadSeasonAsync(_life.Token);

    void ShowPatchNotes()
    {
        var id = Data.SelfProfileId ?? "local";
        PatchNotes.ApplyLaunch(_store, Data.Preferences, id, AppUpdates.AssemblyVersion);
        PublishNotices();
    }

    void PublishNotices()
    {
        var id = Data.SelfProfileId ?? "local";
        var rows = _store.Notices(id, _seasonLabel);
        Shell.Notifications.Items = rows.Select(row =>
        {
            var notice = row.Notice;
            var match = string.IsNullOrWhiteSpace(notice.Map) && string.IsNullOrWhiteSpace(notice.Playlist)
                ? ""
                : SeasonNotifications.MatchLine(new StoredRoster
                {
                    Map = notice.Map,
                    Playlist = notice.Playlist,
                    PlayedAt = notice.PlayedAt,
                    Players = string.IsNullOrWhiteSpace(notice.Side) ? [] : [new RosterPlayer { Name = notice.PlayerName, Team = notice.Side == "Enemy team" ? 1 : 0 }, new RosterPlayer { Self = true, Team = 0 }],
                }, string.IsNullOrWhiteSpace(notice.Side) ? null : new RosterPlayer { Name = notice.PlayerName, Team = notice.Side == "Enemy team" ? 1 : 0 });
            if (!string.IsNullOrWhiteSpace(notice.Side) && !string.IsNullOrWhiteSpace(match) && !match.Contains(notice.Side, StringComparison.Ordinal))
                match = notice.Map + (string.IsNullOrWhiteSpace(notice.Playlist) ? "" : " · " + notice.Playlist) + " · " + notice.Side + " · " + (notice.PlayedAt?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? "");
            return new NoticeItem
            {
                Title = string.IsNullOrWhiteSpace(notice.PlayerName) ? notice.Headline : notice.PlayerName,
                PlayerName = string.IsNullOrWhiteSpace(notice.PlayerName) ? notice.Headline : notice.PlayerName,
                CanOpenPlayer = !string.IsNullOrWhiteSpace(notice.ReputationUrl) && notice.ReputationUrl.Contains("reputation.gg", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(notice.PlayerName),
                ReputationUrl = notice.ReputationUrl,
                MatchLine = notice.Kind is "patch" or "update"
                    ? notice.Map
                    : string.IsNullOrWhiteSpace(notice.Side)
                    ? (string.IsNullOrWhiteSpace(notice.Map) ? "" : notice.Map + (string.IsNullOrWhiteSpace(notice.Playlist) ? "" : " · " + notice.Playlist) + " · " + (notice.PlayedAt?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? row.At.ToLocalTime().ToString("MMM d, yyyy h:mm tt")))
                    : notice.Map + (string.IsNullOrWhiteSpace(notice.Playlist) ? "" : " · " + notice.Playlist) + " · " + notice.Side + " · " + (notice.PlayedAt?.ToLocalTime().ToString("MMM d, yyyy h:mm tt") ?? ""),
                RpText = SeasonNotifications.RpText(notice.RpDelta),
                When = row.At.ToLocalTime().ToString("MMM d, yyyy h:mm tt"),
                Season = string.IsNullOrWhiteSpace(notice.SeasonLabel) ? "This season" : notice.SeasonLabel,
                Badge = notice.Badge,
            };
        }).ToList();
        Shell.HasUnreadNotifications = _store.UnreadNotices(id) > 0;
        if (!Shell.Notifications.Checking && string.IsNullOrWhiteSpace(Shell.Notifications.Status))
            Shell.Notifications.Status = "This season's RP adjustments and recent banned players.";
        Shell.Notifications.Refresh();
        Shell.Refresh();
    }

    void OpenNoticePlayer(NoticeItem? item)
    {
        if (item is null || !item.CanOpenPlayer) return;
        OpenHttps(item.ReputationUrl);
    }

    void StampLive()
    {
        _account.MarkSelf();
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
        Shell.Live.Refresh();
    }

    public void ClearReactions(string? name, string? profileId)
    {
        if (!PlayerLinks.IsKnown(name)) return;
        _notes.Clear(profileId, name);
        StampLive();
        Shell.Live.Refresh();
    }

    void RemoveReaction(ReactionChip? chip)
    {
        if (chip is null || string.IsNullOrWhiteSpace(chip.Id)) return;
        if (_notes.Has(chip.ProfileId, chip.Name, chip.Id))
            ToggleReaction(chip.Name, chip.ProfileId, chip.Id);
    }

    public void OpenStatsLink(string? url) => OpenStats(url);

    public void OpenReputationLink(string? url) => OpenHttps(url);

    public async Task OpenPlayerStatsAsync(LivePlayer player)
    {
        var id = await EnsureProfileIdAsync(player);
        if (id is null)
        {
            CopyName(player.Name);
            Shell.Live.Status = "No Ubisoft ID for " + player.Name + ". Username copied. Opening stats.cc search.";
            Shell.Live.Refresh();
        }
        OpenStats(PlayerLinkOpen.Stats(player.Name, id));
    }

    public async Task OpenPlayerReputationAsync(LivePlayer player)
    {
        var id = await EnsureProfileIdAsync(player);
        if (id is null)
        {
            CopyName(player.Name);
            Shell.Live.Status = "No Ubisoft ID for " + player.Name + ". Username copied. Opening reputation.gg.";
            Shell.Live.Refresh();
        }
        OpenHttps(PlayerLinkOpen.Reputation(player.Name, id));
    }

    async Task<string?> EnsureProfileIdAsync(LivePlayer player)
    {
        var known = PlayerLinks.KnownProfileId(player.ProfileId);
        if (known is not null) return known;
        if (!PlayerLinks.IsKnown(player.Name) || Shell.Live.IsSample) return null;
        try
        {
            var resolved = await Data.ResolveProfileIdAsync(player.Name, _life.Token, Shell.Live.Platform);
            if (PlayerLinks.KnownProfileId(resolved) is string id)
            {
                player.ProfileId = id;
                Shell.Live.Refresh();
                return id;
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Profile id: " + ex.Message);
        }
        return null;
    }

    public async void CopyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var text = name.Trim();
        var clipboard = Main?.Clipboard ?? Overlay.Clipboard;
        if (clipboard is null) return;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                await clipboard.SetTextAsync(text);
                return;
            }
            catch (Exception ex)
            {
                AppLog.Write("Copy: " + ex.Message);
                try { await Task.Delay(40); }
                catch (Exception) { return; }
            }
        }
    }

    async Task CheckUpdateAsync()
    {
        SaveSettings();
        await _updates.CheckAsync(quiet: false);
    }

    void RememberUpdateNotice()
    {
        if (!_updates.NoticeVisible || string.IsNullOrWhiteSpace(_updates.Latest)) return;
        var id = Data.SelfProfileId ?? "local";
        var added = _store.AddNotice(id, DateTimeOffset.UtcNow, SeasonNotifications.UpdateNotice(_updates.Latest));
        added |= _store.AddNotice(id, DateTimeOffset.UtcNow, PatchNotes.Notice(_updates.Latest, _updates.Notes));
        if (added)
            PublishNotices();
        else
            Shell.HasUnreadNotifications = _store.UnreadNotices(id) > 0;
        Shell.Refresh();
    }

    void PublishUpdate()
    {
        Ui(() =>
        {
            Shell.UpdateNotice = _updates.Notice;
            Shell.UpdateNoticeVisible = _updates.NoticeVisible;
            RememberUpdateNotice();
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

    public void ToggleMain()
    {
        if (Main is null) return;
        if (CaptureSafeWindow.IsShown(Main)) CaptureSafeWindow.Hide(Main);
        else ShowMain();
    }

    public void ShowMain()
    {
        if (Main is null) return;
        CaptureSafeWindow.Show(Main);
        if (Main.WindowState == WindowState.Minimized) Main.WindowState = WindowState.Normal;
        Main.Activate();
    }

    public void ToggleOverlay()
    {
        if (CaptureSafeWindow.IsShown(Overlay)) HideOverlay();
        else ShowOverlay();
    }

    void HoldOverlay(bool down)
    {
        if (down) ShowOverlay();
        else if (!Shell.Live.OverlayUnlocked) HideOverlay();
    }

    void ShowOverlay()
    {
        Overlay.Topmost = true;
        var p = Data.Preferences;
        Overlay.Place(p.OverlayX, p.OverlayY);
        CaptureSafeWindow.Show(Overlay);
        Overlay.KeepAbove();
    }

    void HideOverlay()
    {
        if (Shell.Live.OverlayUnlocked) SetOverlayUnlocked(false);
        CaptureSafeWindow.Hide(Overlay);
    }

    /// <summary>Unlocked, the overlay takes clicks so it can be dragged. Locked, every click goes to the game.</summary>
    void SetOverlayUnlocked(bool unlocked)
    {
        Shell.Live.OverlayUnlocked = unlocked;
        Overlay.SetClickThrough(!unlocked);
        if (unlocked) ShowOverlay();
        else SaveOverlaySpot();
        Shell.Live.Refresh();
    }

    void ToggleMinimap()
    {
        if (CaptureSafeWindow.IsShown(Minimap)) HideMinimap();
        else ShowMinimap();
    }

    void ShowMinimap()
    {
        Minimap.Topmost = true;
        Minimap.Place(Data.Preferences.MinimapX, Data.Preferences.MinimapY);
        CaptureSafeWindow.Show(Minimap);
        Minimap.KeepAbove();
        Shell.Plan.MinimapShown = true;
        Shell.Plan.Refresh();
    }

    void HideMinimap()
    {
        if (Shell.Plan.MinimapUnlocked) SetMinimapUnlocked(false);
        CaptureSafeWindow.Hide(Minimap);
        Shell.Plan.MinimapShown = false;
        Shell.Plan.Refresh();
    }

    void SetMinimapUnlocked(bool unlocked)
    {
        Shell.Plan.MinimapUnlocked = unlocked;
        Minimap.SetClickThrough(!unlocked);
        if (unlocked) ShowMinimap();
        else SaveMinimapSpot();
        Shell.Plan.Refresh();
    }

    void SaveMinimapSpot()
    {
        if (!CaptureSafeWindow.IsShown(Minimap)) return;
        Data.Preferences.MinimapX = Minimap.Position.X;
        Data.Preferences.MinimapY = Minimap.Position.Y;
        Data.SavePreferences();
    }

    void SaveOverlaySpot()
    {
        if (!CaptureSafeWindow.IsShown(Overlay)) return;
        Data.Preferences.OverlayX = Overlay.Position.X;
        Data.Preferences.OverlayY = Overlay.Position.Y;
        Data.SavePreferences();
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
        // While a hotkey is being chosen, Space, Enter, Alt+F4 and the rest must not work the window.
        void Swallow(object? _, Avalonia.Input.KeyEventArgs e) => e.Handled |= Settings.Recording.Length > 0;
        window.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, Swallow, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        window.AddHandler(Avalonia.Input.InputElement.KeyUpEvent, Swallow, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Save as things change. Waiting for the window to close lost them on Exit, an update or a shutdown.
        void SaveSoon() => Avalonia.Threading.Dispatcher.UIThread.Post(() => SaveSettings(token: false));
        window.AddHandler(Avalonia.Controls.Primitives.ToggleButton.IsCheckedChangedEvent, (_, _) => SaveSoon());
        window.AddHandler(Avalonia.Input.InputElement.PointerReleasedEvent, (_, _) => SaveSoon(), handledEventsToo: true);
        window.Deactivated += (_, _) => SaveSoon();
        window.Closed += (_, _) =>
        {
            StopRecording();
            SaveSettings();
            if (ReferenceEquals(_settings, window)) _settings = null;
        };
        _settings = window;
        window.Show();
    }

    /// <summary>Starts choosing a hotkey, or calls it off when its button is clicked again.</summary>
    void RecordHotkey(string which)
    {
        // A combo with a left click in it also lands on the button it was pressed over.
        if (DateTime.UtcNow - _recordedAt < TimeSpan.FromMilliseconds(300)) return;
        var again = Settings.Recording == which;
        StopRecording();
        if (again) return;
        Settings.Recording = which;
        Settings.Refresh();
        _hotkeys.Record(() => _settings is { IsActive: true }, chord =>
        {
            Settings.Recording = "";
            if (chord is { } picked)
            {
                _recordedAt = DateTime.UtcNow;
                if (which == "main") Settings.MainHotkey = picked.Canonical;
                else if (which == "minimap") Settings.MinimapHotkey = picked.Canonical;
                else if (which == "floor") Settings.MinimapFloorHotkey = picked.Canonical;
                else
                {
                    Settings.ScoreboardHotkey = picked.Canonical;
                    Settings.ScoreboardEnabled = true;
                }
                SaveSettings(token: false);
            }
            Settings.Refresh();
        });
    }

    void StopRecording()
    {
        _hotkeys.StopRecording();
        Settings.Recording = "";
        Settings.Refresh();
    }

    public void Exit()
    {
        SaveSettings();
        _updates.ApplyOnExitIfReady();
        Shell.ExitRequested = true;
        Overlay.Close();
        Minimap.Close();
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
        hard(Friendly(ex));
    }

    static void OpenUbisoftAccount()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://account.ubisoft.com") { UseShellExecute = true });
        }
        catch (Exception ex) { AppLog.Write("Link: " + ex.Message); }
    }

    static void OpenCode()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SignInNotice.CodeUrl) { UseShellExecute = true });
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
        if (!uri.AbsolutePath.Equals("/siege", StringComparison.OrdinalIgnoreCase)
            && !uri.AbsolutePath.StartsWith("/siege/", StringComparison.OrdinalIgnoreCase)) return;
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
        _lobbyCts?.Cancel();
        _presence?.Dispose();
        _updateTimer?.Dispose();
        _hotkeys.Dispose();
        _watch.Dispose();
        _tabs.Dispose();
        _plan.Dispose();
        _store.Dispose();
    }
}
