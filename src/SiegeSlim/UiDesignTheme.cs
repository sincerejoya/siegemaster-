using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim;

/// <summary>Shapes, team colors and weights for the three layouts. Hue and opacity come from <see cref="SkinTheme"/>.</summary>
public static class UiDesignTheme
{
    public static string Current { get; private set; } = UiDesigns.TacticalGlass;

    public static void Apply(string? id)
    {
        Current = UiDesigns.Normalize(id);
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
        window.Classes.Set("design-glass", Current == UiDesigns.TacticalGlass);
        window.Classes.Set("design-esports", Current == UiDesigns.EsportsBroadcast);
        window.Classes.Set("design-stealth", Current == UiDesigns.MinimalStealth);
    }

    static void ApplyResources(Application app)
    {
        var esports = Current == UiDesigns.EsportsBroadcast;
        var stealth = Current == UiDesigns.MinimalStealth;
        double radius = esports ? 0 : stealth ? 4 : 12;
        double small = esports ? 0 : stealth ? 3 : 8;
        app.Resources["Design.Radius"] = new CornerRadius(radius);
        app.Resources["Design.RadiusSmall"] = new CornerRadius(small);
        app.Resources["Design.RadiusPill"] = new CornerRadius(esports ? 0 : stealth ? 3 : 999);
        app.Resources["Design.RadiusBlock"] = new CornerRadius(Math.Max(0, radius - 1), 0, 0, Math.Max(0, radius - 1));
        app.Resources["Design.CardStroke"] = Brush(stealth ? "#00FFFFFF" : "#17FFFFFF");
        app.Resources["Design.Line"] = Brush(stealth ? "#0AFFFFFF" : "#12FFFFFF");
        app.Resources["Design.Hover"] = Brush("#0FFFFFFF");
        app.Resources["Design.BlockWidth"] = esports ? 104d : 92d;
        app.Resources["Design.BlockNumber"] = esports ? 38d : stealth ? 26d : 32d;
        app.Resources["Design.NumberWeight"] = esports ? FontWeight.Black : stealth ? FontWeight.SemiBold : FontWeight.Bold;
        Team(app, "A", esports ? ("#2E6BFF", "#1746C8") : ("#2F6FED", "#1B4BB4"), "#6EA8FF", stealth);
        Team(app, "B", esports ? ("#FF6A1F", "#D1440A") : ("#E8692C", "#B34414"), "#FF9C66", stealth);
    }

    static void Team(Application app, string key, (string Top, string Bottom) block, string text, bool stealth)
    {
        app.Resources["Team." + key + ".Block"] = stealth ? Brush("#0AFFFFFF") : new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse(block.Top), 0), new GradientStop(Color.Parse(block.Bottom), 1) },
        };
        app.Resources["Team." + key + ".BlockText"] = Brush(stealth ? text : "#FFFFFF");
        app.Resources["Team." + key + ".BlockLabel"] = Brush(stealth ? "#8B95A3" : "#D9FFFFFF");
        app.Resources["Team." + key + ".Text"] = Brush(text);
    }

    static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
