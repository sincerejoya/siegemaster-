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

    public static string Current { get; private set; } = Tactical;
    public static double CurrentHue { get; private set; } = 199;
    public static double CurrentGlow { get; private set; } = 62;
    public static double CurrentOpacity { get; private set; } = 100;
    public static string AccentHex { get; private set; } = "#38BDF8";
    public static string AccentSoftHex { get; private set; } = "#123044";
    public static bool IsGlass => Current == Glass;
    public static bool IsTranslucent => CurrentOpacity < 99.5;

    public readonly record struct Defaults(double Hue, double Glow, double Opacity);

    public static Defaults DefaultFor(string? id) => Normalize(id) switch
    {
        Crimson => new(347, 68, 100),
        Emerald => new(160, 62, 100),
        Glass => new(199, 48, 72),
        Midnight => new(220, 42, 100),
        Violet => new(270, 64, 100),
        Amber => new(38, 66, 100),
        Ice => new(210, 40, 100),
        _ => new(199, 62, 100),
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
        var accent = SkinMath.Hex(CurrentHue, 0.78, 0.55);
        var soft = SkinMath.Hex(CurrentHue, 0.42, 0.14 + 0.06 * glow);
        var border = SkinMath.Hex(CurrentHue, 0.38, 0.22 + 0.16 * glow);
        var hover = SkinMath.Hex(CurrentHue, 0.35, 0.16 + 0.08 * glow);
        var chipBorder = SkinMath.Hex(CurrentHue, 0.28, 0.24 + 0.12 * glow);
        var windowTop = SkinMath.Hex(CurrentHue, 0.18 + 0.55 * glow, 0.035 + 0.22 * glow);
        var windowBase = SkinMath.Hex(CurrentHue, 0.22 * glow, 0.05);
        var card = SkinMath.Hex(CurrentHue, 0.18 * glow, 0.07);
        var cardTop = SkinMath.Hex(CurrentHue, 0.22 * glow, 0.10 + 0.04 * glow);
        var nav = SkinMath.Hex(CurrentHue, 0.16 * glow, 0.06);
        var chip = SkinMath.Hex(CurrentHue, 0.16 * glow, 0.09);
        var input = SkinMath.Hex(CurrentHue, 0.14 * glow, 0.08);
        if (key == Glass)
        {
            cardTop = SkinMath.Hex(CurrentHue, 0.20 * glow, 0.12 + 0.05 * glow);
            windowBase = SkinMath.Hex(CurrentHue, 0.18 * glow, 0.06);
        }
        else if (key == Midnight)
        {
            windowTop = SkinMath.Hex(CurrentHue, 0.16 + 0.28 * glow, 0.03 + 0.10 * glow);
            windowBase = SkinMath.Hex(CurrentHue, 0.14 * glow, 0.035);
            card = SkinMath.Hex(CurrentHue, 0.12 * glow, 0.055);
            cardTop = SkinMath.Hex(CurrentHue, 0.16 * glow, 0.08);
        }
        windowTop = "#070709";
        windowBase = "#070709";
        card = "#0F1014";
        cardTop = "#0F1014";
        nav = "#0B0C10";
        chip = "#12141A";
        input = "#12141A";
        border = SkinMath.Hex(CurrentHue, 0.18, 0.16);
        AccentHex = accent;
        AccentSoftHex = soft;
        var app = Application.Current;
        if (app is null) return;
        var translucent = IsTranslucent;
        var alpha = (byte)Math.Round(255 * (translucent ? CurrentOpacity / 100.0 : 1));
        Set(app, "Skin.Window", translucent ? Brushes.Transparent : Gradient(windowTop, windowBase));
        Set(app, "Skin.Root", translucent ? Tint(windowBase, alpha) : Gradient(windowTop, windowBase));
        Set(app, "Skin.Fg", Solid("#F8FAFC"));
        Set(app, "Skin.Muted", Solid("#B6C2CE"));
        Set(app, "Skin.Accent", Solid(accent));
        Set(app, "Skin.AccentSoft", translucent ? Tint(soft, Math.Max(alpha, (byte)160)) : Solid(soft));
        Set(app, "Skin.Card", translucent ? Tint(cardTop, Math.Max(alpha, (byte)150)) : Gradient(cardTop, card));
        Set(app, "Skin.CardBorder", Solid(border));
        var (lineR, lineG, lineB) = SkinMath.Hsl(CurrentHue, 0.45, 0.62);
        Set(app, "Skin.RowLine", new SolidColorBrush(Color.FromArgb(15, 255, 255, 255)));
        Set(app, "Skin.Good", Solid("#34D399"));
        Set(app, "Skin.Bad", Solid("#FB7185"));
        Set(app, "Skin.Nav", translucent ? Tint(nav, alpha) : Solid(nav));
        Set(app, "Skin.Chip", translucent ? Tint(chip, Math.Max(alpha, (byte)170)) : Solid(chip));
        Set(app, "Skin.ChipBorder", Solid(chipBorder));
        Set(app, "Skin.Input", translucent ? Tint(input, Math.Max(alpha, (byte)180)) : Solid(input));
        Set(app, "Skin.Hover", translucent ? Tint(hover, Math.Max(alpha, (byte)140)) : Solid(hover));
        Set(app, "Skin.Caption", translucent ? Tint(nav, alpha) : Solid(nav));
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
        if (IsTranslucent)
        {
            window.TransparencyLevelHint =
            [
                WindowTransparencyLevel.AcrylicBlur,
                WindowTransparencyLevel.Transparent,
                WindowTransparencyLevel.None,
            ];
            window.Background = Brushes.Transparent;
            window.TransparencyBackgroundFallback = Brushes.Transparent;
        }
        else
        {
            window.TransparencyLevelHint = [WindowTransparencyLevel.None];
            if (Application.Current?.Resources.TryGetResource("Skin.Window", window.ActualThemeVariant, out var brush) == true && brush is IBrush skin)
                window.Background = skin;
        }
        UiDesignTheme.ApplyWindow(window);
    }

    static void Set(Application app, string key, object brush)
    {
        if (app.Resources.ContainsKey(key)) app.Resources[key] = brush;
        else app.Resources.Add(key, brush);
    }

    static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

    static IBrush Tint(string hex, byte alpha)
    {
        var color = Color.Parse(hex);
        return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
    }

    static IBrush Gradient(string top, string bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse(top), 0),
            new GradientStop(Color.Parse(bottom), 0.38),
            new GradientStop(Color.Parse(bottom), 1),
        },
    };
}
