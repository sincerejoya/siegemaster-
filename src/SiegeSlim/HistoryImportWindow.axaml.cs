using Avalonia.Controls;
using Avalonia.Interactivity;
using SiegeSlim.Core;

namespace SiegeSlim;

public partial class HistoryImportWindow : Window
{
    readonly Func<string, Task<HistoryImportResult>>? _import;
    readonly Func<Task<string?>>? _browse;
    string _folder = "";
    bool _done;

    public bool Dismissed { get; private set; }

    public HistoryImportWindow() : this(null, null) { }

    public HistoryImportWindow(Func<string, Task<HistoryImportResult>>? import, Func<Task<string?>>? browse)
    {
        _import = import;
        _browse = browse;
        InitializeComponent();
    }

    public void Prepare(string folder, int count)
    {
        _folder = folder;
        FolderBlock.Text = folder;
        Body.Text = "Found " + count + " match files. Import them so rollback checks and past-opponent alerts can use this history? The files stay on this PC and are not sent anywhere.";
        Status.Text = "Accounts are stored by profile id, so an old name on the same account stays with that account.";
    }

    async void ImportClick(object? sender, RoutedEventArgs e)
    {
        if (_import is null || _done) { Close(); return; }
        ImportButton.IsEnabled = false;
        BrowseButton.IsEnabled = false;
        Status.Text = "Reading match files on this PC…";
        var result = await _import(_folder);
        Status.Text = result.Summary();
        _done = true;
        ImportButton.Content = "Done";
        ImportButton.IsEnabled = true;
        LaterButton.IsVisible = false;
        BrowseButton.IsVisible = false;
    }

    async void BrowseClick(object? sender, RoutedEventArgs e)
    {
        if (_browse is null) return;
        var picked = await _browse();
        if (string.IsNullOrWhiteSpace(picked)) return;
        var count = StatsCcHistory.CountFiles(picked);
        Prepare(picked, count);
        if (count == 0) Status.Text = "No match files were in that folder.";
    }

    void LaterClick(object? sender, RoutedEventArgs e)
    {
        Dismissed = !_done;
        Close();
    }
}
