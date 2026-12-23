using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SiegeSlim.Core;

namespace SiegeSlim;

/// <summary>
/// Polls the MatchReplay folder and the Tab key. It never injects, hooks, or reads Siege memory.
/// </summary>
public sealed class MatchTabWatch : IDisposable
{
    readonly MatchScanController _scan;
    readonly Timer _timer;
    bool _tabDown;
    int _slow;

    public event Action? ScanRequested;
    public event Action? Changed;
    public event Action<string>? ReplayReady;
    public bool TabHeld { get; private set; }
    public TabArmGate Gate { get; } = new();
    string? _replayStamp;

    public MatchTabWatch(MatchScanController scan)
    {
        _scan = scan;
        _timer = new Timer(_ => Tick(), null, 800, 40);
    }

    public void Dispose() => _timer.Dispose();

    public bool ToggleArm()
    {
        var down = OperatingSystem.IsWindows() && TabDown();
        var armed = Gate.Toggle(down);
        if (armed) _scan.ArmNextTab();
        else _scan.CancelArm();
        _tabDown = down;
        return armed;
    }

    public bool TabIsDown() => OperatingSystem.IsWindows() && TabDown();

    void Tick()
    {
        if (!OperatingSystem.IsWindows()) return;
        TickWindows();
    }

    [SupportedOSPlatform("windows")]
    void TickWindows()
    {
        var now = DateTimeOffset.UtcNow;
        if (_slow++ % 50 == 0)
        {
            _scan.SetGameRunning(ProcessWatch.GameIsOpen());
            if (_scan.GameRunning)
            {
                var newest = MatchReplay.Newest(Directory.Exists(MatchReplay.Folder())
                    ? Directory.EnumerateDirectories(MatchReplay.Folder()).Select(Path.GetFileName)
                    : []);
                _scan.ObserveMatch(newest);
                if (!string.IsNullOrWhiteSpace(newest))
                {
                    var rec = MatchReplay.NewestReplay(Path.Combine(MatchReplay.Folder(), newest));
                    if (!string.IsNullOrWhiteSpace(rec))
                    {
                        var stamp = rec + File.GetLastWriteTimeUtc(rec).Ticks;
                        if (_replayStamp is null)
                            _replayStamp = stamp;
                        else if (!string.Equals(_replayStamp, stamp, StringComparison.Ordinal))
                        {
                            _replayStamp = stamp;
                            ReplayReady?.Invoke(rec);
                        }
                    }
                }
            }
            Changed?.Invoke();
        }
        var tab = Down(0x09);
        TabHeld = tab;
        var siege = SiegeIsForeground();
        if (Gate.Armed)
        {
            var armedMods = Down(0x12) || Down(0x11) || Down(0x5B) || Down(0x5C) || Down(0xA4) || Down(0xA5);
            _scan.NoteModifiers(armedMods, now);
            _scan.NoteForeground(siege, now);
            if (Gate.Observe(siege, tab) && _scan.TryConsumeTab(now))
            {
                AppLog.Write("Scan triggered (tab)");
                ScanRequested?.Invoke();
            }
            _tabDown = tab;
            return;
        }
        if (!_scan.Armed && !_scan.Scanning)
        {
            _tabDown = tab;
            Gate.Observe(siege, tab);
            return;
        }
        var mods = Down(0x12) || Down(0x11) || Down(0x5B) || Down(0x5C) || Down(0xA4) || Down(0xA5);
        _scan.NoteModifiers(mods, now);
        _scan.NoteForeground(siege, now);
        var edge = tab && !_tabDown;
        _tabDown = tab;
        if (edge && siege && _scan.TryConsumeTab(now))
        {
            AppLog.Write("Scan triggered (tab)");
            ScanRequested?.Invoke();
        }
    }

    [SupportedOSPlatform("windows")]
    static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    [SupportedOSPlatform("windows")]
    static bool TabDown() => Down(0x09);

    [SupportedOSPlatform("windows")]
    static bool SiegeIsForeground()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return false;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            var title = new System.Text.StringBuilder(256);
            _ = GetWindowText(hwnd, title, title.Capacity);
            return MatchScanController.IsSiegeWindow(process.ProcessName, title.ToString());
        }
        catch (Exception)
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
    [SupportedOSPlatform("windows")]
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [SupportedOSPlatform("windows")]
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [SupportedOSPlatform("windows")]
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int max);
}
