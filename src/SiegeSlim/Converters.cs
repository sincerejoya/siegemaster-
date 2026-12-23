using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SiegeSlim;

public sealed class HexBrushConverter : IValueConverter
{
    public static readonly HexBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value as string;
        if (string.IsNullOrWhiteSpace(text)) return new SolidColorBrush(Color.Parse("#8b8d93"));
        try { return new SolidColorBrush(Color.Parse(text)); }
        catch (FormatException) { return new SolidColorBrush(Color.Parse("#8b8d93")); }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class NavBrushConverter : IValueConverter
{
    public bool Background { get; set; }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var on = string.Equals(value as string, parameter as string, StringComparison.Ordinal);
        if (Background) return new SolidColorBrush(Color.Parse(on ? SkinTheme.AccentSoftHex : "#00000000"));
        return new SolidColorBrush(Color.Parse(on ? SkinTheme.AccentHex : "#C8D0D8"));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class NavLineConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var on = string.Equals(value as string, parameter as string, StringComparison.Ordinal);
        return new SolidColorBrush(Color.Parse(on ? SkinTheme.AccentHex : "#00000000"));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class BoolBrushConverter : IValueConverter
{
    public static readonly BoolBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var up = value is true;
        return new SolidColorBrush(Color.Parse(up ? "#3dcc7a" : "#f05252"));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
