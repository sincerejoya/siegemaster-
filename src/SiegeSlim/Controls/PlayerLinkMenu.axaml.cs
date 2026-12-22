using Avalonia.Controls;
using Avalonia.Interactivity;
using SiegeSlim.Models;

namespace SiegeSlim.Controls;

public partial class PlayerLinkMenu : UserControl
{
    public PlayerLinkMenu() => InitializeComponent();

    void OpenStats(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LivePlayer player || !player.CanOpenStats) return;
        AppSession.Current?.OpenStatsLink(player.StatsUrl);
    }

    void OpenReputation(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LivePlayer player || !player.CanOpenReputation) return;
        AppSession.Current?.OpenReputationLink(player.ReputationUrl);
    }

    void OpenProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LivePlayer player || !player.CanViewProfile) return;
        AppSession.Current?.Shell.OpenPlayerCommand.Execute(player.ProfileId);
    }

    void CopyName(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LivePlayer player || !player.CanOpenStats) return;
        AppSession.Current?.CopyName(player.Name);
    }
}
