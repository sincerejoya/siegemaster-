using Avalonia;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim;

public static class SkinTheme
{
    public const string Tactical = "tactical";
    public const string Crimson = "crimson";
    public const string Emerald = "emerald";

    public static string Current { get; private set; } = Tactical;
    public static double CurrentHue { get; private set; } = 199;
    public static double CurrentGlow { get; private set; } = 62;
    public static string AccentHex { get; private set; } = "#38BDF8";
    public static string AccentSoftHex { get; private set; } = "#123044";

    public readonly record struct Defaults(double Hue, double Glow);

    public static Defaults DefaultFor(string? id) => Normalize(id) switch
    {
        Crimson => new(347, 68),
        Emerald => new(160, 62),
        _ => new(199, 62),
    };

    public static string DisplayName(string? id) => Normalize(id) switch
    {
        Crimson => "Crimson Champ",
        Emerald => "Emerald Night",
        _ => "Tactical Carbon",
    };

    public static string Normalize(string? id)
    {
        var text = (id ?? "").Trim().ToLowerInvariant();
        return text is Crimson or Emerald or Tactical ? text : Tactical;
    }

    public static void Apply(string? id) 
    {
        var defaults = DefaultFor(id);
        Apply(id, defaults.Hue, defaults.Glow);
    }

    public static void Apply(string? id, double hue, double glowPercent)
    {
        var key = Normalize(id);
        Current = key;
        CurrentHue = ((hue % 360) + 360) % 360;
        CurrentGlow = Math.Clamp(glowPercent, 0, 100);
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
        AccentHex = accent;
        AccentSoftHex = soft;
        var app = Application.Current;
        if (app is null) return;
        Set(app, "Skin.Window", Gradient(windowTop, windowBase));
        Set(app, "Skin.Fg", Solid("#F8FAFC"));
        Set(app, "Skin.Muted", Solid("#B6C2CE"));
        Set(app, "Skin.Accent", Solid(accent));
        Set(app, "Skin.AccentSoft", Solid(soft));
        Set(app, "Skin.Card", Gradient(cardTop, card));
        Set(app, "Skin.CardBorder", Solid(border));
        var (lineR, lineG, lineB) = SkinMath.Hsl(CurrentHue, 0.45, 0.62);
        Set(app, "Skin.RowLine", new SolidColorBrush(Color.FromArgb(80, lineR, lineG, lineB)));
        Set(app, "Skin.Nav", Solid(nav));
        Set(app, "Skin.Chip", Solid(chip));
        Set(app, "Skin.ChipBorder", Solid(chipBorder));
        Set(app, "Skin.Input", Solid(input));
        Set(app, "Skin.Hover", Solid(hover));
        Set(app, "Skin.Caption", Solid(nav));
    }

    static void Set(Application app, string key, object brush)
    {
        if (app.Resources.ContainsKey(key)) app.Resources[key] = brush;
        else app.Resources.Add(key, brush);
    }

    static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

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
