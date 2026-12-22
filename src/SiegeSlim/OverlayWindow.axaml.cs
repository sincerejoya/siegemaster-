using Avalonia.Controls;

namespace SiegeSlim;

public partial class OverlayWindow : Window
{
    public OverlayWindow()
    {
        InitializeComponent();
        SkinTheme.ApplyWindow(this);
        SiegeSlim.Controls.MotionBehaviors.Attach(this);
        Closing += (_, e) =>
        {
            if (AppSession.Current is null || AppSession.Current.Shell.ExitRequested) return;
            e.Cancel = true;
            Hide();
        };
    }
}
