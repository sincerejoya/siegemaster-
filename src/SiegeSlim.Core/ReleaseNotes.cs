namespace SiegeSlim.Core;

/// <summary>Short plain-English patch notes shown in the Notifications feed.</summary>
public static class ReleaseNotes
{
    static readonly Dictionary<string, string[]> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0.2.11"] =
        [
            "Lobby names and ranks show up faster, without the old timeout banner.",
            "Live Match logs lookup timing so problems are easier to spot.",
            "The startup sample lobby uses Siege operator icons.",
        ],
        ["0.2.12"] =
        [
            "Live Match keeps the sample lobby on startup instead of last match history.",
            "Sample players use real Siege operator icons.",
        ],
        ["0.2.13"] =
        [
            "Arm next scan now reads the scoreboard right away.",
            "Your own stats load from this PC first, then refresh in the background.",
            "Click the button beside a player to load only that player's stats.",
            "The sample lobby stays up until you scan, paste names, or a new replay arrives.",
        ],
        ["0.2.14"] =
        [
            "Ubisoft sign-in refreshes itself when the session expires.",
            "Tab scans wait for the scoreboard and ignore random screen words.",
            "Ranked matches can read each player's rank icon from the Tab scoreboard.",
            "If Ubisoft asks you to sign in again, Settings will say so.",
        ],
        ["0.2.15"] =
        [
            "Arm next scan waits until you press Tab in Rainbow Six Siege.",
            "Click the button again to cancel.",
            "A Tab press outside Siege is ignored, and the scan stays armed.",
        ],
        ["0.2.16"] =
        [
            "Tab scans keep all five players on each team.",
            "Right-click Open on stats.cc uses the player's Ubisoft ID.",
            "If that ID is missing, SiegeMaster looks it up before opening the page.",
        ],
        ["0.2.17"] =
        [
            "Tab scans read stretched 4:3 and 3:2 scoreboards correctly.",
            "Usernames are read from the name column only, without icon junk.",
            "Right-click any player row to open stats.cc, reputation.gg, or copy the username.",
        ],
        ["0.2.18"] =
        [
            "Open on stats.cc now uses the player's Ubisoft ID, so the page no longer 404s.",
            "If that ID cannot be found, SiegeMaster copies the username and opens stats.cc search.",
            "The top bar uses a paint bucket icon for Appearance instead of a bulky overlay label.",
        ],
        ["0.2.19"] =
        [
            "Look up stats works again, and tells you why if it can't find someone.",
            "Load all gets stats for the whole lobby at once.",
            "Tab scans find all ten players and read names much better, including on 3:2 and 4:3 screens.",
            "Fresh new look for Live Match and your season page. Pick from three designs under the paint bucket.",
            "New in-game overlay: see-through, stays on top, and your clicks go through to Siege. Play in Borderless to see it.",
            "Closing SiegeMaster now clears it from OBS too.",
            "The right-click menu no longer cuts off its text.",
            "Rank badges are read in a new way during ranked scans. Tell us if one looks wrong.",
        ],
        ["0.2.20"] =
        [
            "Tab scans no longer cut off names when your scoreboard is drawn bigger, like on some 4:3 stretched screens.",
            "Names of dead players are read much better in ranked.",
            "Switching Ubisoft accounts now updates your name and stats right away, with no restart.",
            "Before you sign in, SiegeMaster tells you where your Ubisoft login goes and what is saved on your PC.",
        ],
        ["0.2.21"] =
        [
            "New Planning tab, first version. Put operators, marks and arrows on every floor of 26 maps.",
            "We drew the maps ourselves. Some walls, stairs and room names may be wrong or missing, and fixes are coming.",
            "Scanning the scoreboard picks the map and whether you attack or defend.",
            "Your plans stay on your PC for now. Linking with teammates comes later.",
        ],
        ["0.2.22"] =
        [
            "Plan together: teammates who also use SiegeMaster link up by themselves after you scan the scoreboard. This is a test version, so tell us what breaks.",
            "Everyone who wants to link needs this update.",
            "Only teammates you link with get your plan. The linking server can't read your plan or your name.",
            "Don't want it? Untick Find teammates on SiegeMaster in the Planning tab.",
        ],
        ["0.2.23"] =
        [
            "Fixed: linking no longer says it couldn't read the Match ID on ranked scoreboards.",
            "Fixed: Planning could show the wrong side from round 3 on in ranked.",
            "Scanning during operator bans now reads the round too.",
        ],
        ["0.2.24"] =
        [
            "New minimap: shows your team's plan in the corner over Siege. Press F7 or use the button in Planning. It only shows what your team placed, never where players are.",
            "Save your plays as presets and hover over one to preview it. Suggest one and your linked teammates vote yes or no.",
            "New Planning layout: operators slide out in release order, the plus opens an operator box, and Watch here is a cone you can aim and resize.",
            "Everyone you link with gets their own color. Teammates need this update to vote, see cones and keep their color.",
            "In Planning, right click now moves things. Use the eraser or press Delete to remove them.",
            "Hotkeys can be any key, mouse button or combo.",
            "The in-game overlay now tries to stay above Siege in Fullscreen too. Tell us if it doesn't.",
            "MAX can show a player's highest rank back to December 2022 with a free Arenyze key. Without a key it only counts this season.",
            "New installs load the whole lobby after a scan and start with a new look. Your saved settings stay the same.",
            "Removed Default platform and Paste a lobby. Lookups are always PC.",
        ],
    };

    public static string Normalize(string? version) =>
        (version ?? "").Trim().TrimStart('v', 'V');

    public static IReadOnlyList<string> For(string? version, string? githubNotes = null)
    {
        var key = Normalize(version);
        if (Notes.TryGetValue(key, out var bullets)) return bullets;
        var fromGitHub = Split(githubNotes);
        return fromGitHub.Count > 0 ? fromGitHub : ["Bug fixes and small improvements."];
    }

    public static string Body(string? version, string? githubNotes = null) =>
        string.Join("\n", For(version, githubNotes).Select(line => "• " + line));

    static List<string> Split(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return [];
        return notes.Replace("\r", "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.TrimStart('•', '-', '*', ' '))
            .Where(line => line.Length > 0 && !line.StartsWith("Merge pull request", StringComparison.OrdinalIgnoreCase))
            .Take(4)
            .ToList();
    }
}

public static class PatchNotes
{
    public static bool IsUpgrade(string? lastSeen, string current) =>
        string.IsNullOrWhiteSpace(lastSeen) || UpdatePolicy.IsNewer(current, lastSeen);

    public static MatchNotice Notice(string version, string? githubNotes = null)
    {
        var label = ReleaseNotes.Normalize(version);
        return new MatchNotice
        {
            Kind = "patch",
            Dedupe = "patch:" + label,
            SeasonLabel = "Update",
            Badge = "What's new",
            Headline = "What's new in v" + label,
            Map = ReleaseNotes.Body(label, githubNotes),
        };
    }

    public static bool ApplyLaunch(LocalStore store, AppPreferences preferences, string profileId, string currentVersion)
    {
        var current = ReleaseNotes.Normalize(currentVersion);
        if (string.IsNullOrWhiteSpace(current)) return false;
        var added = false;
        if (IsUpgrade(preferences.LastSeenVersion, current))
            added = store.AddNotice(profileId, DateTimeOffset.UtcNow, Notice(current));
        preferences.LastSeenVersion = current;
        preferences.Save(store);
        return added;
    }
}
