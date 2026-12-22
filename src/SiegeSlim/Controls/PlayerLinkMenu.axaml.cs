using Avalonia.Controls;
using Avalonia.Interactivity;
using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim.Controls;

public partial class PlayerLinkMenu : UserControl
{
    public PlayerLinkMenu()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RefreshChecks();
        AttachedToVisualTree += (_, _) =>
        {
            RefreshChecks();
            MotionBehaviors.Pop(this, 0, 0);
        };
    }

    void OpenStats(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanOpenStats) return;
        AppSession.Current?.OpenStatsLink(player.StatsUrl);
    }

    void OpenReputation(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanOpenReputation) return;
        AppSession.Current?.OpenReputationLink(player.ReputationUrl);
    }

    void OpenProfile(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanViewProfile) return;
        AppSession.Current?.Shell.OpenPlayerCommand.Execute(player.ProfileId);
    }

    void CopyName(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanOpenStats) return;
        AppSession.Current?.CopyName(player.Name);
    }

    void ToggleReact(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string id || !Target(out var player)) return;
        AppSession.Current?.ToggleReaction(player.Name, player.ProfileId, id);
        RefreshChecks();
    }

    void ClearReact(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player)) return;
        AppSession.Current?.ClearReactions(player.Name, player.ProfileId);
        RefreshChecks();
    }

    void RefreshChecks()
    {
        if (!Target(out var player)) return;
        foreach (var button in new[] { Toxic, Annoying, Sucks, Good, Cracked, Sus, Baiter, Earrape })
        {
            if (button.Tag is not string id) continue;
            var active = AppSession.Current?.HasReaction(player.Name, player.ProfileId, id) == true;
            button.Content = (active ? "✓ " : "") + PlayerNotesStore.FullLabel(id);
            button.IsEnabled = player.CanOpenStats;
        }
    }

    bool Target(out LivePlayer player)
    {
        if (DataContext is LivePlayer live)
        {
            player = live;
            return PlayerLinks.IsKnown(live.Name);
        }
        if (DataContext is ProfileModel profile)
        {
            player = profile.MenuPlayer;
            player.Name = profile.Name;
            player.ProfileId = profile.ProfileId;
            return PlayerLinks.IsKnown(profile.Name);
        }
        player = new LivePlayer();
        return false;
    }
}
