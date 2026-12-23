using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using SiegeSlim.Core;

namespace SiegeSlim;

public partial class App : Application
{
    public static bool HeadlessShots { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SkinTheme.Apply(SkinTheme.Tactical);
        UiDesignTheme.Apply(UiDesigns.MinimalStealth);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (!HeadlessShots && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var session = AppSession.Create();
            var window = new MainWindow { DataContext = session.Shell };
            session.Main = window;
            desktop.MainWindow = window;
            if (Program.Lock is not null)
            {
                Program.Lock.FocusRequested += () => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                    window.Show();
                    window.Activate();
                });
            }
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var tray = new Avalonia.Controls.TrayIcon
            {
                ToolTipText = "SiegeMaster",
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://SiegeSlim/Assets/siegemaster.ico"))),
                Command = new RelayCommand(_ => { window.Show(); window.Activate(); }),
            };
            var menu = new Avalonia.Controls.NativeMenu();
            var show = new Avalonia.Controls.NativeMenuItem("Show");
            show.Click += (_, _) => { window.Show(); window.Activate(); };
            var settings = new Avalonia.Controls.NativeMenuItem("Settings");
            settings.Click += (_, _) => session.OpenSettings("Account");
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
