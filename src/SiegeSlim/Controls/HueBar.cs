using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace SiegeSlim.Controls;

public class HueBar : Control
{
    public static readonly StyledProperty<double> HueProperty =
        AvaloniaProperty.Register<HueBar, double>(nameof(Hue), 199, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public double Hue
    {
        get => GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    static HueBar()
    {
        AffectsRender<HueBar>(HueProperty);
        HeightProperty.OverrideDefaultValue<HueBar>(28);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 8 || h < 8) return;
        var bar = new Rect(2, (h - 12) / 2, w - 4, 12);
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#FF0000"), 0),
                new GradientStop(Color.Parse("#FFFF00"), 0.17),
                new GradientStop(Color.Parse("#00FF00"), 0.33),
                new GradientStop(Color.Parse("#00FFFF"), 0.5),
                new GradientStop(Color.Parse("#0000FF"), 0.67),
                new GradientStop(Color.Parse("#FF00FF"), 0.83),
                new GradientStop(Color.Parse("#FF0000"), 1),
            },
        };
        context.FillRectangle(brush, bar, 6);
        var x = 8 + (Math.Clamp(Hue, 0, 360) / 360.0) * (w - 16);
        context.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1.5), new Point(x, h / 2), 7, 7);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        SetFrom(e);
        e.Pointer.Capture(this);
        e.Handled = true;
        base.OnPointerPressed(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            SetFrom(e);
        base.OnPointerMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        base.OnPointerReleased(e);
    }

    void SetFrom(PointerEventArgs e)
    {
        if (Bounds.Width < 8) return;
        var x = Math.Clamp(e.GetPosition(this).X, 0, Bounds.Width);
        Hue = Math.Round(x / Bounds.Width * 360);
    }
}
