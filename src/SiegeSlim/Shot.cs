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
            Version = "0.1.1",
            LatestVersion = "0.1.1",
            ReleaseNotes = "Windows scoreboard OCR and profile lists. Install Setup.exe to receive later deltas.",
            UpdateStatus = "You're on 0.1.1. No newer stable release. Update & restart runs from an installed copy, and it waits while RainbowSix.exe is open.",
            CanApplyUpdate = false,
        };
        Save(new SettingsWindow { DataContext = advanced }, Path.Combine(directory, "settings-advanced.png"));

        var prompt = new HistoryImportWindow();
        prompt.Prepare("""C:\Users\me\Documents\stats.cc-matches-backup""", 490);
        Save(prompt, Path.Combine(directory, "history-import.png"));

        var overlay = new OverlayWindow { DataContext = shell.Live };
        Save(overlay, Path.Combine(directory, "overlay.png"));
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
