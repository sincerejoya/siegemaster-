namespace SiegeSlim.Core;

/// <summary>
/// The "watch here" cone. It is a mark with three points: where the person stands and the two far corners.
/// Apps from before cones only look at the first point and show their old icon there.
/// Sizes here are in drawn pixels, because a floor picture is not square.
/// </summary>
public readonly record struct PlanCone(double X, double Y, double Aim, double Reach, double Half)
{
    public const double DefaultHalf = Math.PI / 6;
    public const double MinHalf = Math.PI / 36, MaxHalf = Math.PI * 4 / 9;

    public static bool Has(PlanItem item) => item is { Kind: PlanItem.Mark, Text: "hold", Points.Length: >= 6 };

    public static PlanCone Read(double[] points, double width, double height)
    {
        double x = points[0] * width, y = points[1] * height;
        double ax = points[2] * width - x, ay = points[3] * height - y, bx = points[4] * width - x, by = points[5] * height - y;
        var half = Math.Atan2(ax * by - ay * bx, ax * bx + ay * by) / 2;
        return new PlanCone(x, y, Math.Atan2(ay, ax) + half, (Math.Sqrt(ax * ax + ay * ay) + Math.Sqrt(bx * bx + by * by)) / 2, Math.Clamp(Math.Abs(half), MinHalf, MaxHalf));
    }

    public (double X, double Y) Corner(int side) => (X + Reach * Math.Cos(Aim + side * Half), Y + Reach * Math.Sin(Aim + side * Half));

    /// <summary>The cone as points to save. A cone that would leave the picture gets shorter, and keeps its angle.</summary>
    public double[] Write(double width, double height)
    {
        var cone = this with { Half = Math.Clamp(Half, MinHalf, MaxHalf), Reach = Math.Max(8, Reach) };
        bool Fits((double X, double Y) p) => p.X >= 0 && p.Y >= 0 && p.X <= width && p.Y <= height;
        while (cone.Reach > 8 && !(Fits(cone.Corner(-1)) && Fits(cone.Corner(1)))) cone = cone with { Reach = cone.Reach * 0.95 };
        var (a, b) = (cone.Corner(-1), cone.Corner(1));
        return [Share(X, width), Share(Y, height), Share(a.X, width), Share(a.Y, height), Share(b.X, width), Share(b.Y, height)];

        static double Share(double value, double of) => Math.Round(Math.Clamp(value / of, 0, 1), 4);
    }

    public bool Covers(double x, double y)
    {
        double dx = x - X, dy = y - Y;
        var off = Math.IEEERemainder(Math.Atan2(dy, dx) - Aim, 2 * Math.PI);
        return dx * dx + dy * dy <= Reach * Reach && Math.Abs(off) <= Half;
    }
}