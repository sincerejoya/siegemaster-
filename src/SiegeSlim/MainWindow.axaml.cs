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
        DataContextChanged += (_, _) => WatchSetup();
        Opened += async (_, _) =>
        {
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
