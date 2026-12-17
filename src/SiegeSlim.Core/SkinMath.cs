namespace SiegeSlim.Core;

public static class SkinMath
{
    public static (byte R, byte G, byte B) Hsl(double hue, double saturation, double lightness)
    {
        var h = ((hue % 360) + 360) % 360;
        var s = Math.Clamp(saturation, 0, 1);
        var l = Math.Clamp(lightness, 0, 1);
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static string Hex(double hue, double saturation, double lightness)
    {
        var (r, g, b) = Hsl(hue, saturation, lightness);
        return $"#{r:X2}{g:X2}{b:X2}";
    }
}
