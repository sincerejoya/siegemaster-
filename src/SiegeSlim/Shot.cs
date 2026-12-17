using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using SiegeSlim.Models;

namespace SiegeSlim;

public static class Shot
{
    public static void Run(string directory)
    {
        Directory.CreateDirectory(directory);
        var shell = PreviewData.Shell();

        Save(Page(shell, "home", shell.Home), Path.Combine(directory, "home.png"));
        shell.Home.Tab = "Matches";
        Save(Page(shell, "home", shell.Home), Path.Combine(directory, "home-matches.png"));
        shell.Home.Tab = "Overview";
        Save(Page(shell, "boards", shell.Boards), Path.Combine(directory, "leaderboards.png"));
        Save(Page(shell, "profile", shell.Profile), Path.Combine(directory, "profile.png"));
        foreach (var tab in new[] { "Seasons", "Encounters", "Operators", "Maps", "Alts" })
        {
            shell.Profile.Tab = tab;
            Save(Page(shell, "profile", shell.Profile), Path.Combine(directory, "profile-" + tab.ToLowerInvariant() + ".png"));
        }
        shell.Profile.Tab = "Home";
        Save(Page(shell, "live", shell.Live), Path.Combine(directory, "live-match.png"));
        Save(Page(shell, "rollbacks", shell.Rollbacks), Path.Combine(directory, "rollbacks.png"));

        var settings = new SettingsWindow { DataContext = new SettingsModel() };
        Save(settings, Path.Combine(directory, "settings.png"));

        var advanced = new SettingsModel
        {
            Section = "Advanced",
            HistoryFolder = """C:\Users\me\Documents\stats.cc-matches-backup""",
            HistoryStatus = "Imported 490 matches for 3 accounts. Skipped 0 unreadable files. 0 duplicates. Nothing was uploaded.",
            Version = "0.1.8",
            LatestVersion = "0.1.8",
            ReleaseNotes = "Rank emblems and three skins. Install Setup.exe to receive later deltas.",
            UpdateStatus = "You're on 0.1.8. No newer stable release. Update & restart runs from an installed copy, and it waits while RainbowSix.exe is open.",
            CanApplyUpdate = false,
        };
        Save(new SettingsWindow { DataContext = advanced }, Path.Combine(directory, "settings-advanced.png"));

        var prompt = new HistoryImportWindow();
        prompt.Prepare("""C:\Users\me\Documents\stats.cc-matches-backup""", 490);
        Save(prompt, Path.Combine(directory, "history-import.png"));

        var overlay = new OverlayWindow { DataContext = shell.Live };
        Save(overlay, Path.Combine(directory, "overlay.png"));

        shell.AccountName = "Account";
        shell.Setup.Open = true;
        shell.Setup.ProfilesRoot = """C:\Users\me\Documents\My Games\Rainbow Six - Siege""";
        shell.Setup.Status = "Pick a profile or type your Ubisoft username. No password needed for stats.";
        shell.Setup.PresenceStatus = "Not signed in. Live presence stays off until you choose this.";
        shell.Setup.Detected =
        [
            new AccountPickVm
            {
                Id = "11111111-1111-1111-1111-111111111111",
                Title = "jumpmaster-",
                Selected = true,
            },
            new AccountPickVm
            {
                Id = "22222222-2222-2222-2222-222222222222",
                Title = "bleedchan",
            },
        ];
        Save(Page(shell, "home", shell.Home), Path.Combine(directory, "topbar-account.png"));
        shell.Setup.Open = false;
        shell.AccountName = "jumpmaster-";

        var accountSettings = new SettingsModel
        {
            Section = "Account",
            AccountStatus = "Optional. Stats, profiles, and matches work without a Ubisoft password.",
            Version = "0.1.8",
        };
        Save(new SettingsWindow { DataContext = accountSettings }, Path.Combine(directory, "settings-account.png"));

        var showcase = PreviewData.Shell();
        showcase.Profile.Tab = "Seasons";
        SkinTheme.Apply(SkinTheme.Tactical);
        showcase.SkinName = SkinTheme.DisplayName(SkinTheme.Tactical);
        Save(Page(showcase, "home", showcase.Home), Path.Combine(directory, "skin-tactical-home.png"));
        Save(Page(showcase, "profile", showcase.Profile), Path.Combine(directory, "skin-tactical-profile.png"));
        SkinTheme.Apply(SkinTheme.Crimson);
        showcase.SkinName = SkinTheme.DisplayName(SkinTheme.Crimson);
        Save(Page(showcase, "home", showcase.Home), Path.Combine(directory, "skin-crimson-home.png"));
        Save(Page(showcase, "live", showcase.Live), Path.Combine(directory, "skin-crimson-livematch.png"));
        SkinTheme.Apply(SkinTheme.Emerald);
        showcase.SkinName = SkinTheme.DisplayName(SkinTheme.Emerald);
        Save(Page(showcase, "home", showcase.Home), Path.Combine(directory, "skin-emerald-home.png"));
        Save(Page(showcase, "boards", showcase.Boards), Path.Combine(directory, "skin-emerald-leaderboards.png"));
        SkinTheme.Apply(SkinTheme.Tactical);
    }

    static MainWindow Page(ShellModel shell, string nav, object page)
    {
        shell.Nav = nav;
        shell.Current = page;
        return new MainWindow { DataContext = shell };
    }

    static void Save(Window window, string path)
    {
        window.Show();
        var frame = window.CaptureRenderedFrame();
        if (frame is null) throw new InvalidOperationException($"No frame for {path}");
        frame.Save(path);
        window.Close();
        Console.WriteLine(path);
    }
}
