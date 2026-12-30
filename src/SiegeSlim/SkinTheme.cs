using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.ApplicationLifetimes;
using SiegeSlim.Core;

namespace SiegeSlim;

public static class SkinTheme
{
    public const string Tactical = "tactical";
    public const string Crimson = "crimson";
    public const string Emerald = "emerald";
    public const string Glass = "glass";
    public const string Midnight = "midnight";
    public const string Violet = "violet";
    public const string Amber = "amber";
    public const string Ice = "ice";
    public const double GlassOpacity = 78;

    public static string Current { get; private set; } = Tactical;
    public static double CurrentHue { get; private set; } = 199;
    public static double CurrentGlow { get; private set; } = 62;
    public static double CurrentOpacity { get; private set; } = GlassOpacity;
    public static string AccentHex { get; private set; } = "#7FE3FF";
    public static string AccentSoftHex { get; private set; } = "#123044";
    public static bool IsGlass => Current == Glass;
    public static bool IsTranslucent => CurrentOpacity < 99.5;

    public readonly record struct Defaults(double Hue, double Glow, double Opacity);

    public static Defaults DefaultFor(string? id) => Normalize(id) switch
    {
        Crimson => new(347, 68, GlassOpacity),
        Emerald => new(160, 62, GlassOpacity),
        Glass => new(199, 48, 76),
        Midnight => new(220, 42, GlassOpacity),
        Violet => new(270, 64, GlassOpacity),
        Amber => new(38, 66, GlassOpacity),
        Ice => new(210, 40, GlassOpacity),
        _ => new(199, 62, GlassOpacity),
    };

    public static string DisplayName(string? id) => Normalize(id) switch
    {
        Crimson => "Crimson Champ",
        Emerald => "Emerald Night",
        Glass => "Glass Frost",
        Midnight => "Midnight",
        Violet => "Violet",
        Amber => "Amber",
        Ice => "Ice",
        _ => "Tactical Carbon",
    };

    public static string Normalize(string? id)
    {
        var text = (id ?? "").Trim().ToLowerInvariant();
        return text is Crimson or Emerald or Tactical or Glass or Midnight or Violet or Amber or Ice ? text : Tactical;
    }

    public static void Apply(string? id)
    {
        var defaults = DefaultFor(id);
        Apply(id, defaults.Hue, defaults.Glow, defaults.Opacity);
    }

    public static void Apply(string? id, double hue, double glowPercent) =>
        Apply(id, hue, glowPercent, CurrentOpacity);

    public static void Apply(string? id, double hue, double glowPercent, double opacityPercent)
    {
        var key = Normalize(id);
        Current = key;
        CurrentHue = ((hue % 360) + 360) % 360;
        CurrentGlow = Math.Clamp(glowPercent, 0, 100);
        CurrentOpacity = UiDesigns.ClampOpacity(opacityPercent);
        var glow = CurrentGlow / 100.0;
        var accent = SkinMath.Hex(CurrentHue, 0.78, 0.62);
        var soft = SkinMath.Hex(CurrentHue, 0.42, 0.14 + 0.06 * glow);
        var hover = SkinMath.Hex(CurrentHue, 0.35, 0.16 + 0.08 * glow);
        var chipBorder = SkinMath.Hex(CurrentHue, 0.28, 0.24 + 0.12 * glow);
        var top = TintSlate("#161C28", CurrentHue, glow);
        var mid = TintSlate("#0C1018", CurrentHue, glow);
        var bottom = TintSlate("#0A0D14", CurrentHue, glow);
        var card = TintSlate("#121722", CurrentHue, glow);
        var nav = TintSlate("#10151E", CurrentHue, glow);
        AccentHex = accent;
        AccentSoftHex = soft;
        var app = Application.Current;
        if (app is null) return;
        var translucent = IsTranslucent;
        var alpha = (byte)Math.Round(255 * (translucent ? CurrentOpacity / 100.0 : 1));
        Set(app, "Skin.Window", translucent ? Brushes.Transparent : Gradient(top, mid, bottom));
        Set(app, "Skin.Root", translucent ? Tint(bottom, alpha) : Gradient(top, mid, bottom));
        Set(app, "Skin.Fg", Solid("#F2F5F9"));
        Set(app, "Skin.Muted", Solid("#A7B1BF"));
        Set(app, "Skin.Accent", Solid(accent));
        Set(app, "Skin.AccentSoft", translucent ? Tint(soft, Math.Max(alpha, (byte)160)) : Solid(soft));
        Set(app, "Skin.Card", translucent ? Tint(card, Math.Max(alpha, (byte)205)) : Solid(card));
        Set(app, "Skin.Menu", Solid(TintSlate("#171D29", CurrentHue, glow)));
        Set(app, "Skin.Faint", Solid("#8590A0"));
        Set(app, "Skin.OnAccent", Solid("#071018"));
        foreach (var shade in new[] { "", "Dark1", "Dark2", "Dark3", "Light1", "Light2", "Light3" })
            Set(app, "SystemAccentColor" + shade, Color.Parse(accent));
        Set(app, "Skin.CardBorder", new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)));
        Set(app, "Skin.RowLine", new SolidColorBrush(Color.FromArgb(9, 255, 255, 255)));
        Set(app, "Skin.Good", Solid("#34D399"));
        Set(app, "Skin.Bad", Solid("#FB7185"));
        Set(app, "Skin.Nav", translucent ? Tint(nav, alpha) : Solid(nav));
        Set(app, "Skin.Chip", translucent ? Tint(card, Math.Max(alpha, (byte)170)) : Solid(card));
        Set(app, "Skin.ChipBorder", Solid(chipBorder));
        Set(app, "Skin.Input", translucent ? Tint(card, Math.Max(alpha, (byte)180)) : Solid(card));
        Set(app, "Skin.Hover", translucent ? Tint(hover, Math.Max(alpha, (byte)140)) : Solid(hover));
        Set(app, "Skin.Caption", translucent ? Tint(nav, alpha) : Solid(nav));
        Set(app, "Glass.Border", new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)));
        Set(app, "Glass.Hairline", new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)));
        Set(app, "Glass.Card", new SolidColorBrush(Color.FromArgb(6, 255, 255, 255)));
        Set(app, "Glass.CardBorder", new SolidColorBrush(Color.FromArgb(15, 255, 255, 255)));
        ApplyWindows();
        UiDesignTheme.Apply(UiDesignTheme.Current);
    }

    public static void ApplyWindows()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        foreach (var window in desktop.Windows)
            ApplyWindow(window);
    }

    public static void ApplyWindow(Window window)
    {
        window.TransparencyLevelHint =
        [
            WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Transparent,
            WindowTransparencyLevel.None,
        ];
        if (IsTranslucent)
        {
            window.Background = Brushes.Transparent;
            window.TransparencyBackgroundFallback = Solid("#0C1018");
        }
        else
        {
            if (Application.Current?.Resources.TryGetResource("Skin.Window", window.ActualThemeVariant, out var brush) == true && brush is IBrush skin)
                window.Background = skin;
            window.TransparencyBackgroundFallback = Solid("#0C1018");
        }
        UiDesignTheme.ApplyWindow(window);
    }

    static void Set(Application app, string key, object value)
    {
        app.Resources[key] = value;
    }

    static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

    static IBrush Tint(string hex, byte alpha)
    {
        var color = Color.Parse(hex);
        return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
    }

    static string TintSlate(string slate, double hue, double glow)
    {
        var baseColor = Color.Parse(slate);
        var accent = Color.Parse(SkinMath.Hex(hue, 0.45, 0.28));
        var mix = 0.06 + 0.10 * glow;
        byte Channel(byte from, byte to) => (byte)Math.Clamp(from + (to - from) * mix, 0, 255);
        return $"#{Channel(baseColor.R, accent.R):X2}{Channel(baseColor.G, accent.G):X2}{Channel(baseColor.B, accent.B):X2}";
    }

    static IBrush Gradient(string top, string mid, string bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse(top), 0),
            new GradientStop(Color.Parse(mid), 0.52),
            new GradientStop(Color.Parse(bottom), 1),
        },
    };
}
