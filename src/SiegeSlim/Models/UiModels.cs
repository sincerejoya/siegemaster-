using System.Windows.Input;
using SiegeSlim;
using SiegeSlim.Core;

namespace SiegeSlim.Models;

public sealed class ShellModel : UiObject
{
    public string AccountName { get; set; } = "Account";
    public bool ExitRequested { get; set; }
    public LiveModel Live { get; } = new();
    public PlanModel Plan { get; } = new();
    public NotificationsModel Notifications { get; } = new();
    public SeasonStatsModel Season { get; } = new();
    public string Nav { get; set; } = "season";
    public bool IsHomeView => MainViewState.IsHome(Nav);
    public bool IsLiveMatchView => MainViewState.IsLive(Nav);
    public bool IsPlanView => MainViewState.IsPlan(Nav);
    public bool IsNotificationsView => MainViewState.IsNotifications(Nav);
    public bool IsSettingsView => false;
    public bool ShowLive => IsLiveMatchView;
    public bool ShowNotifications => IsNotificationsView;
    public bool ShowSeason => IsHomeView;
    public bool HasUnreadNotifications { get; set; }
    public ICommand ShowSettingsCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowLiveCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowPlanCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowNotificationsCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowSeasonCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenNoticePlayerCommand { get; set; } = RelayCommand.Noop;
    public ICommand RemoveReactionCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleOverlayCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowAppearanceCommand { get; set; } = RelayCommand.Noop;
    public AppearanceModel Appearance { get; } = new();
    public string AppearanceTip => "Appearance · " + Appearance.SkinName;
    public string UpdateNotice { get; set; } = "";
    public bool UpdateNoticeVisible { get; set; }
    public string SourceNotice { get; set; } = "";
    public bool SourceNoticeVisible { get; set; }
    public ICommand OpenLoginCommand { get; set; } = RelayCommand.Noop;
    public ICommand ApplyUpdateCommand { get; set; } = RelayCommand.Noop;
    public ICommand DismissUpdateCommand { get; set; } = RelayCommand.Noop;
}

public sealed class LiveModel : UiObject
{
    public string Playlist { get; set; } = "Quick Match";
    public string Map { get; set; } = "";
    public bool HasMap { get; set; }
    public bool FreeForAll { get; set; }
    public bool ShowTeams => !FreeForAll;
    public List<LivePlayer> Lobby => TeamA.Concat(TeamB).ToList();
    public int TeamACount => TeamA.Count(p => !string.IsNullOrWhiteSpace(p.Name) && p.Name != "?");
    public int TeamBCount => TeamB.Count(p => !string.IsNullOrWhiteSpace(p.Name) && p.Name != "?");
    public int LobbyCount => Lobby.Count(p => !string.IsNullOrWhiteSpace(p.Name) && p.Name != "?");
    public string TeamACountLabel => Players(TeamACount);
    public string TeamBCountLabel => Players(TeamBCount);
    public string LobbyCountLabel => Players(LobbyCount);
    static string Players(int count) => count + (count == 1 ? " player" : " players");
    public bool OverlayUnlocked { get; set; }
    public ICommand LockOverlayCommand { get; set; } = RelayCommand.Noop;
    public string ModeBadge =>
        string.IsNullOrWhiteSpace(Playlist) && string.IsNullOrWhiteSpace(Map) ? ""
        : string.IsNullOrWhiteSpace(Map) ? Playlist
        : string.IsNullOrWhiteSpace(Playlist) ? Map
        : Playlist + " · " + Map;
    public string StatsMode { get; set; } = "lifetime";
    public string StatusLabel { get; set; } = "Ready";
    public string MatchNote { get; set; } = "";
    public bool HasMatchNote => !string.IsNullOrWhiteSpace(MatchNote);
    public bool Lightweight { get; set; }
    public string Platform { get; set; } = "pc";
    public bool ShowLifetime => !Lightweight && (string.Equals(StatsMode, "lifetime", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(StatsMode));
    public bool ShowMatch => !Lightweight && string.Equals(StatsMode, "match", StringComparison.OrdinalIgnoreCase);
    public bool ShowLight => Lightweight || string.Equals(StatsMode, "lightweight", StringComparison.OrdinalIgnoreCase);
    public bool AutoScan { get; set; } = true;
    public string AutoScanLabel => AutoScan ? "Auto-scan on" : "Auto-scan off";
    public string ScanStatus { get; set; } = "Ready";
    public string Status { get; set; } = "Press Tab once in a match.";
    public bool Loading { get; set; }
    public bool IsSample { get; set; }
    public ICommand ScanCommand { get; set; } = RelayCommand.Noop;
    public ICommand SetStatsModeCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleAutoScanCommand { get; set; } = RelayCommand.Noop;
    public ICommand ArmTabCommand { get; set; } = RelayCommand.Noop;
    public ICommand LoadAllCommand { get; set; } = RelayCommand.Noop;
    public ICommand ScanPlayerCommand { get; set; } = RelayCommand.Noop;
    public bool ClickToScan { get; set; } = true;
    public bool Armed { get; set; }
    public string ArmScanLabel { get; set; } = "Arm next scan";
    public bool ShowLoadAll => ClickToScan && !IsSample;
    public bool NoPeakKey { get; set; }
    /// <summary>Says so when Max cannot reach past seasons, so nobody takes it for a lifetime rank.</summary>
    public bool ShowPeakNotice => NoPeakKey && ShowLifetime && !IsSample;
    public List<LivePlayer> TeamA { get; set; } = [];
    public List<LivePlayer> TeamB { get; set; } = [];
    public TeamAverages AverageA => new(TeamA);
    public TeamAverages AverageB => new(TeamB);
    public bool ShowStats => ShowLifetime;
    public bool ShowMiddle => !FreeForAll && !ShowMatch;
    public List<RoundMarkVm> Rounds { get; set; } = [];
}

/// <summary>Averages over the rows on screen, so they follow every player that gets looked up.</summary>
public sealed class TeamAverages(IReadOnlyList<LivePlayer> rows)
{
    public string Kd => Mean(rows, row => row.Kd, "0.00");
    public string Wr => Mean(rows, row => row.WinRate, "0", "%");
    public string Kpm => Mean(rows, row => row.Kpm, "0.00");
    public string Hs => Mean(rows, row => row.Hs, "0", "%");
    public string Matches => Mean(rows, row => row.Matches, "0");

    static string Mean(IReadOnlyList<LivePlayer> rows, Func<LivePlayer, string> pick, string format, string suffix = "")
    {
        var values = new List<double>();
        foreach (var row in rows)
            if (double.TryParse((pick(row) ?? "").TrimEnd('%'), System.Globalization.NumberStyles.Float | System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture, out var value))
                values.Add(value);
        return values.Count == 0 ? "—" : values.Average().ToString(format, System.Globalization.CultureInfo.InvariantCulture) + suffix;
    }
}

public sealed class LivePlayer : UiObject
{
    public string Name { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public bool IsSelf { get; set; }
    public string Url { get; set; } = "";
    public string Flex { get; set; } = "";
    public string FlexColor { get; set; } = "#8b8d93";
    public string FlexTip { get; set; } = "";
    public string Solo { get; set; } = "";
    public string SoloColor { get; set; } = "#8b8d93";
    public string SoloTip { get; set; } = "";
    public string Level { get; set; } = "";
    public string Matches { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Kd { get; set; } = "";
    public string Kpm { get; set; } = "";
    public string Hs { get; set; } = "";
    public string KdColor { get; set; } = "#F8FAFC";
    public string WrColor { get; set; } = "#F8FAFC";
    public string Atk { get; set; } = "";
    public string Def { get; set; } = "";
    public string Max { get; set; } = "";
    public string MaxColor { get; set; } = "#8b8d93";
    public string MaxTip { get; set; } = "Lifetime peak rank and RP";
    public string Ban { get; set; } = "";
    public string Kills { get; set; } = "";
    public string Deaths { get; set; } = "";
    public string Assists { get; set; } = "";
    public string MatchKd { get; set; } = "";
    public string Score { get; set; } = "";
    public string Ping { get; set; } = "";
    public string Operator { get; set; } = "";
    public bool Hidden { get; set; }
    public bool CanOpenStats => PlayerLinks.IsKnown(Name);
    public bool CanOpenReputation => PlayerLinks.IsKnown(Name);
    public string StatsUrl => PlayerLinks.Stats(Name, ProfileId) ?? "";
    public string ReputationUrl => PlayerLinks.Reputation(Name, ProfileId) ?? "";
    public string Reactions { get; set; } = "";
    public string ReactionTip { get; set; } = "";
    public List<ReactionChip> ReactionChips { get; set; } = [];
    public bool HasReactions => ReactionChips.Count > 0;
    public string NameBadge { get; set; } = "";
    public string NameTip { get; set; } = "";
    public bool HasNameBadge => !string.IsNullOrWhiteSpace(NameBadge);
    public bool Scanning { get; set; }
    public bool AllowScan { get; set; } = true;
    public bool Loaded => Has(Level) || Has(Matches) || Has(Kd);
    public bool ShowScanButton => AllowScan && !Loaded && !string.IsNullOrWhiteSpace(Name) && Name != "?";
    public bool CanScan => !Scanning;
    public string ScanLabel => Scanning ? "Loading…" : "Look up";
    static bool Has(string? value) => !string.IsNullOrWhiteSpace(value) && value is not ("—" or "?");
}

public sealed class SeasonStatsModel : UiObject
{
    public string Status { get; set; } = "Sign in with Ubisoft to load your current season.";
    public string Name { get; set; } = "Your account";
    public string Season { get; set; } = "This season";
    public string Level { get; set; } = "—";
    public string Flex { get; set; } = "—";
    public string FlexColor { get; set; } = "#8b8d93";
    public string FlexTip { get; set; } = "Flex rank unavailable";
    public string FlexRp { get; set; } = "";
    public string Solo { get; set; } = "—";
    public string SoloColor { get; set; } = "#8b8d93";
    public string SoloTip { get; set; } = "Solo/Duo rank unavailable";
    public string SoloRp { get; set; } = "";
    public string Peak { get; set; } = "—";
    public string PeakColor { get; set; } = "#8b8d93";
    public string PeakTip { get; set; } = "Lifetime peak rank and RP";
    public string PeakLabel { get; set; } = "LIFETIME PEAK";
    public string PeakRp { get; set; } = "";
    public string Matches { get; set; } = "—";
    public string Record { get; set; } = "—";
    public string WinRate { get; set; } = "—";
    public string Kd { get; set; } = "—";
    public string Kpm { get; set; } = "—";
    public string Hs { get; set; } = "—";
    public string WrColor { get; set; } = StatTone.Neutral;
    public string KdColor { get; set; } = StatTone.Neutral;
}

public sealed class NotificationsModel : UiObject
{
    public string Status { get; set; } = "Updates, this season's RP adjustments, and recent banned players.";
    public bool Checking { get; set; }
    public string CheckLabel => Checking ? "Checking…" : "Check now";
    public bool Empty => Items.Count == 0;
    public List<NoticeItem> Items { get; set; } = [];
    public ICommand CheckNowCommand { get; set; } = RelayCommand.Noop;
}

public sealed class NoticeItem
{
    public string Title { get; set; } = "";
    public string PlayerName { get; set; } = "";
    public bool CanOpenPlayer { get; set; }
    public string ReputationUrl { get; set; } = "";
    public string MatchLine { get; set; } = "";
    public bool HasMatchLine => !string.IsNullOrWhiteSpace(MatchLine);
    public string RpText { get; set; } = "";
    public bool HasRp => !string.IsNullOrWhiteSpace(RpText);
    public string When { get; set; } = "";
    public string Season { get; set; } = "";
    public string Badge { get; set; } = "";
    public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);
}

public sealed class ReactionChip
{
    public string Id { get; set; } = "";
    public string Emoji { get; set; } = "";
    public string Tip { get; set; } = "";
    public string Name { get; set; } = "";
    public string ProfileId { get; set; } = "";
}

public sealed class RoundMarkVm
{
    public string Text { get; set; } = "";
    public string Color { get; set; } = "#3dcc7a";
}

public sealed class AppearanceModel : UiObject
{
    bool _quiet;
    string _skin = "tactical";
    string _design = UiDesigns.TacticalGlass;
    double _hue = 199;
    double _glow = 62;
    double _opacity = SkinTheme.GlassOpacity;

    public AppearanceModel()
    {
        SetDesignCommand = new RelayCommand(p =>
        {
            _design = UiDesigns.Normalize(p as string);
            Notify();
        });
        SetSkinCommand = new RelayCommand(p =>
        {
            _skin = SkinTheme.Normalize(p as string);
            var defaults = SkinTheme.DefaultFor(_skin);
            _hue = defaults.Hue;
            _glow = defaults.Glow;
            Notify();
        });
        PresetCommand = new RelayCommand(p =>
        {
            if (double.TryParse(p as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hue))
                _hue = ((hue % 360) + 360) % 360;
            Notify();
        });
        ResetCommand = new RelayCommand(_ =>
        {
            var defaults = SkinTheme.DefaultFor(_skin);
            _hue = defaults.Hue;
            _glow = defaults.Glow;
            _opacity = defaults.Opacity;
            Notify();
        });
    }

    public string Skin
    {
        get => _skin;
        set
        {
            _skin = SkinTheme.Normalize(value);
            if (_quiet) Refresh();
            else Notify();
        }
    }

    public string UiDesign
    {
        get => _design;
        set
        {
            _design = UiDesigns.Normalize(value);
            if (_quiet) Refresh();
            else Notify();
        }
    }

    public double Hue
    {
        get => _hue;
        set
        {
            var next = Math.Clamp(value, 0, 360);
            if (Math.Abs(next - _hue) < 0.05) return;
            _hue = next;
            if (_quiet) Refresh();
            else Notify();
        }
    }

    public double Glow
    {
        get => _glow;
        set
        {
            var next = Math.Clamp(value, 0, 100);
            if (Math.Abs(next - _glow) < 0.05) return;
            _glow = next;
            if (_quiet) Refresh();
            else Notify();
        }
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            var next = UiDesigns.ClampOpacity(value);
            if (Math.Abs(next - _opacity) < 0.05) return;
            _opacity = next;
            if (_quiet) Refresh();
            else Notify();
        }
    }

    public string SkinName => SkinTheme.DisplayName(_skin);
    public string DesignName => UiDesigns.DisplayName(_design);
    public string HueText => $"{_hue:0}°";
    public string GlowText => $"{_glow:0}%";
    public string OpacityText => $"{_opacity:0}%";
    public bool DesignEsports => _design == UiDesigns.EsportsBroadcast;
    public bool DesignStealth => _design == UiDesigns.MinimalStealth;
    public string TeamALabel => "YOUR TEAM";
    public string TeamBLabel => "ENEMY TEAM";
    public string ArmScanLabel => "Arm next scan";
    public ICommand SetDesignCommand { get; }
    public ICommand SetSkinCommand { get; }
    public ICommand PresetCommand { get; }
    public ICommand ResetCommand { get; }
    public Action? Changed;

    public void Load(string? skin, double hue, double glow, double opacity = -1, string? design = null)
    {
        _quiet = true;
        _skin = SkinTheme.Normalize(skin);
        _design = UiDesigns.Normalize(design);
        var defaults = SkinTheme.DefaultFor(_skin);
        _hue = hue < 0 ? defaults.Hue : Math.Clamp(hue, 0, 360);
        _glow = glow < 0 ? defaults.Glow : Math.Clamp(glow, 0, 100);
        _opacity = opacity < 0 ? UiDesigns.ClampOpacity(defaults.Opacity) : UiDesigns.ClampOpacity(opacity);
        _quiet = false;
        Refresh();
    }

    void Notify()
    {
        Changed?.Invoke();
        Refresh();
    }
}

public sealed class SettingsModel : UiObject
{
    public string Section { get; set; } = "Account";
    public string Skin { get; set; } = "tactical";
    public string SkinName { get; set; } = "Tactical Carbon";
    public AppearanceModel Appearance { get; set; } = new();
    public string Version { get; set; } = "";
    public string MainHotkey { get; set; } = "Alt+X";
    public string ScoreboardHotkey { get; set; } = "`";
    public string MinimapHotkey { get; set; } = "F7";
    public string MinimapFloorHotkey { get; set; } = "";
    public string MinimapHotkeyText => HotkeyService.Label(MinimapHotkey);
    public string MinimapFloorHotkeyText => HotkeyService.Label(MinimapFloorHotkey);
    public string MinimapRecordText => Recording == "minimap" ? Listening : "Change";
    public string MinimapFloorRecordText => Recording == "floor" ? Listening : "Change";
    public ICommand RecordMinimapCommand { get; set; } = RelayCommand.Noop;
    public ICommand RecordMinimapFloorCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleMinimapCommand { get; set; } = RelayCommand.Noop;
    public ICommand MoveMinimapCommand { get; set; } = RelayCommand.Noop;
    public Action? MinimapChanged { get; set; }
    double _minimapScale = 1;
    double _minimapOpacity = 85;
    public double MinimapScale
    {
        get => _minimapScale;
        set { if (Set(ref _minimapScale, Math.Clamp(value, 0.7, 2))) MinimapChanged?.Invoke(); }
    }
    public double MinimapOpacity
    {
        get => _minimapOpacity;
        set { if (Set(ref _minimapOpacity, Math.Clamp(value, 20, 100))) MinimapChanged?.Invoke(); }
    }
    /// <summary>Which hotkey is being chosen: "main", "overlay", "minimap", "floor" or nothing.</summary>
    public string Recording { get; set; } = "";
    public string MainHotkeyText => HotkeyService.Label(MainHotkey);
    public string ScoreboardHotkeyText => HotkeyService.Label(ScoreboardHotkey);
    public string MainRecordText => Recording == "main" ? Listening : "Change";
    public string OverlayRecordText => Recording == "overlay" ? Listening : "Change";
    const string Listening = "Press it now (click to cancel)";
    public bool ScoreboardHold { get; set; } = true;
    public bool ScoreboardEnabled { get; set; } = true;
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string TwoFactor { get; set; } = "";
    public bool TwoFactorNeeded { get; set; }
    public bool NoticeNeeded { get; set; }
    public IReadOnlyList<string> NoticeLines => SignInNotice.Lines;
    public bool ShowCredentials => !TwoFactorNeeded && !NoticeNeeded;
    public bool SigningIn { get; set; }
    public string LoginLabel => SigningIn ? "Signing in…" : "Login";
    public string TwoFactorPrompt { get; set; } = "Enter your 6-digit Ubisoft 2FA code";
    public string ApiKey { get; set; } = "";
    public string ArenyzeKey { get; set; } = "";
    public bool StatsCcFallback { get; set; }
    public bool ReduceMotion { get; set; }
    public bool Lightweight { get; set; }
    public string AccountStatus { get; set; } = "Not signed in.";
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool OpenOverlayOnGameLaunch { get; set; }
    public bool StreamerMode { get; set; }
    public bool AutoScanOnMatch { get; set; } = true;
    public string LiveLookupMode { get; set; } = "click";
    public bool ClickToScanLookup
    {
        get => !string.Equals(LiveLookupMode, "auto", StringComparison.OrdinalIgnoreCase);
        set => LiveLookupMode = value ? "click" : "auto";
    }
    public bool AutoLoadAllLookup
    {
        get => string.Equals(LiveLookupMode, "auto", StringComparison.OrdinalIgnoreCase);
        set { if (value) LiveLookupMode = "auto"; }
    }
    public bool AutoShowOnMatch { get; set; }
    public string UpdateRepository { get; set; } = "";
    public string UpdateFeedUrl { get; set; } = "";
    public string UpdateToken { get; set; } = "";
    public string UpdateTokenHint { get; set; } = "Optional. A public repository does not need a token.";
    public string LatestVersion { get; set; } = "—";
    public string ReleaseNotes { get; set; } = "—";
    public bool BetaChannel { get; set; }
    public bool CanApplyUpdate { get; set; }
    public string UpdateStatus { get; set; } = "No feed is set. A packaged build uses the GitHub repository it was built from.";
    public Action? Edited { get; set; }
    public Action? OverlayChanged { get; set; }
    double _overlayScale = 1;
    double _overlayBackdrop = 80;
    public double OverlayScale
    {
        get => _overlayScale;
        set { if (Set(ref _overlayScale, Math.Clamp(value, 0.8, 1.6))) OverlayChanged?.Invoke(); }
    }
    public double OverlayBackdrop
    {
        get => _overlayBackdrop;
        set { if (Set(ref _overlayBackdrop, Math.Clamp(value, 0, 100))) OverlayChanged?.Invoke(); }
    }
    public ICommand MoveOverlayCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowSectionCommand { get; }
    public ICommand SaveAccountCommand { get; set; } = RelayCommand.Noop;
    public ICommand SaveArenyzeCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenArenyzeCommand { get; set; } = RelayCommand.Noop;
    public ICommand AcceptNoticeCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenCodeCommand { get; set; } = RelayCommand.Noop;
    public ICommand SignInCommand { get; set; } = RelayCommand.Noop;
    public ICommand TwoFactorCommand { get; set; } = RelayCommand.Noop;
    public ICommand BackLoginCommand { get; set; } = RelayCommand.Noop;
    public ICommand SignOutCommand { get; set; } = RelayCommand.Noop;
    public ICommand CheckUpdateCommand { get; set; } = RelayCommand.Noop;
    public ICommand ApplyUpdateCommand { get; set; } = RelayCommand.Noop;
    public ICommand RecordMainCommand { get; set; } = RelayCommand.Noop;
    public ICommand RecordScoreCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenUbisoftCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleOverlayCommand { get; set; } = RelayCommand.Noop;

    public bool ShowAccount => Section == "Account";
    public bool ShowAppearance => Section is "Appearance" or "General";
    public bool ShowLive => Section is "Live" or "Hotkeys" or "Scoreboard";
    public bool ShowUpdates => Section is "Updates" or "Advanced";

    public SettingsModel()
    {
        ShowSectionCommand = new RelayCommand(p =>
        {
            Section = p as string ?? "Account";
            Refresh();
        });
    }

    public void Touch() => Edited?.Invoke();
}
