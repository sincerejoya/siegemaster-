using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace SiegeSlim;

/// <summary>
/// Hides a window so that screen recorders let go of it.
/// OBS Window Capture skips a hidden window and keeps drawing its last frame. It does notice a size change
/// while the window is still visible, so the window is shrunk to nothing for a moment before it is hidden.
/// </summary>
public static class CaptureSafeWindow
{
    /// <summary>OBS checks the size every 200 ms, but only on its own frames, so leave a margin.</summary>
    const int BlankMilliseconds = 450;
    const uint NoZOrder = 0x0004, NoActivate = 0x0010, NoSendChanging = 0x0400;
    const uint Size = 0x0005, GetMinMaxInfo = 0x0024, WindowPosChanging = 0x0046, WindowPosChanged = 0x0047;

    sealed class Pending
    {
        public Rect Bounds;
        public bool Active;
        public int Turn;
        public bool Hooked;

        /// <summary>
        /// While the window is blanked, its size messages stay away from Avalonia and from the default handler.
        /// Otherwise Avalonia puts its own size straight back and Windows enforces a minimum.
        /// </summary>
        public IntPtr Filter(IntPtr hwnd, uint message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (Active && message is (WindowPosChanging or WindowPosChanged or GetMinMaxInfo or Size)) handled = true;
            return IntPtr.Zero;
        }
    }

    static readonly ConditionalWeakTable<Window, Pending> States = new();

    /// <summary>False as soon as the window starts to go away.</summary>
    public static bool IsShown(Window window) => window.IsVisible && !States.GetOrCreateValue(window).Active;

    public static async void Hide(Window window)
    {
        if (!IsShown(window)) return;
        var hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (!OperatingSystem.IsWindows() || hwnd == IntPtr.Zero || window.WindowState == WindowState.Minimized || !GetWindowRect(hwnd, out var bounds))
        {
            window.Hide();
            return;
        }
        var state = States.GetOrCreateValue(window);
        if (!state.Hooked)
        {
            Win32Properties.AddWndProcHookCallback(window, state.Filter);
            state.Hooked = true;
        }
        state.Bounds = bounds;
        state.Active = true;
        var turn = ++state.Turn;
        SetWindowPos(hwnd, IntPtr.Zero, bounds.Left, bounds.Top, 0, 0, NoZOrder | NoActivate | NoSendChanging);
        await Task.Delay(BlankMilliseconds);
        if (turn != state.Turn) return;
        window.Hide();
        Restore(hwnd, state);
    }

    public static void Show(Window window)
    {
        var state = States.GetOrCreateValue(window);
        if (state.Active)
        {
            state.Turn++;
            Restore(window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, state);
        }
        if (!window.IsVisible) window.Show();
    }

    static void Restore(IntPtr hwnd, Pending state)
    {
        var b = state.Bounds;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, IntPtr.Zero, b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top, NoZOrder | NoActivate | NoSendChanging);
        state.Active = false;
    }

    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }
}
