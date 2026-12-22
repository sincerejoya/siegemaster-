using System.Runtime.InteropServices;

namespace SiegeSlim;

static class SingleInstanceFocus
{
    const int SwRestore = 9;

    public static void Existing()
    {
        if (!OperatingSystem.IsWindows()) return;
        var hwnd = FindWindow(null, "SiegeMaster");
        if (hwnd == IntPtr.Zero) return;
        ShowWindow(hwnd, SwRestore);
        SetForegroundWindow(hwnd);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);
}
