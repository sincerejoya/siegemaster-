using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SiegeSlim.Models;

namespace SiegeSlim;

public partial class MainWindow : Window
{
    AccountSetupModel? _setup;

    public MainWindow()
    {
        InitializeComponent();
        SiegeSlim.Controls.MotionBehaviors.Attach(this);
        Activated += (_, _) => SiegeSlim.Controls.MotionBehaviors.WindowActive = true;
        Deactivated += (_, _) => SiegeSlim.Controls.MotionBehaviors.WindowActive = false;
        DataContextChanged += (_, _) =>
        {
            WatchSetup();
            if (DataContext is ShellModel shell)
                shell.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(ShellModel.Nav)) SlideNav();
                    if (e.PropertyName == nameof(ShellModel.Current)) SiegeSlim.Controls.MotionBehaviors.Handoff(ScreenHost);
                    if (e.PropertyName == nameof(ShellModel.AppearanceOpen) && shell.AppearanceOpen)
                    {
                        var card = this.FindControl<Border>("AppearanceCard");
                        if (card is not null) SiegeSlim.Controls.MotionBehaviors.Pop(card, 1, 0);
                    }
                    if (e.PropertyName == nameof(ShellModel.Setup) || shell.Setup.Open)
                    {
                        if (shell.Setup.Open)
                            SiegeSlim.Controls.MotionBehaviors.Pop(AccountCard, 1, 0);
                    }
                };
        };
        Opened += async (_, _) =>
        {
            SlideNav();
            if (AppSession.Current is { } session)
                await session.OfferHistoryImport();
        };
        Closing += (_, e) =>
        {
            if (DataContext is ShellModel shell && !shell.ExitRequested)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty) SyncMaxGlyph();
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

    void ScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source != sender || DataContext is not ShellModel shell) return;
        shell.Setup.Open = false;
        shell.Setup.Refresh();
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

    void SearchKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ShellModel shell) return;
        shell.SearchCommand.Execute((sender as TextBox)?.Text);
    }

    void WatchSetup()
    {
        if (_setup is not null) _setup.PropertyChanged -= SetupChanged;
        _setup = (DataContext as ShellModel)?.Setup;
        if (_setup is not null) _setup.PropertyChanged += SetupChanged;
    }

    void SetupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AccountSetupModel.TwoFactorNeeded) || _setup?.TwoFactorNeeded != true) return;
        AccountTwoFactor.BringIntoView();
        AccountTwoFactor.Focus();
    }

    void TwoFactorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ShellModel shell) return;
        shell.Setup.TwoFactorCommand.Execute(null);
    }

    void SlideNav()
    {
        if (DataContext is not ShellModel shell) return;
        var button = shell.Nav switch
        {
            "boards" => NavBoards,
            "profile" => NavProfile,
            "live" => NavLive,
            "rollbacks" => NavRollbacks,
            _ => NavHome,
        };
        SiegeSlim.Controls.MotionBehaviors.SlidePill(NavPill, NavHost, button);
    }

    void SearchFocused(object? sender, GotFocusEventArgs e)
    {
        SearchBox.Width = 360;
        SearchBox.BorderBrush = Avalonia.Media.Brush.Parse("#e0c48a");
    }

    void SearchBlurred(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SearchBox.Text)) SearchBox.Width = 280;
        SearchBox.ClearValue(TextBox.BorderBrushProperty);
    }

    void UsernameKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ShellModel shell) return;
        shell.Setup.UseUsernameCommand.Execute(null);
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
