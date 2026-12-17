using Avalonia.Controls;

namespace SiegeSlim;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) =>
        {
            if (AppSession.Current is { } session)
                await session.OfferHistoryImport();
        };
        Closing += (_, e) =>
        {
            if (DataContext is Models.ShellModel shell && !shell.ExitRequested)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    void SearchKey(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key != Avalonia.Input.Key.Enter || DataContext is not Models.ShellModel shell) return;
        shell.SearchCommand.Execute((sender as TextBox)?.Text);
    }
}
