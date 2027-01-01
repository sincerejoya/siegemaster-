using System.Text.Json;

namespace SiegeSlim.Core;

public sealed class AppPreferences
{
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool OpenOverlayOnGameLaunch { get; set; }
    public bool StreamerMode { get; set; }
    public double OverlayZoom { get; set; } = 1;
    public double OverlayBackdrop { get; set; } = 80;
    public int? OverlayX { get; set; }
    public int? OverlayY { get; set; }
    public string MainHotkey { get; set; } = "Alt+X";
    public string ScoreboardHotkey { get; set; } = "`";
    public bool ScoreboardHold { get; set; } = true;
    public bool ScoreboardEnabled { get; set; } = true;
    public string UppercaseNames { get; set; } = "hover";
    public string ScoreboardTab { get; set; } = "career";
    public string ScoreboardPlaylist { get; set; } = "";
    public bool AutoShowOnMatch { get; set; }
    public bool SwapToLiveOnMatch { get; set; } = true;
    public bool DiscordEnabled { get; set; }
    public string DiscordApplicationId { get; set; } = "";
    public bool DiscordShowQueue { get; set; } = true;
    public bool DiscordShowRank { get; set; } = true;
    public bool DiscordShowScore { get; set; } = true;
    public bool DiscordShowMap { get; set; } = true;
    public string ProfilesRoot { get; set; } = "";
    public List<string> HiddenProfileIds { get; set; } = [];
    public List<string> RemovedProfileIds { get; set; } = [];
    public string UpdateRepository { get; set; } = "";
    public string UpdateFeedUrl { get; set; } = "";
    public string UpdateChannel { get; set; } = "stable";
    public DateTimeOffset? UpdateCheckedAt { get; set; }
    public bool UpdateApplyRequested { get; set; }
    public bool HistoryImported { get; set; }
    public bool HistoryImportDismissed { get; set; }
    public string HistoryImportFolder { get; set; } = "";
    public string Skin { get; set; } = "tactical";
    public string UiDesign { get; set; } = "TacticalGlass";
    public double SkinHue { get; set; } = -1;
    public double SkinGlow { get; set; } = -1;
    public double SkinOpacity { get; set; } = -1;
    public bool AutoScanOnMatch { get; set; } = true;
    public string LiveStatsMode { get; set; } = "lifetime";
    public string LiveLookupMode { get; set; } = LiveLookup.Click;
    public bool LiveLightweight { get; set; }
    public string GraphMetric { get; set; } = "rp";
    public string GraphRange { get; set; } = "30d";
    public string GraphSeason { get; set; } = "All Seasons";
    public bool RollbackAlerts { get; set; } = true;
    public bool OpponentBanAlerts { get; set; }
    public bool StatsCcFallback { get; set; }
    public bool ReduceMotion { get; set; }
    public string LastBanCheckDate { get; set; } = "";
    public string LastSeenVersion { get; set; } = "";
    public bool SignInNoticeAccepted { get; set; }
    public bool PlanFindTeammates { get; set; } = true;
    public bool PlanAskFirst { get; set; }
    public int PlanColor { get; set; }
    public bool PlanOperatorsOpen { get; set; }
    public string MinimapHotkey { get; set; } = "F7";
    public string MinimapFloorHotkey { get; set; } = "";
    public double MinimapScale { get; set; } = 1;
    public double MinimapOpacity { get; set; } = 85;
    public int? MinimapX { get; set; }
    public int? MinimapY { get; set; }

    /// <summary>A first install. Anyone with saved preferences keeps their own look.</summary>
    public static AppPreferences Fresh() => new()
    {
        UiDesign = UiDesigns.TacticalGlass,
        Skin = "amber",
        SkinHue = 38,
        SkinGlow = 50,
        SkinOpacity = 100, LiveLookupMode = LiveLookup.Auto,
    };

    public static AppPreferences Load(LocalStore store)
    {
        var json = store.Get("preferences");
        if (string.IsNullOrWhiteSpace(json)) return Fresh();
        try
        {
            return JsonSerializer.Deserialize<AppPreferences>(json) ?? new AppPreferences();
        }
        catch (JsonException)
        {
            return new AppPreferences();
        }
    }

    public void Save(LocalStore store) =>
        store.Set("preferences", JsonSerializer.Serialize(this));
}
