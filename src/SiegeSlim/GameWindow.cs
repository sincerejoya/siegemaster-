using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace SiegeSlim;

/// <summary>
/// What the overlay and the minimap share: an ordinary desktop window of this app that stays on top and lets every
/// click through. It never touches the game process. Siege is a DirectX 12 game, so its Fullscreen is a borderless window too.
/// </summary>
public class GameWindow : Window
{
    const int ExStyle = -20;
    const long Transparent = 0x20, Layered = 0x80000, NoActivate = 0x08000000;
    bool _clickThrough = true;
    readonly Avalonia.Threading.DispatcherTimer _above = new() { Interval = TimeSpan.FromMilliseconds(500) };

    protected override Type StyleKeyOverride => typeof(Window);

    public GameWindow()
    {
        Closing += (_, e) =>
        {
            if (AppSession.Current is null || AppSession.Current.Shell.ExitRequested) return;
            e.Cancel = true;
            CaptureSafeWindow.Hide(this);
        };
        Opened += (_, _) => ApplyStyles();
        _above.Tick += (_, _) =>
        {
            if (!CaptureSafeWindow.IsShown(this)) _above.Stop();
            else if (GameIsAbove()) Raise();
        };
    }
    /// <summary>
    /// A fullscreen game marks its own window as always on top, and the last one to ask wins. So ask again each
    /// time the overlay is shown, and whenever the game has moved above it. The game keeps the focus.
    /// </summary>
    public void KeepAbove()
    {
        Raise();
        _above.Start();
    }

    void Raise()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, -1, 0, 0, 0, 0, NoSize | NoMove | DontActivate);
    }

    bool GameIsAbove()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == IntPtr.Zero) return false;
        var front = GetForegroundWindow();
        if (front == IntPtr.Zero || front == hwnd) return false;
        var above = hwnd;
        for (var i = 0; i < 500 && (above = GetWindow(above, 3)) != IntPtr.Zero; i++)
            if (above == front) return true;
        return false;
    }

    public event Action? Moved;

    public void SetClickThrough(bool on)
    {
        _clickThrough = on;
        ApplyStyles();
    }

    /// <summary>Puts the overlay where it was left, or at the top left of the main screen if that spot is gone.</summary>
    public void Place(int? x, int? y)
    {
        var spot = x is int px && y is int py ? new PixelPoint(px, py) : (PixelPoint?)null;
        if (spot is { } saved && Screens.All.Any(screen => screen.Bounds.Contains(new PixelPoint(saved.X + 40, saved.Y + 20))))
        {
            Position = saved;
            return;
        }
        var area = Screens.Primary?.Bounds ?? new PixelRect(0, 0, 1920, 1080);
        Position = new PixelPoint(area.X + 24, area.Y + 24);
    }

    protected void Drag(PointerPressedEventArgs e)
    {
        if (_clickThrough || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        BeginMoveDrag(e);
        Moved?.Invoke();
    }
    void ApplyStyles()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == IntPtr.Zero) return;
        var style = (long)GetWindowLongPtr(hwnd, ExStyle) | Layered | NoActivate;
        style = _clickThrough ? style | Transparent : style & ~Transparent;
        SetWindowLongPtr(hwnd, ExStyle, (nint)style);
        SetLayeredWindowAttributes(hwnd, 0, 255, 2);
    }

    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(IntPtr hwnd, int index, nint value);
    const uint NoSize = 0x0001, NoMove = 0x0002, DontActivate = 0x0010;
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
}
