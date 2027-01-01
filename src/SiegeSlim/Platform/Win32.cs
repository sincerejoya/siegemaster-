using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SiegeSlim.Core;

namespace SiegeSlim;

public sealed class ProcessWatch : IDisposable
{
    public event Action<bool>? Changed;
    public bool IsRunning { get; private set; }
    Timer? _timer;
    bool _last;

    public void Apply(bool enabled)
    {
        _timer?.Dispose();
        _timer = null;
        if (!enabled || !OperatingSystem.IsWindows()) return;
        _timer = new Timer(_ => Tick(), null, 1000, 5000);
    }

    public void Dispose() => _timer?.Dispose();

    void Tick()
    {
        var running = GameIsOpen();
        IsRunning = running;
        if (running == _last) return;
        _last = running;
        Changed?.Invoke(running);
    }

    public static bool GameIsOpen()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var snap = CreateToolhelp32Snapshot(2, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return false;
        try
        {
            var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            if (!Process32First(snap, ref entry)) return false;
            do
            {
                var exe = Path.GetFileNameWithoutExtension(entry.szExeFile);
                if (MatchScanController.IsSiegeProcess(exe))
                    return true;
            }
            while (Process32Next(snap, ref entry));
            return false;
        }
        finally
        {
            CloseHandle(snap);
        }
    }

    [DllImport("kernel32", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 entry);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 entry);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }
}

public static class DesktopCapture
{
    public static bool Supported => OperatingSystem.IsWindows();

    [SupportedOSPlatform("windows")]
    public static byte[]? CapturePng()
    {
        if (!OperatingSystem.IsWindows()) return null;
        return CaptureRegion(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
    }

    /// <summary>
    /// Primary monitor, cropped to the center band where the Siege scoreboard sits.
    /// The capture is the desktop framebuffer, not the game.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static byte[]? CaptureScoreboardPng()
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (!TryCaptureRect(out var x, out var y, out var w, out var h))
        {
            w = GetSystemMetrics(0);
            h = GetSystemMetrics(1);
            x = 0;
            y = 0;
        }
        if (w < 320 || h < 240) return CapturePng();
        return CaptureRegion(x, y, w, h);
    }

    [SupportedOSPlatform("windows")]
    static bool TryCaptureRect(out int x, out int y, out int w, out int h)
    {
        x = y = w = h = 0;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return false;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            if (!MatchScanController.IsSiegeProcess(process.ProcessName)) return false;
        }
        catch (Exception) { return false; }
        if (GetWindowRect(hwnd, out var window) && window.Right - window.Left >= 320 && window.Bottom - window.Top >= 240)
        {
            x = window.Left;
            y = window.Top;
            w = window.Right - window.Left;
            h = window.Bottom - window.Top;
            return true;
        }
        var monitor = MonitorFromWindow(hwnd, 2);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
        x = info.Monitor.Left;
        y = info.Monitor.Top;
        w = info.Monitor.Right - info.Monitor.Left;
        h = info.Monitor.Bottom - info.Monitor.Top;
        return w >= 320 && h >= 240;
    }

    [SupportedOSPlatform("windows")]
    static byte[]? CaptureRegion(int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return null;
        var screen = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(screen);
        var bmp = CreateCompatibleBitmap(screen, w, h);
        var old = SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020);
        SelectObject(mem, old);
        try
        {
            using var image = System.Drawing.Image.FromHbitmap(bmp);
            using var ms = new MemoryStream();
            image.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
        finally
        {
            DeleteObject(bmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [DllImport("user32")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr hdc);
}

public interface IScoreboardOcr
{
    bool Available { get; }
    Task<string> ReadAsync(byte[] png, CancellationToken ct);
    Task<IReadOnlyList<SiegeSlim.Core.OcrLine>> ReadLinesAsync(byte[] png, CancellationToken ct);
}

public static class OcrFactory
{
    public static IScoreboardOcr Create()
    {
#if WINDOWS
        return new WinOcr();
#else
        return new MissingOcr();
#endif
    }
}

public sealed class MissingOcr : IScoreboardOcr
{
    public bool Available => false;
    public Task<string> ReadAsync(byte[] png, CancellationToken ct) => Task.FromResult("");
    public Task<IReadOnlyList<SiegeSlim.Core.OcrLine>> ReadLinesAsync(byte[] png, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SiegeSlim.Core.OcrLine>>([]);
}

public static class WinToast
{
    public static void Show(string title, string body)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var hwnd = CreateWindowEx(0, "Static", "SiegeSlim", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            var data = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = hwnd,
                uID = 1,
                uFlags = 0x10 | 0x04 | 0x02,
                hIcon = LoadIcon(IntPtr.Zero, new IntPtr(32512)),
                szTip = "SiegeMaster",
                szInfo = body.Length > 250 ? body[..250] : body,
                szInfoTitle = title.Length > 60 ? title[..60] : title,
                dwInfoFlags = 1,
                uTimeoutOrVersion = 4,
            };
            Shell_NotifyIcon(0, ref data);
            Shell_NotifyIcon(1, ref data);
        }
        catch (Exception)
        {
            AppLog.Write("Toast failed.");
        }
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr LoadIcon(IntPtr inst, IntPtr name);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
    }
}

public static class StartupRegistration
{
    const string Name = "SiegeMaster";
    public static void Apply(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key is null) return;
            // A test copy run from another folder must not replace the installed app's entry.
            if (!File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "Update.exe"))) return;
            if (!enabled) key.DeleteValue(Name, false);
            else key.SetValue(Name, "\"" + Environment.ProcessPath + "\"");
        }
        catch (Exception ex)
        {
            AppLog.Write("Startup registration failed: " + ex.Message);
        }
    }
}

public static class AppLog
{
    public static string Path { get; } = System.IO.Path.Combine(ImageCache.LocalDir(), "siege.log");
    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(ImageCache.LocalDir());
            File.AppendAllText(Path, DateTimeOffset.Now.ToString("s") + " " + message + Environment.NewLine);
        }
        catch (IOException) { }
    }

    public static string ZipTo(string directory)
    {
        Directory.CreateDirectory(directory);
        var dest = System.IO.Path.Combine(directory, "siegemaster-logs-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
        if (File.Exists(dest)) File.Delete(dest);
        using var zip = System.IO.Compression.ZipFile.Open(dest, System.IO.Compression.ZipArchiveMode.Create);
        if (File.Exists(Path)) zip.CreateEntryFromFile(Path, "siege.log");
        return dest;
    }
}

