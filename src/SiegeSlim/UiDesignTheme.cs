using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim;

public static class UiDesignTheme
{
    public static string Current { get; private set; } = UiDesigns.MinimalStealth;
    public static bool IsGlass => Current == UiDesigns.TacticalGlass;
    public static bool IsEsports => Current == UiDesigns.EsportsBroadcast;
    public static bool IsStealth => Current == UiDesigns.MinimalStealth;

    public static string Normalize(string? id) => UiDesigns.Normalize(id);
    public static string DisplayName(string? id) => UiDesigns.DisplayName(id);

    public static void Apply(string? id)
    {
        Current = Normalize(id);
        var app = Application.Current;
        if (app is not null) ApplyResources(app);
        ApplyWindows();
    }

    public static void ApplyWindows()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        foreach (var window in desktop.Windows)
            ApplyWindow(window);
    }

    public static void ApplyWindow(Window window)
    {
        window.Classes.Set("design-glass", IsGlass);
        window.Classes.Set("design-esports", IsEsports);
        window.Classes.Set("design-stealth", IsStealth);
    }

    static void ApplyResources(Application app)
    {
        if (IsEsports)
        {
            Set(app, "Design.CardCornerRadius", new CornerRadius(3));
            Set(app, "Design.CardBorderThickness", new Thickness(1));
            Set(app, "Design.CardPadding", new Thickness(8, 6));
            Set(app, "Design.NavCornerRadius", new CornerRadius(0));
            Set(app, "Design.NavBorderThickness", new Thickness(0, 0, 0, 2));
            Set(app, "Design.ChipCornerRadius", new CornerRadius(3));
            Set(app, "Design.TeamStripeWidth", 3d);
            Set(app, "Design.StatFontSize", 12.5d);
            Set(app, "Design.StatFontWeight", FontWeight.SemiBold);
            Set(app, "Design.HeaderFontSize", 11d);
            Set(app, "Design.HeaderFontWeight", FontWeight.Bold);
            Set(app, "Design.HeaderLetterSpacing", 1.1d);
            Set(app, "Design.RowMargin", new Thickness(0, 2));
            Set(app, "Design.ViewMargin", new Thickness(8));
            Set(app, "Design.TeamGap", 4d);
        }
        else if (IsStealth)
        {
            Set(app, "Design.CardCornerRadius", new CornerRadius(0));
            Set(app, "Design.CardBorderThickness", new Thickness(0, 0, 0, 1));
            Set(app, "Design.CardPadding", new Thickness(4, 6));
            Set(app, "Design.NavCornerRadius", new CornerRadius(999));
            Set(app, "Design.NavBorderThickness", new Thickness(0));
            Set(app, "Design.ChipCornerRadius", new CornerRadius(999));
            Set(app, "Design.TeamStripeWidth", 0d);
            Set(app, "Design.StatFontSize", 13d);
            Set(app, "Design.StatFontWeight", FontWeight.Medium);
            Set(app, "Design.HeaderFontSize", 11d);
            Set(app, "Design.HeaderFontWeight", FontWeight.Medium);
            Set(app, "Design.HeaderLetterSpacing", 0.2d);
            Set(app, "Design.RowMargin", new Thickness(0, 3));
            Set(app, "Design.ViewMargin", new Thickness(10, 8));
            Set(app, "Design.TeamGap", 2d);
        }
        else
        {
            Set(app, "Design.CardCornerRadius", new CornerRadius(12));
            Set(app, "Design.CardBorderThickness", new Thickness(1));
            Set(app, "Design.CardPadding", new Thickness(12));
            Set(app, "Design.NavCornerRadius", new CornerRadius(8));
            Set(app, "Design.NavBorderThickness", new Thickness(0));
            Set(app, "Design.ChipCornerRadius", new CornerRadius(8));
            Set(app, "Design.TeamStripeWidth", 0d);
            Set(app, "Design.StatFontSize", 14.5d);
            Set(app, "Design.StatFontWeight", FontWeight.SemiBold);
            Set(app, "Design.HeaderFontSize", 12d);
            Set(app, "Design.HeaderFontWeight", FontWeight.SemiBold);
            Set(app, "Design.HeaderLetterSpacing", 0d);
            Set(app, "Design.RowMargin", new Thickness(0, 5));
            Set(app, "Design.ViewMargin", new Thickness(12));
            Set(app, "Design.TeamGap", 8d);
        }

        Set(app, "Design.TeamAStripe", Solid(SkinTheme.AccentHex));
        var enemy = SkinMath.Hex(38 + (SkinTheme.CurrentHue - 199) * 0.12, 0.78, 0.54);
        Set(app, "Design.TeamBStripe", Solid(enemy));
        Set(app, "Design.Hairline", app.Resources.TryGetResource("Skin.RowLine", app.ActualThemeVariant, out var line) && line is IBrush brush
            ? brush
            : Solid("#33FFFFFF"));
        if (IsStealth)
        {
            Set(app, "Design.CardFill", Brushes.Transparent);
            Set(app, "Design.CardStroke", app.Resources.TryGetResource("Skin.RowLine", app.ActualThemeVariant, out var hair) && hair is IBrush hairBrush
                ? hairBrush
                : Solid("#33FFFFFF"));
        }
        else
        {
            Set(app, "Design.CardFill", app.Resources.TryGetResource("Skin.Card", app.ActualThemeVariant, out var card) && card is IBrush cardBrush
                ? cardBrush
                : Solid("#14181C"));
            Set(app, "Design.CardStroke", app.Resources.TryGetResource("Skin.CardBorder", app.ActualThemeVariant, out var stroke) && stroke is IBrush strokeBrush
                ? strokeBrush
                : Solid("#2A3340"));
        }
    }

    static void Set(Application app, string key, object value)
    {
        if (app.Resources.ContainsKey(key)) app.Resources[key] = value;
        else app.Resources.Add(key, value);
    }

    static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));
}
