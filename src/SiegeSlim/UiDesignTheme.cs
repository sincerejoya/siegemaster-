using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim;

public static class UiDesignTheme
{
    public static string Current { get; private set; } = UiDesigns.TacticalGlass;
    public static bool IsGlass => true;
    public static bool IsEsports => false;
    public static bool IsStealth => false;

    public static string Normalize(string? id) => UiDesigns.TacticalGlass;
    public static string DisplayName(string? id) => "Tactical Glass";

    public static void Apply(string? id)
    {
        Current = UiDesigns.TacticalGlass;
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
        window.Classes.Set("design-glass", true);
        window.Classes.Set("design-esports", false);
        window.Classes.Set("design-stealth", false);
    }

    static void ApplyResources(Application app)
    {
        Set(app, "Design.CardCornerRadius", new CornerRadius(12));
        Set(app, "Design.CardBorderThickness", new Thickness(1));
        Set(app, "Design.CardPadding", new Thickness(0));
        Set(app, "Design.NavCornerRadius", new CornerRadius(8));
        Set(app, "Design.NavBorderThickness", new Thickness(1));
        Set(app, "Design.ChipCornerRadius", new CornerRadius(8));
        Set(app, "Design.TeamStripeWidth", 3d);
        Set(app, "Design.StatFontSize", 14.5d);
        Set(app, "Design.StatFontWeight", FontWeight.SemiBold);
        Set(app, "Design.HeaderFontSize", 12.5d);
        Set(app, "Design.HeaderFontWeight", FontWeight.Bold);
        Set(app, "Design.HeaderLetterSpacing", 1d);
        Set(app, "Design.RowMargin", new Thickness(0));
        Set(app, "Design.ViewMargin", new Thickness(0));
        Set(app, "Design.TeamGap", 8d);
        Set(app, "Design.TeamAStripe", Solid("#5FD8FF"));
        Set(app, "Design.TeamBStripe", Solid("#FF9A5C"));
        Set(app, "Design.Hairline", new SolidColorBrush(Color.FromArgb(9, 255, 255, 255)));
        Set(app, "Design.CardFill", new SolidColorBrush(Color.FromArgb(6, 255, 255, 255)));
        Set(app, "Design.CardStroke", new SolidColorBrush(Color.FromArgb(15, 255, 255, 255)));
    }

    static void Set(Application app, string key, object value)
    {
        if (app.Resources.ContainsKey(key)) app.Resources[key] = value;
        else app.Resources.Add(key, value);
    }

    static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));
}
