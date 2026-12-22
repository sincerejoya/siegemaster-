using Avalonia;
using Avalonia.Headless;
using Avalonia.Win32;
using Velopack;

namespace SiegeSlim;

public static class Program
{
    public static SiegeSlim.Core.SingleInstance? Lock { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        if (args.Length >= 2 && args[0] == "--screenshots")
        {
            App.HeadlessShots = true;
            BuildHeadless().SetupWithoutStarting();
            Shot.Run(args[1]);
            return;
        }

        if (!SiegeSlim.Core.SingleInstance.TryAcquire(out var instance))
        {
            SiegeSlim.Core.SingleInstance.SignalExisting();
            SingleInstanceFocus.Existing();
            return;
        }
        Lock = instance;
        using (instance)
            BuildDesktop().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildDesktop()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
        if (OperatingSystem.IsWindows())
            builder = builder.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });
        return builder;
    }

    public static AppBuilder BuildHeadless() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont()
        .LogToTrace();
}
