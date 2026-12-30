using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SiegeSlim.Models;

namespace SiegeSlim;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SkinTheme.ApplyWindow(this);
        SiegeSlim.Controls.MotionBehaviors.Attach(this);
        Activated += (_, _) => SiegeSlim.Controls.MotionBehaviors.WindowActive = true;
        Deactivated += (_, _) => SiegeSlim.Controls.MotionBehaviors.WindowActive = false;
        Closing += (_, e) =>
        {
            if (DataContext is ShellModel shell && !shell.ExitRequested)
            {
                e.Cancel = true;
                CaptureSafeWindow.Hide(this);
            }
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
        {
            SyncMaxGlyph();
            SyncChrome();
        }
    }

    void ChromeSized(object? sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Height > 1)
            ExtendClientAreaTitleBarHeightHint = e.NewSize.Height;
    }

    void ChromePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || IsInteractive(e.Source)) return;
        if (e.ClickCount >= 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            e.Handled = true;
            return;
        }
        BeginMoveDrag(e);
    }

    void OpenHome(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellModel shell)
            shell.ShowSeasonCommand.Execute(null);
    }

    void MinimizeWindow(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void ToggleMax(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    void CloseWindow(object? sender, RoutedEventArgs e) => Close();

    void SyncMaxGlyph()
    {
        if (MaxGlyph is null || RestoreGlyph is null) return;
        var maxed = WindowState == WindowState.Maximized;
        MaxGlyph.IsVisible = !maxed;
        RestoreGlyph.IsVisible = maxed;
    }

    void SyncChrome()
    {
        if (Shell is null) return;
        var maxed = WindowState == WindowState.Maximized;
        Shell.CornerRadius = maxed ? new CornerRadius(0) : new CornerRadius(16);
        Shell.BorderThickness = maxed ? new Thickness(0) : new Thickness(1);
    }

    static bool IsInteractive(object? source)
    {
        var visual = source as Visual;
        while (visual is not null)
        {
            if (visual is Button or TextBox) return true;
            visual = visual.GetVisualParent();
        }
        return false;
    }
}
