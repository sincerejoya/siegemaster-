using System.Windows.Input;
using SiegeSlim;
using SiegeSlim.Core;

namespace SiegeSlim.Models;

public sealed class AccountPickVm
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "Siege profile on this PC";
    public string Detail { get; set; } = "";
    public bool Selected { get; set; }
    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);
    public string Mark => Selected ? "●" : "○";
    public string MarkColor => Selected ? "#e0c48a" : "#6d6f78";
}

public sealed class AccountSetupModel : UiObject
{
    public bool Open { get; set; }
    public string Username { get; set; } = "";
    public string Status { get; set; } = "Sign in to Ubisoft Connect in Settings for live stats, or add a free Arenyze API key.";
    public string PresenceStatus { get; set; } = "Not signed in. Live presence is off.";
    public string ProfilesRoot { get; set; } = "";
    public string EmptyDetected { get; set; } = "No Rainbow Six profile folders were found under Documents\\My Games\\Rainbow Six - Siege.";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string TwoFactor { get; set; } = "";
    public bool TwoFactorNeeded { get; set; }
    public bool ShowCredentials => !TwoFactorNeeded;
    public bool SigningIn { get; set; }
    public string LoginLabel => SigningIn ? "Signing in…" : "Login";
    public string TwoFactorPrompt { get; set; } = "Enter your 6-digit Ubisoft 2FA code";
    public List<AccountPickVm> Detected { get; set; } = [];
    public bool HasDetected => Detected.Count > 0;
    public bool NoDetected => Detected.Count == 0;
    public ICommand ToggleCommand { get; set; } = RelayCommand.Noop;
    public ICommand CloseCommand { get; set; } = RelayCommand.Noop;
    public ICommand PickCommand { get; set; } = RelayCommand.Noop;
    public ICommand UseUsernameCommand { get; set; } = RelayCommand.Noop;
    public ICommand SignInCommand { get; set; } = RelayCommand.Noop;
    public ICommand TwoFactorCommand { get; set; } = RelayCommand.Noop;
    public ICommand BackLoginCommand { get; set; } = RelayCommand.Noop;
    public ICommand SignOutCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenUbisoftCommand { get; set; } = RelayCommand.Noop;
}

public sealed class ShellModel : UiObject
{
    public string AccountName { get; set; } = "Account";
    public AccountSetupModel Setup { get; } = new();
    public string Nav { get; set; } = "home";
    public object? Current { get; set; }
    public bool ExitRequested { get; set; }
    public HomeModel Home { get; } = new();
    public BoardModel Boards { get; } = new();
    public ProfileModel Profile { get; } = new();
    public LiveModel Live { get; } = new();
    public RollbackPageModel Rollbacks { get; } = new();
    public List<SearchRow> SearchHits { get; set; } = [];
    public bool HasSearch => SearchHits.Count > 0;
    public ICommand ShowHomeCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowBoardsCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowProfileCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowLiveCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowRollbacksCommand { get; set; } = RelayCommand.Noop;
    public ICommand ShowSettingsCommand { get; set; } = RelayCommand.Noop;
    public ICommand SearchCommand { get; set; } = RelayCommand.Noop;
    public string SearchPlatform { get; set; } = "all";
    public ICommand SearchPlatformCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenPlayerCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenLivePlayerCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenStatsCommand { get; set; } = RelayCommand.Noop;
    public ICommand RemoveReactionCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleAppearanceCommand { get; set; } = RelayCommand.Noop;
    public AppearanceModel Appearance { get; } = new();
    public bool AppearanceOpen { get; set; }
    public string UpdateNotice { get; set; } = "";
    public bool UpdateNoticeVisible { get; set; }
    public string SourceNotice { get; set; } = "";
    public bool SourceNoticeVisible { get; set; }
    public ICommand OpenLoginCommand { get; set; } = RelayCommand.Noop;
    public ICommand ApplyUpdateCommand { get; set; } = RelayCommand.Noop;
    public ICommand DismissUpdateCommand { get; set; } = RelayCommand.Noop;
}

public sealed class SearchRow
{
    public string Name { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Detail { get; set; } = "";
    public string StatsUrl { get; set; } = "";
}

public sealed class HomeModel : UiObject
{
    public string Season { get; set; } = "High Stakes";
    public string Playlist { get; set; } = "All playlists";
    public string Map { get; set; } = "All maps";
    public string Tab { get; set; } = "Overview";
    public string Status { get; set; } = "";
    public string Notice { get; set; } = "";
    public bool Loading { get; set; }
    public bool ShowOverview => Tab is "Overview" or "";
    public bool ShowMatches => Tab == "Matches";
    public bool ShowOperators => Tab == "Operators";
    public bool ShowMaps => Tab == "Maps";
    public List<MatchRow> MatchRows { get; set; } = [];
    public string MatchesPlayed { get; set; } = "68";
    public string MatchesCompare { get; set; } = "↑ 12% vs last season";
    public bool MatchesUp { get; set; } = true;
    public string WinRate { get; set; } = "59.09%";
    public string WinCompare { get; set; } = "↑ 4.2% vs last season";
    public bool WinUp { get; set; } = true;
    public string Kd { get; set; } = "1.43";
    public string KdCompare { get; set; } = "↑ 0.11 vs last season";
    public bool KdUp { get; set; } = true;
    public string Damage { get; set; } = "—";
    public string DamageCompare { get; set; } = "Not in the stats feed";
    public bool DamageUp { get; set; } = true;
    public List<ChartPoint> MatchesTrend { get; set; } = [];
    public List<ChartPoint> KdTrend { get; set; } = [];
    public List<OpRow> Operators { get; set; } = [];
    public List<MapRow> Maps { get; set; } = [];
    public ICommand TabCommand { get; }

    public HomeModel()
    {
        TabCommand = new RelayCommand(p =>
        {
            Tab = p as string ?? "Overview";
            Refresh();
        });
    }
}

public sealed class MatchRow
{
    public string When { get; set; } = "";
    public string Map { get; set; } = "";
    public string Playlist { get; set; } = "";
    public string Score { get; set; } = "";
    public string Kd { get; set; } = "";
    public string Outcome { get; set; } = "";
}

public sealed class OpRow
{
    public string Name { get; set; } = "";
    public string Side { get; set; } = "";
    public string Rounds { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Kd { get; set; } = "";
}

public sealed class MapRow
{
    public string Name { get; set; } = "";
    public string Matches { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Kd { get; set; } = "";
}

public sealed class BoardModel : UiObject
{
    public string Board { get; set; } = "Ranked Flex";
    public string Stat { get; set; } = "RP";
    public string Platform { get; set; } = "PC";
    public string PageLabel { get; set; } = "1  2  3  …  100";
    public string Notice { get; set; } = "";
    public bool Loading { get; set; }
    public List<RankBarVm> Bars { get; set; } = [];
    public List<BoardRow> Rows { get; set; } = [];
}

public sealed class RankBarVm
{
    public double Height { get; set; }
    public string Color { get; set; } = "#8b8d93";
    public string Label { get; set; } = "";
    public string RankName { get; set; } = "";
}

public sealed class BoardRow
{
    public string Delta { get; set; } = "•";
    public string DeltaColor { get; set; } = "#8b8d93";
    public string Rank { get; set; } = "";
    public string Name { get; set; } = "";
    public string Initial { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Platform { get; set; } = "PC";
    public string Level { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Kd { get; set; } = "";
    public string Rp { get; set; } = "";
    public string Badge { get; set; } = "";
    public string BadgeColor { get; set; } = "#e0b84a";
}

public sealed class ProfileModel : UiObject
{
    public string ProfileId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Name { get; set; } = "";
    public string Level { get; set; } = "";
    public string LastPlayed { get; set; } = "";
    public string Platform { get; set; } = "PC";
    public string PlatformKey { get; set; } = "pc";
    public string PlatformNote { get; set; } = "";
    public List<PlatformSlice> Slices { get; set; } = [];
    public ICommand SetPlatformCommand { get; set; } = RelayCommand.Noop;
    public string RankName { get; set; } = "";
    public string RankColor { get; set; } = "#e0b84a";
    public string Rp { get; set; } = "";
    public string Kd { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Headshot { get; set; } = "";
    public string TopOps { get; set; } = "";
    public List<OpRow> TopOperators { get; set; } = [];
    public string BanText { get; set; } = "";
    public string BanColor { get; set; } = "#3dcc7a";
    public string ReputationUrl { get; set; } = "";
    public ICommand OpenLinkCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenStatsCommand { get; set; } = RelayCommand.Noop;
    public ICommand RemoveReactionCommand { get; set; } = RelayCommand.Noop;
    public string NameBadge { get; set; } = "";
    public string NameTip { get; set; } = "";
    public bool HasNameBadge => !string.IsNullOrWhiteSpace(NameBadge);
    public string Reactions { get; set; } = "";
    public string ReactionTip { get; set; } = "";
    public List<ReactionChip> ReactionChips { get; set; } = [];
    public LivePlayer MenuPlayer { get; set; } = new();
    public List<ModeRow> Modes { get; set; } = [];
    public List<ChartPoint> Sessions { get; set; } = [];
    public List<GraphSample> GraphSamples { get; set; } = [];
    public List<string> SeasonChoices { get; set; } = ["All Seasons"];
    public List<ChartPoint> GraphPoints { get; set; } = [];
    public string GraphReadout { get; set; } = "";
    public string GraphTitle => ProfileGraph.MetricLabel(_graphMetric);
    public Action? GraphChanged;
    string _graphMetric = "rp";
    string _graphRange = "30d";
    string _graphSeason = "All Seasons";
    public string GraphMetric
    {
        get => _graphMetric;
        set
        {
            var next = ProfileGraph.NormalizeMetric(value);
            if (next == _graphMetric) return;
            _graphMetric = next;
            ReloadGraph();
        }
    }
    public string GraphRange
    {
        get => _graphRange;
        set
        {
            var next = ProfileGraph.NormalizeRange(value);
            if (next == _graphRange) return;
            _graphRange = next;
            ReloadGraph();
        }
    }
    public string GraphSeason
    {
        get => _graphSeason;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? "All Seasons" : value;
            if (next == _graphSeason) return;
            _graphSeason = next;
            ReloadGraph();
        }
    }

    public void ReloadGraph()
    {
        SeasonChoices = ProfileGraph.SeasonChoices(GraphSamples);
        if (!SeasonChoices.Contains(_graphSeason, StringComparer.OrdinalIgnoreCase)) _graphSeason = "All Seasons";
        GraphPoints = ProfileGraph.Filter(GraphSamples, _graphMetric, _graphRange, _graphSeason, DateTimeOffset.UtcNow);
        Sessions = GraphPoints;
        GraphReadout = ProfileGraph.Readout(GraphPoints, _graphMetric);
        GraphChanged?.Invoke();
        Refresh();
    }
    public string WeekMatches { get; set; } = "";
    public string WeekStreak { get; set; } = "";
    public string WeekRp { get; set; } = "";
    public string WeekWr { get; set; } = "";
    public string WeekKd { get; set; } = "";
    public string WeekKpm { get; set; } = "";
    public string Tab { get; set; } = "Home";
    public bool Loading { get; set; }
    public bool ShowHome => Tab is "Home" or "";
    public bool ShowSeasons => Tab == "Seasons";
    public bool ShowEncounters => Tab == "Encounters";
    public bool ShowOperators => Tab == "Operators";
    public bool ShowMaps => Tab == "Maps";
    public bool ShowMatches => Tab == "Matches";
    public bool ShowAlts => Tab == "Alts";
    public string SeasonEmpty { get; set; } = "No season records on this profile.";
    public string OperatorEmpty { get; set; } = "No operator stats on this profile.";
    public string MapEmpty { get; set; } = "No map stats on this profile.";
    public string MatchEmpty { get; set; } = "No matches stored for this profile yet.";
    public string Notice { get; set; } = "";
    public string AltEmpty { get; set; } = "No other platforms or previous names on this profile.";
    public string TabNote => Tab switch
    {
        "Encounters" => "Players from matches stored on this PC, including imported stats.cc history.",
        "Seasons" => Seasons.Count == 0 ? SeasonEmpty : "",
        "Operators" => Operators.Count == 0 ? OperatorEmpty : "",
        "Maps" => Maps.Count == 0 ? MapEmpty : "",
        "Matches" => Matches.Count == 0 ? MatchEmpty : "",
        "Alts" => Alts.Count == 0 ? AltEmpty : "",
        _ => "",
    };
    public List<SeasonVm> Seasons { get; set; } = [];
    public List<MetVm> Encounters { get; set; } = [];
    public List<OpRow> Operators { get; set; } = [];
    public List<MapRow> Maps { get; set; } = [];
    public List<HistoryMatch> Matches { get; set; } = [];
    public List<AltVm> Alts { get; set; } = [];
    public ICommand TabCommand { get; }
    public ICommand ToggleMatchCommand { get; }
    public ICommand OpenMatchLinkCommand { get; set; } = RelayCommand.Noop;

    public void ShowPlatform(string? key)
    {
        PlatformKey = GamePlatforms.Normalize(key);
        Platform = GamePlatforms.Label(PlatformKey);
        var slice = Slices.FirstOrDefault(s => s.Key == PlatformKey);
        if (slice is null || !slice.Linked)
        {
            PlatformNote = GamePlatforms.Missing(PlatformKey);
            Refresh();
            return;
        }
        PlatformNote = "";
        if (!string.IsNullOrEmpty(slice.RankName)) RankName = slice.RankName;
        if (!string.IsNullOrEmpty(slice.RankColor)) RankColor = slice.RankColor;
        if (!string.IsNullOrEmpty(slice.Rp)) Rp = slice.Rp;
        if (!string.IsNullOrEmpty(slice.Kd)) Kd = slice.Kd;
        if (!string.IsNullOrEmpty(slice.WinRate)) WinRate = slice.WinRate;
        if (!string.IsNullOrEmpty(slice.Headshot)) Headshot = slice.Headshot;
        if (!string.IsNullOrEmpty(slice.Level)) Level = slice.Level;
        if (string.IsNullOrEmpty(slice.ProfileId) && !string.IsNullOrEmpty(slice.Kd))
        {
            Modes =
            [
                new ModeRow { Mode = "Ranked", Kd = slice.Kd, WinRate = slice.WinRate, Matches = slice.Key == "pc" ? "42" : "27" },
                new ModeRow { Mode = "Arcade", Kd = "1.05", WinRate = "49%", Matches = "9" },
                new ModeRow { Mode = "Quick Match", Kd = "1.18", WinRate = "54%", Matches = "31" },
            ];
        }
        Refresh();
    }

    public ProfileModel()
    {
        TabCommand = new RelayCommand(p =>
        {
            Tab = p as string ?? "Home";
            Refresh();
        });
        ToggleMatchCommand = new RelayCommand(p =>
        {
            if (p is not HistoryMatch match) return;
            HistoryMatch.Toggle(Matches, match);
            Matches = Matches.ToList();
            Refresh();
            if (match.Expanded) _ = ExpandMatchAsync?.Invoke(match);
        });
        SetGraphMetricCommand = new RelayCommand(p => GraphMetric = p as string ?? "rp");
        SetGraphRangeCommand = new RelayCommand(p => GraphRange = p as string ?? "30d");
    }

    public Func<HistoryMatch, Task>? ExpandMatchAsync { get; set; }
    public ICommand SetGraphMetricCommand { get; }
    public ICommand SetGraphRangeCommand { get; }
}

public sealed class SeasonVm
{
    public string Name { get; set; } = "";
    public string Flex { get; set; } = "—";
    public string FlexColor { get; set; } = "#8b8d93";
    public string FlexRp { get; set; } = "";
    public string Solo { get; set; } = "—";
    public string SoloColor { get; set; } = "#8b8d93";
    public string SoloRp { get; set; } = "";
}

public sealed class MetVm
{
    public string Name { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Matches { get; set; } = "";
    public string Last { get; set; } = "";
    public string Map { get; set; } = "";
}

public sealed class AltVm
{
    public string Name { get; set; } = "";
    public string Platform { get; set; } = "";
    public string Detail { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string Url { get; set; } = "";
}

public sealed class ModeRow
{
    public string Mode { get; set; } = "";
    public string Kd { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Matches { get; set; } = "";
}

public sealed class PlatformSlice
{
    public string Key { get; set; } = "pc";
    public bool Linked { get; set; }
    public string ProfileId { get; set; } = "";
    public string RankName { get; set; } = "";
    public string RankColor { get; set; } = "";
    public string Rp { get; set; } = "";
    public string Kd { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Headshot { get; set; } = "";
    public string Level { get; set; } = "";
}

public sealed class LiveModel : UiObject
{
    public string Playlist { get; set; } = "Quick Match";
    public string Map { get; set; } = "";
    public string StatsMode { get; set; } = "lifetime";
    public bool ShowLifetime => string.Equals(StatsMode, "lifetime", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(StatsMode);
    public bool ShowMatch => string.Equals(StatsMode, "match", StringComparison.OrdinalIgnoreCase);
    public bool ShowLight => string.Equals(StatsMode, "lightweight", StringComparison.OrdinalIgnoreCase);
    public bool ReactOpen { get; set; }
    public string ReactName { get; set; } = "";
    public string ReactProfileId { get; set; } = "";
    public string CustomReact { get; set; } = "";
    public ICommand ReactCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleReactCommand { get; set; } = RelayCommand.Noop;
    public ICommand SaveCustomReactCommand { get; set; } = RelayCommand.Noop;
    public ICommand CloseReactCommand { get; set; } = RelayCommand.Noop;
    public bool AutoScan { get; set; } = true;
    public string AutoScanLabel => AutoScan ? "Auto-scan on" : "Auto-scan off";
    public string ScanStatus { get; set; } = "Idle";
    public string Status { get; set; } = "Sample roster — paste a scoreboard or press Tab once in a match.";
    public bool Loading { get; set; }
    public string PasteText { get; set; } = "";
    public ICommand PasteCommand { get; set; } = RelayCommand.Noop;
    public ICommand ScanCommand { get; set; } = RelayCommand.Noop;
    public ICommand SetStatsModeCommand { get; set; } = RelayCommand.Noop;
    public ICommand ToggleAutoScanCommand { get; set; } = RelayCommand.Noop;
    public ICommand ArmTabCommand { get; set; } = RelayCommand.Noop;
    public List<LivePlayer> TeamA { get; set; } = [];
    public List<LivePlayer> TeamB { get; set; } = [];
    public string AvgA { get; set; } = "";
    public string AvgB { get; set; } = "";
    public List<RoundMarkVm> Rounds { get; set; } = [];
}

public sealed class LivePlayer
{
    public string Name { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Flex { get; set; } = "";
    public string FlexColor { get; set; } = "#8b8d93";
    public string Solo { get; set; } = "";
    public string SoloColor { get; set; } = "#8b8d93";
    public string Level { get; set; } = "";
    public string Matches { get; set; } = "";
    public string WinRate { get; set; } = "";
    public string Kd { get; set; } = "";
    public string Kpm { get; set; } = "";
    public string Hs { get; set; } = "";
    public string Atk { get; set; } = "";
    public string Def { get; set; } = "";
    public string Max { get; set; } = "";
    public string MaxColor { get; set; } = "#8b8d93";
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
    public bool CanOpenReputation => PlayerLinks.HasProfile(Name, ProfileId);
    public bool CanViewProfile => CanOpenReputation;
    public string StatsUrl => PlayerLinks.Stats(Name, ProfileId) ?? "";
    public string ReputationUrl => PlayerLinks.Reputation(Name, ProfileId) ?? "";
    public string Reactions { get; set; } = "";
    public string ReactionTip { get; set; } = "";
    public List<ReactionChip> ReactionChips { get; set; } = [];
    public string NameBadge { get; set; } = "";
    public string NameTip { get; set; } = "";
    public bool HasNameBadge => !string.IsNullOrWhiteSpace(NameBadge);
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

public sealed class RollbackPageModel : UiObject
{
    public string Note { get; set; } = "Ubisoft does not publish a rollback feed. SiegeMaster infers one when ranked RP or the win/loss record changes without a new match, or when a stored match disappears. Ban checks use stats.cc. reputation.gg is not queried.";
    public List<RollbackRow> Rows { get; set; } = [];
}

public sealed class RollbackRow
{
    public string When { get; set; } = "";
    public string Rank { get; set; } = "";
    public string RankColor { get; set; } = "#8b8d93";
    public string Certainty { get; set; } = "Unknown";
    public string CertaintyColor { get; set; } = "#9a9aa3";
    public string Headline { get; set; } = "";
    public string Detail { get; set; } = "";
    public string? ProfileId { get; set; }
}

public sealed class ProfilePick
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
}

public sealed class AppearanceModel : UiObject
{
    bool _quiet;
    string _skin = "tactical";
    double _hue = 199;
    double _glow = 62;

    public AppearanceModel()
    {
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

    public string SkinName => SkinTheme.DisplayName(_skin);
    public string HueText => $"{_hue:0}°";
    public string GlowText => $"{_glow:0}%";
    public ICommand SetSkinCommand { get; }
    public ICommand PresetCommand { get; }
    public ICommand ResetCommand { get; }
    public Action? Changed;

    public void Load(string? skin, double hue, double glow)
    {
        _quiet = true;
        _skin = SkinTheme.Normalize(skin);
        var defaults = SkinTheme.DefaultFor(_skin);
        _hue = hue < 0 ? defaults.Hue : Math.Clamp(hue, 0, 360);
        _glow = glow < 0 ? defaults.Glow : Math.Clamp(glow, 0, 100);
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
    public string Section { get; set; } = "General";
    public string Skin { get; set; } = "tactical";
    public string SkinName { get; set; } = "Tactical Carbon";
    public AppearanceModel Appearance { get; set; } = new();
    public string Version { get; set; } = "0.1.0";
    public string Zoom { get; set; } = "1.00";
    public string MainHotkey { get; set; } = "Alt+X";
    public string ScoreboardHotkey { get; set; } = "`";
    public string ScoreboardMode { get; set; } = "Hold";
    public bool ScoreboardHold { get; set; } = true;
    public bool ScoreboardEnabled { get; set; } = true;
    public string ProfilesRoot { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string TwoFactor { get; set; } = "";
    public bool TwoFactorNeeded { get; set; }
    public bool ShowCredentials => !TwoFactorNeeded;
    public bool SigningIn { get; set; }
    public string LoginLabel => SigningIn ? "Signing in…" : "Login";
    public string TwoFactorPrompt { get; set; } = "Enter your 6-digit Ubisoft 2FA code";
    public string ApiKey { get; set; } = "";
    public string ArenyzeKey { get; set; } = "";
    public bool StatsCcFallback { get; set; }
    public bool ReduceMotion { get; set; }
    public string AccountStatus { get; set; } = "Not signed in.";
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool OpenOverlayOnGameLaunch { get; set; }
    public bool StreamerMode { get; set; }
    public bool AutoScanOnMatch { get; set; } = true;
    public bool RollbackAlerts { get; set; } = true;
    public bool OpponentBanAlerts { get; set; }
    public bool AutoShowOnMatch { get; set; }
    public bool SwapToLiveOnMatch { get; set; } = true;
    public string UppercaseNames { get; set; } = "hover";
    public bool DiscordEnabled { get; set; }
    public string DiscordApplicationId { get; set; } = "";
    public bool DiscordShowQueue { get; set; } = true;
    public bool DiscordShowRank { get; set; } = true;
    public bool DiscordShowScore { get; set; } = true;
    public bool DiscordShowMap { get; set; } = true;
    public string UpdateRepository { get; set; } = "";
    public string UpdateFeedUrl { get; set; } = "";
    public string UpdateToken { get; set; } = "";
    public string UpdateTokenHint { get; set; } = "Optional. A public repository does not need a token.";
    public string LatestVersion { get; set; } = "—";
    public string ReleaseNotes { get; set; } = "—";
    public bool BetaChannel { get; set; }
    public bool CanApplyUpdate { get; set; }
    public string UpdateStatus { get; set; } = "No feed is set. A packaged build uses the GitHub repository it was built from.";
    public string HistoryFolder { get; set; } = "";
    public string HistoryStatus { get; set; } = "Match files stay on this PC. Nothing is uploaded.";
    public string IniText { get; set; } = "";
    public string NewProfileId { get; set; } = "";
    public string LogStatus { get; set; } = "";
    public bool ConfirmDelete { get; set; }
    public List<ProfilePick> Profiles { get; set; } = [];
    public string? SelectedProfileId { get; set; }
    public Action? Edited { get; set; }
    public ICommand ShowSectionCommand { get; }
    public ICommand SaveAccountCommand { get; set; } = RelayCommand.Noop;
    public ICommand SaveArenyzeCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenArenyzeCommand { get; set; } = RelayCommand.Noop;
    public ICommand SignInCommand { get; set; } = RelayCommand.Noop;
    public ICommand TwoFactorCommand { get; set; } = RelayCommand.Noop;
    public ICommand BackLoginCommand { get; set; } = RelayCommand.Noop;
    public ICommand SignOutCommand { get; set; } = RelayCommand.Noop;
    public ICommand DetectProfilesCommand { get; set; } = RelayCommand.Noop;
    public ICommand CopyIniCommand { get; set; } = RelayCommand.Noop;
    public ICommand AddProfileCommand { get; set; } = RelayCommand.Noop;
    public ICommand RemoveProfileCommand { get; set; } = RelayCommand.Noop;
    public ICommand DeleteProfileCommand { get; set; } = RelayCommand.Noop;
    public ICommand ViewIniCommand { get; set; } = RelayCommand.Noop;
    public ICommand CheckUpdateCommand { get; set; } = RelayCommand.Noop;
    public ICommand ApplyUpdateCommand { get; set; } = RelayCommand.Noop;
    public ICommand ImportHistoryCommand { get; set; } = RelayCommand.Noop;
    public ICommand BrowseHistoryCommand { get; set; } = RelayCommand.Noop;
    public ICommand ZipLogsCommand { get; set; } = RelayCommand.Noop;
    public ICommand RecordMainCommand { get; set; } = RelayCommand.Noop;
    public ICommand RecordScoreCommand { get; set; } = RelayCommand.Noop;
    public ICommand OpenUbisoftCommand { get; set; } = RelayCommand.Noop;

    public bool ShowAccount => Section == "Account";
    public bool ShowLinked => Section == "Linked";
    public bool ShowGeneral => Section == "General";
    public bool ShowHotkeys => Section == "Hotkeys";
    public bool ShowProfiles => Section == "Profiles";
    public bool ShowScoreboard => Section == "Scoreboard";
    public bool ShowDamage => Section == "Damage";
    public bool ShowDefuser => Section == "Defuser";
    public bool ShowDiscord => Section == "Discord";
    public bool ShowAdvanced => Section == "Advanced";

    public SettingsModel()
    {
        ShowSectionCommand = new RelayCommand(p =>
        {
            Section = p as string ?? "General";
            Refresh();
        });
    }

    public void Touch() => Edited?.Invoke();
}
