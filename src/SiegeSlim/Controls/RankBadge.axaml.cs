using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SiegeSlim.Core;

namespace SiegeSlim.Controls;

public partial class RankBadge : UserControl
{
    public static readonly StyledProperty<string?> RankProperty =
        AvaloniaProperty.Register<RankBadge, string?>(nameof(Rank));
    public static readonly StyledProperty<string?> ColorProperty =
        AvaloniaProperty.Register<RankBadge, string?>(nameof(Color), "#8b8d93");
    public static readonly StyledProperty<double> EmblemSizeProperty =
        AvaloniaProperty.Register<RankBadge, double>(nameof(EmblemSize), 26);

    static readonly Dictionary<string, Bitmap?> Emblems = new(StringComparer.OrdinalIgnoreCase);

    public string? Rank { get => GetValue(RankProperty); set => SetValue(RankProperty, value); }
    public string? Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public double EmblemSize { get => GetValue(EmblemSizeProperty); set => SetValue(EmblemSizeProperty, value); }

    public RankBadge()
    {
        InitializeComponent();
        Update();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RankProperty || change.Property == ColorProperty || change.Property == EmblemSizeProperty)
            Update();
    }

    void Update()
    {
        if (Icon is null) return;
        var size = EmblemSize < 12 ? 26 : EmblemSize;
        Icon.Width = size;
        Icon.Height = size;
        Icon.Stretch = Stretch.Uniform;
        var mark = RankEmblems.Parse(Rank);
        Icon.Source = Emblem(mark.File);
        if (mark.Place is int place)
        {
            Pill.IsVisible = true;
            Pill.Background = new SolidColorBrush(ParseHex(Color));
            PlaceText.Text = "#" + place;
        }
        else
        {
            Pill.IsVisible = false;
        }
    }

    static Bitmap? Emblem(string file)
    {
        if (Emblems.TryGetValue(file, out var cached)) return cached;
        Bitmap? loaded = null;
        var uri = new Uri("avares://SiegeSlim/Assets/ranks/" + file + ".png");
        if (AssetLoader.Exists(uri))
        {
            using var stream = AssetLoader.Open(uri);
            loaded = new Bitmap(stream);
        }
        Emblems[file] = loaded;
        return loaded;
    }

    static Avalonia.Media.Color ParseHex(string? hex)
    {
        try { return string.IsNullOrWhiteSpace(hex) ? Avalonia.Media.Color.Parse("#8b8d93") : Avalonia.Media.Color.Parse(hex); }
        catch (FormatException) { return Avalonia.Media.Color.Parse("#8b8d93"); }
    }
}
