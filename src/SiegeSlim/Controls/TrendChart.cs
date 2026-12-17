using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim.Controls;

public class TrendChart : Control
{
    public static readonly StyledProperty<IEnumerable<ChartPoint>?> PointsProperty =
        AvaloniaProperty.Register<TrendChart, IEnumerable<ChartPoint>?>(nameof(Points));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<TrendChart, IBrush?>(nameof(Stroke), new SolidColorBrush(Color.Parse("#e0c48a")));

    public IEnumerable<ChartPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    static TrendChart()
    {
        AffectsRender<TrendChart>(PointsProperty, StrokeProperty);
    }

    public override void Render(DrawingContext context)
    {
        var pts = Points?.ToList() ?? [];
        context.FillRectangle(new SolidColorBrush(Color.Parse("#14161a")), new Rect(Bounds.Size));
        if (pts.Count == 0) return;
        var min = pts.Min(p => p.Value);
        var max = pts.Max(p => p.Value);
        if (Math.Abs(max - min) < 0.001) { min -= 1; max += 1; }
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 4 || h < 4) return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (var i = 0; i < pts.Count; i++)
            {
                var x = pts.Count == 1 ? w / 2 : i * (w - 8) / (pts.Count - 1) + 4;
                var y = 6 + (1 - (pts[i].Value - min) / (max - min)) * (h - 16);
                if (i == 0) g.BeginFigure(new Point(x, y), false);
                else g.LineTo(new Point(x, y));
            }
        }
        context.DrawGeometry(null, new Pen(Stroke ?? Brushes.Wheat, 2), geometry);
        for (var i = 0; i < pts.Count; i++)
        {
            var x = pts.Count == 1 ? w / 2 : i * (w - 8) / (pts.Count - 1) + 4;
            var y = 6 + (1 - (pts[i].Value - min) / (max - min)) * (h - 16);
            context.DrawEllipse(Stroke ?? Brushes.Wheat, null, new Point(x, y), 3, 3);
        }
    }
}
