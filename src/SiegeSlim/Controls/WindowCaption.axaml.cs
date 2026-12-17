using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SiegeSlim.Controls;

public partial class WindowCaption : UserControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<WindowCaption, string>(nameof(Title), "SiegeMaster");

    public static readonly StyledProperty<string> SubtitleProperty =
        AvaloniaProperty.Register<WindowCaption, string>(nameof(Subtitle), "");

    public static readonly StyledProperty<bool> ShowMaximizeProperty =
        AvaloniaProperty.Register<WindowCaption, bool>(nameof(ShowMaximize), true);

    public static readonly StyledProperty<bool> HasSubtitleProperty =
        AvaloniaProperty.Register<WindowCaption, bool>(nameof(HasSubtitle));

    Window? _window;

    public WindowCaption() => InitializeComponent();

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public bool HasSubtitle
    {
        get => GetValue(HasSubtitleProperty);
        private set => SetValue(HasSubtitleProperty, value);
    }

    public bool ShowMaximize
    {
        get => GetValue(ShowMaximizeProperty);
        set => SetValue(ShowMaximizeProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SubtitleProperty)
            HasSubtitle = !string.IsNullOrWhiteSpace(Subtitle);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = this.FindAncestorOfType<Window>() ?? TopLevel.GetTopLevel(this) as Window;
        if (_window is null) return;
        _window.ExtendClientAreaToDecorationsHint = true;
        _window.ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
        if (_window.ExtendClientAreaTitleBarHeightHint < 1)
            _window.ExtendClientAreaTitleBarHeightHint = 40;
        _window.PropertyChanged += WindowChanged;
        SyncMaxGlyph();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window is not null) _window.PropertyChanged -= WindowChanged;
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty) SyncMaxGlyph();
    }

    void ChromeSized(object? sender, SizeChangedEventArgs e)
    {
        if (_window is not null && e.NewSize.Height > 1)
            _window.ExtendClientAreaTitleBarHeightHint = e.NewSize.Height;
    }

    void ChromePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_window is null) return;
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed || IsInteractive(e.Source)) return;
        if (e.ClickCount >= 2 && _window.CanResize && ShowMaximize)
        {
            _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            e.Handled = true;
            return;
        }
        _window.BeginMoveDrag(e);
    }

    void MinimizeWindow(object? sender, RoutedEventArgs e)
    {
        if (_window is not null) _window.WindowState = WindowState.Minimized;
    }

    void ToggleMax(object? sender, RoutedEventArgs e)
    {
        if (_window is null || !_window.CanResize) return;
        _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    void CloseWindow(object? sender, RoutedEventArgs e) => _window?.Close();

    void SyncMaxGlyph()
    {
        if (_window is null) return;
        var maxed = _window.WindowState == WindowState.Maximized;
        MaxGlyph.IsVisible = !maxed;
        RestoreGlyph.IsVisible = maxed;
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
