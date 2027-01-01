using Avalonia.Input;
using Avalonia.Media;

namespace SiegeSlim;

/// <summary>The in-game scoreboard. How it stays above the game is in <see cref="GameWindow"/>.</summary>
public partial class OverlayWindow : GameWindow
{
    public OverlayWindow() => InitializeComponent();

    public void SetLook(double scale, double backdropOpacity)
    {
        Scaler.LayoutTransform = new ScaleTransform(scale, scale);
        Backdrop.Opacity = backdropOpacity;
    }

    void DragOverlay(object? sender, PointerPressedEventArgs e) => Drag(e);
}