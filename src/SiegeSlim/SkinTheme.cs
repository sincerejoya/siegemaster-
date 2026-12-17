using Avalonia;
using Avalonia.Media;

namespace SiegeSlim;

public static class SkinTheme
{
    public const string Tactical = "tactical";
    public const string Crimson = "crimson";
    public const string Emerald = "emerald";

    public static string Current { get; private set; } = Tactical;
    public static string AccentHex { get; private set; } = "#38BDF8";
    public static string AccentSoftHex { get; private set; } = "#123044";

    public static string DisplayName(string? id) => Normalize(id) switch
    {
        Crimson => "Crimson Champ",
        Emerald => "Emerald Night",
        _ => "Tactical Carbon",
    };

    public static string Next(string? id) => Normalize(id) switch
    {
        Tactical => Crimson,
        Crimson => Emerald,
        _ => Tactical,
    };

    public static string Normalize(string? id)
    {
        var text = (id ?? "").Trim().ToLowerInvariant();
        return text is Crimson or Emerald or Tactical ? text : Tactical;
    }

    public static void Apply(string? id)
    {
        var key = Normalize(id);
        Current = key;
        var palette = Palette(key);
        AccentHex = palette.Accent;
        AccentSoftHex = palette.Soft;
        var app = Application.Current;
        if (app is null) return;
        Set(app, "Skin.Window", Gradient(palette.Glow, palette.Base));
        Set(app, "Skin.Fg", Solid(palette.Fg));
        Set(app, "Skin.Muted", Solid(palette.Muted));
        Set(app, "Skin.Accent", Solid(palette.Accent));
        Set(app, "Skin.AccentSoft", Solid(palette.Soft));
        Set(app, "Skin.Card", Gradient(palette.CardTop, palette.Card));
        Set(app, "Skin.CardBorder", Solid(palette.CardBorder));
        Set(app, "Skin.Nav", Solid(palette.Nav));
        Set(app, "Skin.Chip", Solid(palette.Chip));
        Set(app, "Skin.ChipBorder", Solid(palette.ChipBorder));
        Set(app, "Skin.Input", Solid(palette.Input));
        Set(app, "Skin.Hover", Solid(palette.Hover));
        Set(app, "Skin.Caption", Solid(palette.Nav));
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
        GradientStops = { new GradientStop(Color.Parse(top), 0), new GradientStop(Color.Parse(bottom), 0.42), new GradientStop(Color.Parse(bottom), 1) },
    };

    readonly record struct Colors(
        string Glow, string Base, string Fg, string Muted, string Accent, string Soft,
        string CardTop, string Card, string CardBorder, string Nav, string Chip, string ChipBorder, string Input, string Hover);

    static Colors Palette(string id) => id switch
    {
        Crimson => new(
            "#4A1024", "#10080C", "#FFF1F2", "#C4B4B8", "#F43F5E", "#3A1422",
            "#2A141C", "#160E12", "#6B2436", "#1A1014", "#241418", "#5C2432", "#1C1014", "#3A1822"),
        Emerald => new(
            "#0C3A32", "#061410", "#F8FAFC", "#A7C4BE", "#34D399", "#0F2E28",
            "#14302A", "#0C1816", "#1F6B56", "#0E1C1A", "#122420", "#1E5A4A", "#0E1A18", "#14382E"),
        _ => new(
            "#123048", "#07090D", "#F8FAFC", "#94A3B8", "#38BDF8", "#123044",
            "#1A2836", "#10161E", "#2E4A62", "#121820", "#1A2330", "#2A3E52", "#141C28", "#1C3044"),
    };
}
