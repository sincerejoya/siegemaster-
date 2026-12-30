using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SiegeSlim.Models;

namespace SiegeSlim.Controls;

/// <summary>One team: a colored block with the average K/D beside its player rows.</summary>
public partial class TeamPanel : UserControl
{
    public static readonly StyledProperty<string> LabelProperty = AvaloniaProperty.Register<TeamPanel, string>(nameof(Label), "");
    public static readonly StyledProperty<string> CountLabelProperty = AvaloniaProperty.Register<TeamPanel, string>(nameof(CountLabel), "");
    public static readonly StyledProperty<IReadOnlyList<LivePlayer>?> RowsProperty = AvaloniaProperty.Register<TeamPanel, IReadOnlyList<LivePlayer>?>(nameof(Rows));
    public static readonly StyledProperty<TeamAverages?> AveragesProperty = AvaloniaProperty.Register<TeamPanel, TeamAverages?>(nameof(Averages));
    public static readonly StyledProperty<IBrush?> BlockBrushProperty = AvaloniaProperty.Register<TeamPanel, IBrush?>(nameof(BlockBrush));
    public static readonly StyledProperty<IBrush?> BlockTextBrushProperty = AvaloniaProperty.Register<TeamPanel, IBrush?>(nameof(BlockTextBrush));
    public static readonly StyledProperty<IBrush?> BlockLabelBrushProperty = AvaloniaProperty.Register<TeamPanel, IBrush?>(nameof(BlockLabelBrush));

    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string CountLabel { get => GetValue(CountLabelProperty); set => SetValue(CountLabelProperty, value); }
    public IReadOnlyList<LivePlayer>? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public TeamAverages? Averages { get => GetValue(AveragesProperty); set => SetValue(AveragesProperty, value); }
    public IBrush? BlockBrush { get => GetValue(BlockBrushProperty); set => SetValue(BlockBrushProperty, value); }
    public IBrush? BlockTextBrush { get => GetValue(BlockTextBrushProperty); set => SetValue(BlockTextBrushProperty, value); }
    public IBrush? BlockLabelBrush { get => GetValue(BlockLabelBrushProperty); set => SetValue(BlockLabelBrushProperty, value); }

    public TeamPanel() => InitializeComponent();
}
