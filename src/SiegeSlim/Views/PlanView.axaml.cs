using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SiegeSlim.Models;

namespace SiegeSlim.Views;

public partial class PlanView : UserControl
{
    Point _labelAt;

    public PlanView()
    {
        InitializeComponent();
        Board.LabelWanted += at =>
        {
            _labelAt = at;
            LabelBox.Text = "";
            Canvas.SetLeft(LabelBox, Math.Min(at.X, Math.Max(0, Board.Bounds.Width - 195)));
            Canvas.SetTop(LabelBox, Math.Min(at.Y, Math.Max(0, Board.Bounds.Height - 36)));
            LabelBox.IsVisible = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => LabelBox.Focus());
        };
    }

    void LabelKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) LabelBox.Text = "";
        if (e.Key is Key.Enter or Key.Escape) FinishLabel();
    }

    void LabelDone(object? sender, RoutedEventArgs e) => FinishLabel();

    void FinishLabel()
    {
        if (!LabelBox.IsVisible) return;
        var text = LabelBox.Text ?? "";
        LabelBox.IsVisible = false;
        Board.AddLabel(_labelAt, text);
    }

    void JobFocus(object? sender, GotFocusEventArgs e)
    {
        if ((sender as Control)?.DataContext is PlanMate mate) mate.Editing = true;
    }

    void JobDone(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: PlanMate { Editing: true } mate } box) return;
        mate.Editing = false;
        mate.Job = box.Text ?? "";
        (DataContext as PlanModel)?.JobEdited?.Invoke(mate);
    }

    void JobKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Board.Focus();
    }

    async void AddFloor(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PlanModel model || TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Floor pictures for " + model.Map,
                AllowMultiple = true,
                FileTypeFilter = [FilePickerFileTypes.ImageAll],
            });
            foreach (var file in files)
                if (file.TryGetLocalPath() is string path) PlanFloors.Add(model.Map, path);
            model.FloorsChanged?.Invoke();
        }
        catch (Exception ex) { AppLog.Write("Floor picture: " + ex.Message); }
    }
}
