using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SiegeSlim.Models;

namespace SiegeSlim.Views;

public partial class PlanView : UserControl
{
    Point _labelAt;
    PlanMate? _picking;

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

    PlanModel? Model => DataContext as PlanModel;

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
        Model?.JobEdited?.Invoke(mate);
    }

    void JobKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Board.Focus();
    }

    // The operator box opens beside the button that was clicked, and stays inside the window.
    void OpenPicker(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlanMate mate } button || button.TranslatePoint(default, this) is not { } at) return;
        _picking = mate;
        PickerTitle.Text = "Operator for " + mate.Name;
        PickerClear.IsVisible = mate.HasOperator;
        Picker.IsVisible = true;
        PickerCard.Measure(Size.Infinity);
        var size = PickerCard.DesiredSize;
        PickerCard.Margin = new Thickness(Math.Max(8, at.X - size.Width - 8), Math.Clamp(at.Y - 40, 8, Math.Max(8, Bounds.Height - size.Height - 8)), 0, 0);
    }

    void PickOperator(object? sender, RoutedEventArgs e)
    {
        if (_picking is { } mate && sender is Control { DataContext: PlanToken token }) Model?.OperatorPicked?.Invoke(mate, token.Name);
        ClosePicker();
    }

    void ClearOperator(object? sender, RoutedEventArgs e)
    {
        if (_picking is { } mate) Model?.OperatorPicked?.Invoke(mate, "");
        ClosePicker();
    }

    void ClosePicker()
    {
        _picking = null;
        Picker.IsVisible = false;
    }

    void PickerBack(object? sender, PointerPressedEventArgs e) => ClosePicker();
    void Inside(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    void OpenSave(object? sender, RoutedEventArgs e)
    {
        PlayName.Text = "";
        SaveBox.IsVisible = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => PlayName.Focus());
    }

    void SaveKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SavePlay(sender, e);
        else if (e.Key == Key.Escape) SaveBox.IsVisible = false;
    }

    void SavePlay(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(PlayName.Text)) { PlayName.Focus(); return; }
        SaveBox.IsVisible = false;
        Model?.PlaySaved?.Invoke(PlayName.Text);
    }

    void CancelSave(object? sender, RoutedEventArgs e) => SaveBox.IsVisible = false;
    void SaveBack(object? sender, PointerPressedEventArgs e) => SaveBox.IsVisible = false;

    void PeekPlay(object? sender, PointerEventArgs e) => Peek((sender as Control)?.DataContext as PlanPlayRow);

    void UnpeekPlay(object? sender, PointerEventArgs e)
    {
        if ((sender as Control)?.DataContext is PlanPlayRow row) row.Sure = false;
        Peek(null);
    }

    void Peek(PlanPlayRow? row)
    {
        if (Model is not { } model || model.Peek == row) return;
        model.Peek = row;
        model.Refresh();
    }

    async void AddFloor(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model || TopLevel.GetTopLevel(this) is not { } top) return;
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