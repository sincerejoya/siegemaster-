using System.Runtime.InteropServices;
using Avalonia.Threading;
using SiegeSlim.Core;

namespace SiegeSlim;

/// <summary>
/// Watches the hotkeys by asking Windows which keys are down. Nothing is hooked or blocked, so any key or
/// mouse button works and the game still gets it.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    readonly HotkeyMatcher _matcher = new();
    readonly object _gate = new();
    Timer? _poll;
    DispatcherTimer? _recorder;
    volatile bool _recording;

    public event Action? MainPressed;
    public event Action? ScoreboardPressed;
    public event Action<bool>? ScoreboardHeld;
    public event Action? MinimapPressed;
    public event Action? MinimapFloorPressed;

    public HotkeyService()
    {
        _matcher.MainPressed += () => MainPressed?.Invoke();
        _matcher.OverlayPressed += () => ScoreboardPressed?.Invoke();
        _matcher.OverlayHeld += down => ScoreboardHeld?.Invoke(down);
        _matcher.ExtraPressed += which => (which == 0 ? MinimapPressed : MinimapFloorPressed)?.Invoke();
    }

    public void Apply(AppPreferences prefs)
    {
        HotkeyChord? main = HotkeyChord.TryParse(prefs.MainHotkey, out var first) ? first : null;
        HotkeyChord? overlay = prefs.ScoreboardEnabled && HotkeyChord.TryParse(prefs.ScoreboardHotkey, out var second) ? second : null;
        HotkeyChord? minimap = HotkeyChord.TryParse(prefs.MinimapHotkey, out var third) ? third : null;
        HotkeyChord? floor = HotkeyChord.TryParse(prefs.MinimapFloorHotkey, out var fourth) ? fourth : null;
        lock (_gate)
        {
            _matcher.Set(main, overlay, prefs.ScoreboardHold);
            _matcher.SetExtras(minimap, floor);
        }
        if (OperatingSystem.IsWindows()) _poll ??= new Timer(Poll, null, 200, 25);
    }

    void Poll(object? _)
    {
        if (!Monitor.TryEnter(_gate)) return;
        try { _matcher.Tick(Down, _recording); }
        finally { Monitor.Exit(_gate); }
    }

    /// <summary>Reads the next key, button or combo. <paramref name="done"/> gets null when it was called off.</summary>
    public void Record(Func<bool> active, Action<HotkeyChord?> done)
    {
        StopRecording();
        if (!OperatingSystem.IsWindows()) { done(null); return; }
        var capture = new HotkeyCapture();
        _recording = true;
        _recorder = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Input, (_, _) =>
        {
            // Only while Settings is in front. The Win key takes the focus away while it is still held, so let that finish.
            if (!active() && !capture.Holding) { StopRecording(); done(null); return; }
            var down = Enumerable.Range(1, 254).Where(Down).ToHashSet();
            if (capture.Feed(down) is not { } chord) return;
            StopRecording();
            done(chord);
        });
        _recorder.Start();
    }

    public void StopRecording()
    {
        _recorder?.Stop();
        _recorder = null;
        _recording = false;
    }

    /// <summary>The hotkey as this keyboard prints it, so a German ö key is not shown as `.</summary>
    public static string Label(string? hotkey) => !HotkeyChord.TryParse(hotkey, out var chord) ? "None"
        : chord.Display(key => OperatingSystem.IsWindows() && key is >= 0xBA and <= 0xE2
            && (char)(MapVirtualKey(key, 2) & 0x7FFF) is var c and > ' ' ? char.ToUpperInvariant(c).ToString() : null);

    public void Dispose()
    {
        StopRecording();
        _poll?.Dispose();
    }

    static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32", EntryPoint = "MapVirtualKeyW")] static extern uint MapVirtualKey(uint code, uint type);
}