using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace SiegeSlim;

public partial class App : Application
{
    public static bool HeadlessShots { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SkinTheme.Apply(SkinTheme.Tactical);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (!HeadlessShots && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var session = AppSession.Create();
            var window = new MainWindow { DataContext = session.Shell };
            session.Main = window;
            desktop.MainWindow = window;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var tray = new Avalonia.Controls.TrayIcon
            {
                ToolTipText = "SiegeMaster",
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://SiegeSlim/Assets/siegemaster.ico"))),
                Command = session.Shell.ShowHomeCommand,
            };
            var menu = new Avalonia.Controls.NativeMenu();
            var show = new Avalonia.Controls.NativeMenuItem("Show");
            show.Click += (_, _) => { window.Show(); window.Activate(); };
            var settings = new Avalonia.Controls.NativeMenuItem("Settings");
            settings.Click += (_, _) => session.OpenSettings("General");
            var exit = new Avalonia.Controls.NativeMenuItem("Exit");
            exit.Click += (_, _) => session.Exit();
            menu.Add(show);
            menu.Add(settings);
            menu.Add(exit);
            tray.Menu = menu;
            var icons = new Avalonia.Controls.TrayIcons { tray };
            Avalonia.Controls.TrayIcon.SetIcons(this, icons);
            if (session.Data.Preferences.StartMinimized) window.Hide();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
