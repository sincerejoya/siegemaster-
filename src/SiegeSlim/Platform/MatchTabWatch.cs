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
    string? _replayStamp;

    public MatchTabWatch(MatchScanController scan)
    {
        _scan = scan;
        _timer = new Timer(_ => Tick(), null, 800, 40);
    }

    public void Dispose() => _timer.Dispose();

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
        if (!_scan.Armed && !_scan.Scanning)
        {
            _tabDown = tab;
            return;
        }
        var mods = Down(0x12) || Down(0x11) || Down(0x5B) || Down(0x5C) || Down(0xA4) || Down(0xA5);
        _scan.NoteModifiers(mods, now);
        _scan.NoteForeground(SiegeIsForeground(), now);
        var edge = tab && !_tabDown;
        _tabDown = tab;
        if (edge && _scan.TryConsumeTab(now))
        {
            AppLog.Write("Scan triggered (tab)");
            ScanRequested?.Invoke();
        }
    }

    [SupportedOSPlatform("windows")]
    static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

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
            return MatchScanController.IsSiegeProcess(process.ProcessName);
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
}
