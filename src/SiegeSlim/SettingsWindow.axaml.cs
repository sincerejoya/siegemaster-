using System.ComponentModel;
using Avalonia.Controls;
using SiegeSlim.Models;

namespace SiegeSlim;

public partial class SettingsWindow : Window
{
    SettingsModel? _settings;

    public SettingsWindow()
    {
        InitializeComponent();
        SkinTheme.ApplyWindow(this);
        SiegeSlim.Controls.MotionBehaviors.Attach(this);
        Activated += (_, _) => SiegeSlim.Controls.MotionBehaviors.WindowActive = true;
        Deactivated += (_, _) => SiegeSlim.Controls.MotionBehaviors.WindowActive = false;
        DataContextChanged += (_, _) =>
        {
            if (_settings is not null) _settings.PropertyChanged -= SettingsChanged;
            _settings = DataContext as SettingsModel;
            if (_settings is not null) _settings.PropertyChanged += SettingsChanged;
        };
    }

    void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsModel.TwoFactorNeeded) || _settings?.TwoFactorNeeded != true) return;
        SettingsTwoFactor.BringIntoView();
        SettingsTwoFactor.Focus();
    }
}
