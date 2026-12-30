using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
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
        AttachedToVisualTree += (_, _) => RefreshChecks();
    }

    void CloseMenu() => this.GetLogicalAncestors().OfType<Popup>().FirstOrDefault()?.Close();

    async void OpenStats(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanOpenStats) return;
        CloseMenu();
        if (AppSession.Current is { } session)
            await session.OpenPlayerStatsAsync(player);
    }

    async void OpenReputation(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanOpenStats) return;
        CloseMenu();
        if (AppSession.Current is { } session)
            await session.OpenPlayerReputationAsync(player);
    }

    void CopyName(object? sender, RoutedEventArgs e)
    {
        if (!Target(out var player) || !player.CanOpenStats) return;
        CloseMenu();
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
        if (!Target(out var player))
        {
            Clear.IsVisible = false;
            return;
        }
        var any = false;
        foreach (var button in new[] { Toxic, Annoying, Sucks, Good, Cracked, Sus, Baiter, Earrape })
        {
            if (button.Tag is not string id) continue;
            var active = AppSession.Current?.HasReaction(player.Name, player.ProfileId, id) == true;
            button.Classes.Set("on", active);
            button.IsEnabled = player.CanOpenStats;
            any |= active;
        }
        Clear.IsVisible = any;
        Clear.IsEnabled = player.CanOpenStats;
    }

    bool Target(out LivePlayer player)
    {
        if (DataContext is LivePlayer live)
        {
            player = live;
            return PlayerLinks.IsKnown(live.Name);
        }
        player = new LivePlayer();
        return false;
    }
}
