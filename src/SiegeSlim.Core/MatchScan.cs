namespace SiegeSlim.Core;

/// <summary>
/// One-shot scoreboard arming. Tab is accepted only while Siege is in front
/// and Alt, Ctrl, and Win have been up. Nothing here reads the game.
/// </summary>
public sealed class MatchScanController
{
    public static readonly TimeSpan ModifierCooldown = TimeSpan.FromMilliseconds(350);
    public static readonly TimeSpan ForegroundSettle = TimeSpan.FromMilliseconds(700);

    public bool AutoScan { get; private set; } = true;
    public bool GameRunning { get; private set; }
    public string? MatchId { get; private set; }
    public bool Armed { get; private set; }
    public bool Scanned { get; private set; }
    public bool ManualArm { get; private set; }
    public bool Scanning { get; private set; }
    public string? FailHint { get; private set; }

    bool _modifierDown;
    DateTimeOffset? _modifierUpAt;
    DateTimeOffset? _foregroundSince;

    public string Status
    {
        get
        {
            if (Scanning) return "Scanning…";
            if (!string.IsNullOrWhiteSpace(FailHint) && Armed && !Scanned) return FailHint!;
            if (ManualArm && Armed && !Scanned) return "Armed · Press Tab in Siege";
            if (Armed && !Scanned) return "In match — press Tab to scan";
            if (!GameRunning && MatchId is null) return "Idle";
            if (Scanned) return "Match scanned";
            if (GameRunning) return "Siege running — waiting for match";
            return "Idle";
        }
    }

    public static bool IsSiegeProcess(string? processName) =>
        !string.IsNullOrWhiteSpace(processName)
        && processName.StartsWith("RainbowSix", StringComparison.OrdinalIgnoreCase);

    public static bool IsSiegeWindow(string? processName, string? windowTitle) =>
        IsSiegeProcess(processName)
        || (!string.IsNullOrWhiteSpace(windowTitle) && windowTitle.Contains("Rainbow Six", StringComparison.OrdinalIgnoreCase));

    public void SetGameRunning(bool running)
    {
        GameRunning = running;
        if (running) return;
        _foregroundSince = null;
        if (!ManualArm)
        {
            Armed = false;
            if (MatchId is null) Scanned = false;
        }
    }

    public void SetAutoScan(bool on)
    {
        AutoScan = on;
        if (on && MatchId is not null && !Scanned)
            Armed = true;
        else if (!on && !ManualArm)
            Armed = false;
    }

    public void ObserveMatch(string? matchId)
    {
        if (string.IsNullOrWhiteSpace(matchId))
        {
            if (MatchId is null) return;
            MatchId = null;
            if (!ManualArm)
            {
                Armed = false;
                Scanned = false;
            }
            return;
        }
        if (string.Equals(MatchId, matchId, StringComparison.Ordinal)) return;
        MatchId = matchId;
        Scanned = false;
        ManualArm = false;
        Scanning = false;
        FailHint = null;
        Armed = AutoScan;
    }

    public void ObservePresence(bool inMatch)
    {
        if (MatchId is not null && MatchId != "presence") return;
        ObserveMatch(inMatch ? "presence" : null);
    }

    public void ArmNextTab()
    {
        ManualArm = true;
        Armed = true;
        Scanned = false;
        Scanning = false;
        FailHint = null;
    }

    public void CancelArm()
    {
        ManualArm = false;
        Armed = false;
        Scanning = false;
        FailHint = null;
    }

    public void BeginScan()
    {
        Scanning = true;
        FailHint = null;
    }

    public void MarkScanned()
    {
        Scanned = true;
        Armed = false;
        ManualArm = false;
        Scanning = false;
        FailHint = null;
    }

    public void FailScan()
    {
        Scanning = false;
        Scanned = false;
        Armed = true;
        FailHint = "No scoreboard read — hold Tab a moment (use Borderless)";
    }

    public void NoteModifiers(bool held, DateTimeOffset now)
    {
        if (held)
        {
            _modifierDown = true;
            return;
        }
        if (!_modifierDown) return;
        _modifierDown = false;
        _modifierUpAt = now;
    }

    public void NoteForeground(bool siegeIsForeground, DateTimeOffset now)
    {
        if (!siegeIsForeground)
        {
            _foregroundSince = null;
            return;
        }
        _foregroundSince ??= now;
    }

    public bool TryConsumeTab(DateTimeOffset now)
    {
        if (!Armed || Scanned || Scanning) return false;
        if (_modifierDown) return false;
        if (_modifierUpAt is DateTimeOffset released && now - released < ModifierCooldown) return false;
        if (_foregroundSince is not DateTimeOffset since) return false;
        if (!ManualArm && now - since < ForegroundSettle) return false;
        BeginScan();
        return true;
    }
}

public static class LiveStatsMode
{
    public static string Normalize(string? mode) =>
        string.Equals(mode, "match", StringComparison.OrdinalIgnoreCase) ? "match"
        : string.Equals(mode, "lightweight", StringComparison.OrdinalIgnoreCase) ? "lightweight"
        : "lifetime";
}

public static class MatchReplay
{
    public static string Folder()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, "My Games", "Rainbow Six - Siege", "MatchReplay");
    }

    public static bool IsMatchDirectory(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.StartsWith("Match-", StringComparison.OrdinalIgnoreCase);

    public static string? Newest(IEnumerable<string?> names) =>
        names.Where(IsMatchDirectory).Select(n => n!).OrderByDescending(n => n, StringComparer.Ordinal).FirstOrDefault();

    public static string? NewestReplay(string matchFolder)
    {
        if (string.IsNullOrWhiteSpace(matchFolder) || !Directory.Exists(matchFolder)) return null;
        try
        {
            return Directory.EnumerateFiles(matchFolder, "*.rec")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ThenByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
