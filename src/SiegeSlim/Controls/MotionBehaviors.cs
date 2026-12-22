using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SiegeSlim.Core;

namespace SiegeSlim.Controls;

/// <summary>
/// Lightweight pointer motion. Transforms only; skipped when Reduce motion is on,
/// the window is inactive, or Rainbow Six is in the foreground.
/// </summary>
public static class MotionBehaviors
{
    public static bool ReduceMotion { get; set; }
    public static bool WindowActive { get; set; } = true;

    public static bool Enabled => MotionPolicy.Allow(ReduceMotion, WindowActive, GameIsForeground());

    public static void Attach(Control root)
    {
        root.AddHandler(InputElement.PointerPressedEvent, OnPress, handledEventsToo: true);
        root.AddHandler(InputElement.PointerReleasedEvent, OnRelease, handledEventsToo: true);
        root.AddHandler(InputElement.PointerMovedEvent, OnMove, handledEventsToo: true);
        root.AddHandler(InputElement.PointerExitedEvent, OnExit, handledEventsToo: true);
    }

    public static void Pop(Control control, double originX = 0.5, double originY = 0)
    {
        if (!Enabled)
        {
            control.Opacity = 1;
            control.RenderTransform = null;
            return;
        }
        control.RenderTransformOrigin = new RelativePoint(originX, originY, RelativeUnit.Relative);
        control.Opacity = 0;
        control.RenderTransform = TransformOperations.Parse("scale(0.94)");
        control.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(160), Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(160), Easing = new CubicEaseOut() },
        ];
        Dispatcher.UIThread.Post(() =>
        {
            control.Opacity = 1;
            control.RenderTransform = TransformOperations.Parse("scale(1)");
        }, DispatcherPriority.Render);
    }

    public static void Handoff(Control control)
    {
        if (!Enabled) return;
        control.Opacity = 0;
        control.RenderTransform = TransformOperations.Parse("translateY(8px)");
        control.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(160), Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(160), Easing = new CubicEaseOut() },
        ];
        Dispatcher.UIThread.Post(() =>
        {
            control.Opacity = 1;
            control.RenderTransform = TransformOperations.Parse("translateY(0px)");
        }, DispatcherPriority.Render);
    }

    public static void SlidePill(Border pill, Control host, Control selected)
    {
        var point = selected.TranslatePoint(new Point(0, 0), host);
        if (point is null) return;
        pill.Width = selected.Bounds.Width;
        pill.Height = selected.Bounds.Height;
        var transform = pill.RenderTransform as TranslateTransform ?? new TranslateTransform();
        pill.RenderTransform = transform;
        if (Enabled)
        {
            pill.Transitions =
            [
                new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() },
            ];
        }
        transform.X = point.Value.X;
        transform.Y = point.Value.Y;
    }

    static void OnPress(object? sender, PointerPressedEventArgs e)
    {
        if (!Enabled || e.Source is not Visual visual) return;
        var button = FindButton(visual);
        if (button is null) return;
        EnsureScale(button);
        button.RenderTransform = TransformOperations.Parse("scale(0.96)");
    }

    static void OnRelease(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Source is not Visual visual) return;
        var button = FindButton(visual);
        if (button is null) return;
        if (!Enabled)
        {
            button.RenderTransform = null;
            return;
        }
        EnsureScale(button);
        var squash = button.Classes.Contains("nav") || button is ToggleSwitch;
        button.RenderTransform = TransformOperations.Parse(squash ? "scale(1.06, 0.92)" : "scale(1)");
        Dispatcher.UIThread.Post(() => button.RenderTransform = TransformOperations.Parse("scale(1)"), DispatcherPriority.Background);
    }

    static void OnMove(object? sender, PointerEventArgs e)
    {
        if (!Enabled || e.Source is not Visual visual) return;
        var button = FindButton(visual);
        if (button is null || !(button.Classes.Contains("chip") || button.Classes.Contains("iconbtn") || button.Classes.Contains("nav"))) return;
        var point = e.GetPosition(button);
        var dx = Math.Clamp((point.X - button.Bounds.Width / 2) / 8, -4, 4);
        var dy = Math.Clamp((point.Y - button.Bounds.Height / 2) / 8, -3, 3);
        var move = button.RenderTransform as TranslateTransform ?? new TranslateTransform();
        if (button.RenderTransform is not TranslateTransform) button.RenderTransform = move;
        move.X = dx;
        move.Y = dy;
    }

    static void OnExit(object? sender, PointerEventArgs e)
    {
        if (e.Source is not Visual visual) return;
        var button = FindButton(visual);
        if (button?.RenderTransform is TranslateTransform move)
        {
            move.X = 0;
            move.Y = 0;
        }
    }

    static Button? FindButton(Visual visual)
    {
        for (Visual? current = visual; current is not null; current = current.GetVisualParent())
            if (current is Button button) return button;
        return null;
    }

    static void EnsureScale(Control control)
    {
        control.RenderTransformOrigin = RelativePoint.Center;
        control.Transitions =
        [
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(140), Easing = new CubicEaseOut() },
        ];
    }

    static bool GameIsForeground()
    {
        try { return ProcessWatch.GameIsOpen(); }
        catch (Exception) { return false; }
    }
}
