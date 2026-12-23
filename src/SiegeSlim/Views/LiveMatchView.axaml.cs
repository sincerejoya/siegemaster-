using Avalonia;
using Avalonia.Controls;

namespace SiegeSlim.Views;

public partial class LiveMatchView : UserControl
{
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<LiveMatchView, bool>(nameof(Compact));

    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    public LiveMatchView() => InitializeComponent();
}
