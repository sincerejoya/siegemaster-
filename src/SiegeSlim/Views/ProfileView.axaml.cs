using System.ComponentModel;
using Avalonia.Controls;
using SiegeSlim.Controls;
using SiegeSlim.Models;

namespace SiegeSlim.Views;

public partial class ProfileView : UserControl
{
    ProfileModel? _profile;

    public ProfileView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_profile is not null) _profile.PropertyChanged -= TabChanged;
            _profile = DataContext as ProfileModel;
            if (_profile is not null) _profile.PropertyChanged += TabChanged;
            Slide();
        };
        AttachedToVisualTree += (_, _) => Slide();
    }

    void TabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileModel.Tab)) Slide();
    }

    void Slide()
    {
        if (_profile is null) return;
        var button = _profile.Tab switch
        {
            "Seasons" => TabSeasons,
            "Matches" => TabMatches,
            "Encounters" => TabEncounters,
            "Operators" => TabOperators,
            "Maps" => TabMaps,
            "Alts" => TabAlts,
            _ => TabHome,
        };
        MotionBehaviors.SlidePill(TabPill, TabHost, button);
    }
}
