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
        AffectsRender<TrendChart>(PointsProperty, StrokeProperty, HoverTextProperty);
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
        const double left = 46;
        const double bottom = 18;
        if (w < left + 8 || h < bottom + 8) return;
        var plotW = w - left - 8;
        var plotH = h - bottom - 8;
        Point At(int i)
        {
            var x = pts.Count == 1 ? left + plotW / 2 : left + i * plotW / (pts.Count - 1);
            var y = 6 + (1 - (pts[i].Value - min) / (max - min)) * plotH;
            return new Point(x, y);
        }
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (var i = 0; i < pts.Count; i++)
            {
                var point = At(i);
                if (i == 0) g.BeginFigure(point, false);
                else g.LineTo(point);
            }
        }
        var pen = new Pen(Stroke ?? Brushes.Wheat, 2);
        context.DrawGeometry(null, pen, geometry);
        for (var i = 0; i < pts.Count; i++)
            context.DrawEllipse(Stroke ?? Brushes.Wheat, null, At(i), 3, 3);
        var label = new SolidColorBrush(Color.Parse("#B6C2CE"));
        DrawLabel(context, Text(max), new Point(2, 2), label);
        DrawLabel(context, Text(min), new Point(2, h - bottom - 12), label);
        DrawLabel(context, pts[0].Label, new Point(left, h - 14), label);
        if (pts.Count > 1)
            DrawLabel(context, pts[^1].Label, new Point(w - 36, h - 14), label);
        if (!string.IsNullOrWhiteSpace(HoverText))
            DrawLabel(context, HoverText, new Point(left, 2), new SolidColorBrush(Color.Parse("#F8FAFC")));
    }

    protected override void OnPointerMoved(Avalonia.Input.PointerEventArgs e)
    {
        var pts = Points?.ToList() ?? [];
        if (pts.Count == 0 || Bounds.Width < 8) return;
        var x = e.GetPosition(this).X;
        var index = (int)Math.Clamp(Math.Round((x - 46) / Math.Max(1, Bounds.Width - 54) * (pts.Count - 1)), 0, pts.Count - 1);
        HoverText = pts[index].Label + "  " + Text(pts[index].Value);
        InvalidateVisual();
        base.OnPointerMoved(e);
    }

    public static readonly StyledProperty<string?> HoverTextProperty =
        AvaloniaProperty.Register<TrendChart, string?>(nameof(HoverText));

    public string? HoverText
    {
        get => GetValue(HoverTextProperty);
        set => SetValue(HoverTextProperty, value);
    }

    static string Text(double value) => Math.Abs(value) >= 100 ? value.ToString("0") : value.ToString("0.##");

    static void DrawLabel(DrawingContext context, string? text, Point origin, IBrush brush)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var formatted = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, brush);
        context.DrawText(formatted, origin);
    }
}
