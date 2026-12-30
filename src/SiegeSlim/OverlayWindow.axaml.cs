using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace SiegeSlim;

/// <summary>
/// The in-game overlay: an ordinary desktop window of this app that stays on top and lets every click through.
/// It never touches the game process, so the game has to run in Borderless for it to be visible.
/// </summary>
public partial class OverlayWindow : Window
{
    const int ExStyle = -20;
    const long Transparent = 0x20, Layered = 0x80000, NoActivate = 0x08000000;
    bool _clickThrough = true;

    public OverlayWindow()
    {
        InitializeComponent();
        Closing += (_, e) =>
        {
            if (AppSession.Current is null || AppSession.Current.Shell.ExitRequested) return;
            e.Cancel = true;
            CaptureSafeWindow.Hide(this);
        };
        Opened += (_, _) => ApplyStyles();
    }

    public event Action? Moved;

    public void SetLook(double scale, double backdropOpacity)
    {
        Scaler.LayoutTransform = new ScaleTransform(scale, scale);
        Backdrop.Opacity = backdropOpacity;
    }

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

    void DragOverlay(object? sender, PointerPressedEventArgs e)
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
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
}
