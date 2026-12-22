using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SiegeSlim.Core;

namespace SiegeSlim.Controls;

/// <summary>Opacity pulse for loading placeholders. Stops when hidden, unfocused, or Siege is in front.</summary>
public sealed class SkeletonPulse : Border
{
    readonly DispatcherTimer _timer;
    bool _up = true;

    public SkeletonPulse()
    {
        Height = 14;
        CornerRadius = new CornerRadius(4);
        Background = new SolidColorBrush(Color.Parse("#2a2d34"));
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(520) };
        _timer.Tick += (_, _) => Pulse();
        AttachedToVisualTree += (_, _) => Sync();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) Sync();
        };
    }

    void Sync()
    {
        if (IsVisible && MotionPolicy.Allow(MotionBehaviors.ReduceMotion, MotionBehaviors.WindowActive, false))
            _timer.Start();
        else
        {
            _timer.Stop();
            Opacity = 0.55;
        }
    }

    void Pulse()
    {
        if (!MotionBehaviors.Enabled)
        {
            _timer.Stop();
            Opacity = 0.55;
            return;
        }
        Opacity = _up ? 0.85 : 0.4;
        _up = !_up;
    }
}
