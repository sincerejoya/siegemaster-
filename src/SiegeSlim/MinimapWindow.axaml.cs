using Avalonia.Input;
using Avalonia.Media;

namespace SiegeSlim;

/// <summary>
/// The plan in a corner of the screen. It shows what your team put on the map and nothing else: no positions are read
/// from the game. It only redraws when the plan changes.
/// </summary>
public partial class MinimapWindow : GameWindow
{
    public MinimapWindow() => InitializeComponent();

    public void SetLook(double scale, double opacity)
    {
        Scaler.LayoutTransform = new ScaleTransform(scale, scale);
        Frame.Opacity = opacity;
    }

    void DragMap(object? sender, PointerPressedEventArgs e) => Drag(e);
}