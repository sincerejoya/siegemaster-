using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SiegeSlim.Core;

namespace SiegeSlim.Controls;

public static class OperatorArt
{
    static readonly Dictionary<string, Bitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Bitmap? Get(string? name)
    {
        var key = Key(name);
        if (key.Length == 0) return null;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var uri = new Uri("avares://SiegeSlim/Assets/operators/" + key + ".png");
        if (!AssetLoader.Exists(uri))
        {
            Cache[key] = null;
            return null;
        }
        var bitmap = new Bitmap(AssetLoader.Open(uri));
        Cache[key] = bitmap;
        return bitmap;
    }

    public static string Key(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "?" or "—" or "-") return "";
        var chars = new List<char>();
        foreach (var raw in name.Trim().ToLowerInvariant())
        {
            var c = raw switch
            {
                'ä' or 'á' or 'à' or 'ã' => 'a',
                'é' or 'è' or 'ê' => 'e',
                'ö' or 'ø' or 'ó' => 'o',
                'ü' or 'ú' => 'u',
                'ñ' => 'n',
                _ => raw,
            };
            if (char.IsLetterOrDigit(c)) chars.Add(c);
        }
        return new string(chars.ToArray());
    }
}

public class OperatorIcon : Control
{
    public static readonly StyledProperty<string?> OperatorProperty =
        AvaloniaProperty.Register<OperatorIcon, string?>(nameof(Operator));

    public string? Operator
    {
        get => GetValue(OperatorProperty);
        set => SetValue(OperatorProperty, value);
    }

    static OperatorIcon() => AffectsRender<OperatorIcon>(OperatorProperty);

    public override void Render(DrawingContext context)
    {
        var box = new Rect(Bounds.Size);
        var bitmap = OperatorArt.Get(Operator);
        if (bitmap is not null)
        {
            context.DrawImage(bitmap, box);
            return;
        }
        context.DrawEllipse(new SolidColorBrush(Color.Parse("#2a2c33")), null, box.Center, box.Width / 2, box.Height / 2);
        var letter = string.IsNullOrWhiteSpace(Operator) || Operator is "?" or "—" ? "?" : Operator!.Trim()[0].ToString().ToUpperInvariant();
        var text = new FormattedText(letter, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Inter"), Math.Max(9, box.Height * 0.45), Brushes.White);
        context.DrawText(text, new Point((box.Width - text.Width) / 2, (box.Height - text.Height) / 2));
    }
}

public class OperatorPair : Control
{
    public static readonly StyledProperty<string?> NamesProperty =
        AvaloniaProperty.Register<OperatorPair, string?>(nameof(Names));

    public string? Names
    {
        get => GetValue(NamesProperty);
        set => SetValue(NamesProperty, value);
    }

    static OperatorPair() => AffectsRender<OperatorPair>(NamesProperty);

    public override void Render(DrawingContext context)
    {
        var parts = (Names ?? "").Split([',', '·', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var size = Math.Min(Bounds.Height, 18);
        if (size < 4) return;
        for (var i = 0; i < Math.Min(2, parts.Length); i++)
        {
            var bitmap = OperatorArt.Get(parts[i]);
            var rect = new Rect(i * (size + 3), (Bounds.Height - size) / 2, size, size);
            if (bitmap is not null) context.DrawImage(bitmap, rect);
        }
    }
}

public class RankBadge : Control
{
    public static readonly StyledProperty<string?> RankProperty =
        AvaloniaProperty.Register<RankBadge, string?>(nameof(Rank));
    public static readonly StyledProperty<string?> ColorProperty =
        AvaloniaProperty.Register<RankBadge, string?>(nameof(Color), "#8b8d93");

    public string? Rank { get => GetValue(RankProperty); set => SetValue(RankProperty, value); }
    public string? Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    static RankBadge() => AffectsRender<RankBadge>(RankProperty, ColorProperty);

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 4 || h < 4) return;
        var fill = Parse(Color);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(w * 0.5, h * 0.04), true);
            g.LineTo(new Point(w * 0.92, h * 0.18));
            g.LineTo(new Point(w * 0.84, h * 0.62));
            g.LineTo(new Point(w * 0.5, h * 0.96));
            g.LineTo(new Point(w * 0.16, h * 0.62));
            g.LineTo(new Point(w * 0.08, h * 0.18));
            g.EndFigure(true);
        }
        context.DrawGeometry(new SolidColorBrush(fill), new Pen(new SolidColorBrush(Avalonia.Media.Color.FromArgb(180, 0, 0, 0)), 1), geo);
        var numeral = Numeral(Rank);
        var text = new FormattedText(numeral, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Inter", FontStyle.Normal, FontWeight.Bold), Math.Max(8, h * 0.34), Brushes.White);
        context.DrawText(text, new Point((w - text.Width) / 2, h * 0.34));
    }

    static string Numeral(string? rank)
    {
        if (string.IsNullOrWhiteSpace(rank) || rank is "?" or "—") return "·";
        var text = rank.ToLowerInvariant();
        if (text.Contains("champion")) return "★";
        if (text.EndsWith(" v") || text.EndsWith(" 5")) return "V";
        if (text.Contains("iv") || text.EndsWith(" 4")) return "IV";
        if (text.Contains("iii") || text.EndsWith(" 3")) return "III";
        if (text.Contains("ii") || text.EndsWith(" 2")) return "II";
        if (text.Contains(" i") || text.EndsWith(" 1")) return "I";
        return rank.Length <= 2 ? rank.ToUpperInvariant() : rank[..1].ToUpperInvariant();
    }

    static Color Parse(string? hex)
    {
        try { return string.IsNullOrWhiteSpace(hex) ? Avalonia.Media.Color.Parse("#8b8d93") : Avalonia.Media.Color.Parse(hex); }
        catch (FormatException) { return Avalonia.Media.Color.Parse("#8b8d93"); }
    }
}

public class PlatformMark : Control
{
    public static readonly StyledProperty<string?> PlatformProperty =
        AvaloniaProperty.Register<PlatformMark, string?>(nameof(Platform), "PC");

    public string? Platform { get => GetValue(PlatformProperty); set => SetValue(PlatformProperty, value); }
    static PlatformMark() => AffectsRender<PlatformMark>(PlatformProperty);

    public override void Render(DrawingContext context)
    {
        var label = (Platform ?? "PC").ToUpperInvariant();
        if (label is "UPLAY" or "PC") label = "PC";
        else if (label is "PSN" or "PS4" or "PS5" or "PLAYSTATION") label = "PS";
        else if (label.StartsWith("X")) label = "XB";
        var bg = label switch
        {
            "PS" => "#2a3d66",
            "XB" => "#1d4a32",
            _ => "#2c3138",
        };
        var rect = new Rect(0, 0, Bounds.Width, Bounds.Height);
        context.FillRectangle(new SolidColorBrush(Color.Parse(bg)), rect, 3);
        var text = new FormattedText(label, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Inter", FontStyle.Normal, FontWeight.SemiBold), Math.Max(8, Bounds.Height * 0.55), Brushes.White);
        context.DrawText(text, new Point((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }
}

public class MapThumb : Control
{
    public static readonly StyledProperty<string?> MapProperty =
        AvaloniaProperty.Register<MapThumb, string?>(nameof(Map));

    static readonly Dictionary<string, Bitmap?> Images = new(StringComparer.OrdinalIgnoreCase);

    public string? Map { get => GetValue(MapProperty); set => SetValue(MapProperty, value); }
    static MapThumb() => AffectsRender<MapThumb>(MapProperty);

    public override void Render(DrawingContext context)
    {
        var dest = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (dest.Width < 2 || dest.Height < 2) return;
        using var clip = context.PushClip(new RoundedRect(dest, 4));
        var bitmap = ImageFor(Map);
        if (bitmap is not null)
        {
            context.DrawImage(bitmap, Cover(bitmap.PixelSize, dest), dest);
            return;
        }
        var name = Map ?? "";
        var (top, bottom) = Palette(name);
        context.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) },
        }, dest);
    }

    static Bitmap? ImageFor(string? name)
    {
        var key = MapThumbnails.Key(name);
        if (key is null) return null;
        if (Images.TryGetValue(key, out var cached)) return cached;
        Bitmap? loaded = null;
        var uri = new Uri("avares://SiegeSlim/Assets/maps/" + key + ".jpg");
        if (AssetLoader.Exists(uri))
        {
            using var stream = AssetLoader.Open(uri);
            loaded = new Bitmap(stream);
        }
        Images[key] = loaded;
        return loaded;
    }

    static Rect Cover(PixelSize pixels, Rect dest)
    {
        double bw = pixels.Width;
        double bh = pixels.Height;
        if (bw < 1 || bh < 1) return new Rect(0, 0, 1, 1);
        var destRatio = dest.Width / dest.Height;
        var srcRatio = bw / bh;
        if (srcRatio > destRatio)
        {
            var width = bh * destRatio;
            return new Rect((bw - width) / 2, 0, width, bh);
        }
        var height = bw / destRatio;
        return new Rect(0, (bh - height) / 2, bw, height);
    }

    static (Color Top, Color Bottom) Palette(string name)
    {
        var key = name.ToLowerInvariant();
        if (key.Contains("bank")) return (Color.Parse("#3d4d63"), Color.Parse("#1b2430"));
        if (key.Contains("kanal")) return (Color.Parse("#3a5c62"), Color.Parse("#162428"));
        if (key.Contains("club")) return (Color.Parse("#5a4030"), Color.Parse("#241810"));
        if (key.Contains("chalet")) return (Color.Parse("#4d5a68"), Color.Parse("#1c242c"));
        if (key.Contains("oregon")) return (Color.Parse("#5a4a30"), Color.Parse("#241c12"));
        if (key.Contains("kafe") || key.Contains("cafe")) return (Color.Parse("#5a3840"), Color.Parse("#241418"));
        if (key.Contains("coast")) return (Color.Parse("#2f5d66"), Color.Parse("#102428"));
        var n = Math.Abs(name.GetHashCode());
        return (Color.FromRgb((byte)(40 + n % 40), (byte)(48 + (n >> 4) % 40), (byte)(60 + (n >> 8) % 30)), Color.Parse("#14161a"));
    }
}

public class AvatarView : Control
{
    public static readonly StyledProperty<string?> PlayerProperty =
        AvaloniaProperty.Register<AvatarView, string?>(nameof(Player));
    public static readonly StyledProperty<string?> UrlProperty =
        AvaloniaProperty.Register<AvatarView, string?>(nameof(Url));

    static readonly Dictionary<string, Bitmap> Memory = new(StringComparer.Ordinal);

    public string? Player { get => GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }
    public string? Url { get => GetValue(UrlProperty); set => SetValue(UrlProperty, value); }

    Bitmap? _remote;
    int _token;

    static AvatarView() => AffectsRender<AvatarView>(PlayerProperty, UrlProperty);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == UrlProperty) _ = LoadAsync(Url);
    }

    async Task LoadAsync(string? url)
    {
        var token = ++_token;
        if (string.IsNullOrWhiteSpace(url))
        {
            _remote = null;
            InvalidateVisual();
            return;
        }
        if (Memory.TryGetValue(url, out var cached))
        {
            _remote = cached;
            InvalidateVisual();
            return;
        }
        var bytes = await ImageCache.Shared.GetAsync(url, CancellationToken.None).ConfigureAwait(false);
        if (token != _token) return;
        Bitmap? bitmap = null;
        if (bytes is { Length: > 32 })
        {
            try { bitmap = new Bitmap(new MemoryStream(bytes)); }
            catch (Exception) { bitmap = null; }
        }
        if (bitmap is not null) Memory[url] = bitmap;
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (token != _token) return;
            _remote = bitmap;
            InvalidateVisual();
        });
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 2 || h < 2) return;
        var clip = new EllipseGeometry(new Rect(0, 0, w, h));
        using var _ = context.PushGeometryClip(clip);
        if (_remote is not null)
        {
            context.DrawImage(_remote, new Rect(0, 0, w, h));
            return;
        }
        DrawFallback(context, w, h, Player);
    }

    public static void DrawFallback(DrawingContext context, double w, double h, string? name)
    {
        var hue = Math.Abs((name ?? "?").GetHashCode()) % 360;
        var bg = Hsl(hue, 0.28, 0.28);
        var skin = Hsl((hue + 20) % 360, 0.35, 0.62);
        context.FillRectangle(new SolidColorBrush(bg), new Rect(0, 0, w, h));
        context.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Point(w * 0.5, h * 0.95), w * 0.46, h * 0.28);
        context.DrawEllipse(new SolidColorBrush(skin), null, new Point(w * 0.5, h * 0.42), w * 0.22, h * 0.24);
        context.DrawEllipse(new SolidColorBrush(Color.FromArgb(180, 20, 16, 16)), null, new Point(w * 0.5, h * 0.30), w * 0.24, h * 0.16);
    }

    static Color Hsl(int hue, double s, double l)
    {
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(hue / 60d % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = hue switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
