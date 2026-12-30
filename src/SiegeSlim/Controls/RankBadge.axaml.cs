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

    public static readonly StyledProperty<bool> ShowPlaceProperty =
        AvaloniaProperty.Register<RankBadge, bool>(nameof(ShowPlace), true);

    static readonly Dictionary<string, IImage?> Emblems = new(StringComparer.OrdinalIgnoreCase);

    public string? Rank { get => GetValue(RankProperty); set => SetValue(RankProperty, value); }
    public string? Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public double EmblemSize { get => GetValue(EmblemSizeProperty); set => SetValue(EmblemSizeProperty, value); }

    public bool ShowPlace { get => GetValue(ShowPlaceProperty); set => SetValue(ShowPlaceProperty, value); }

    public RankBadge()
    {
        InitializeComponent();
        Update();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RankProperty || change.Property == ColorProperty || change.Property == EmblemSizeProperty || change.Property == ShowPlaceProperty)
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
        // Players with no rank stay quiet so the real ranks stand out.
        Icon.Opacity = mark.File == "unranked" ? 0.4 : 1;
        if (ShowPlace && mark.Place is int place)
        {
            Pill.IsVisible = true;
            PlaceText.Text = "#" + place;
        }
        else
        {
            Pill.IsVisible = false;
        }
    }

    static IImage? Emblem(string file)
    {
        if (Emblems.TryGetValue(file, out var cached)) return cached;
        IImage? loaded = null;
        var uri = new Uri("avares://SiegeSlim/Assets/ranks/" + file + ".png");
        if (AssetLoader.Exists(uri))
        {
            using var stream = AssetLoader.Open(uri);
            var bitmap = new Bitmap(stream);
            // The art sits in a 500 px square with wide empty sides. Trim them so the emblem fills its cell.
            loaded = bitmap.PixelSize == new PixelSize(500, 500)
                ? new CroppedBitmap(bitmap, new PixelRect(70, 16, 360, 468))
                : bitmap;
        }
        Emblems[file] = loaded;
        return loaded;
    }
}
