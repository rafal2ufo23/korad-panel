using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using KoradPanel.App.Services;
using KoradPanel.App.ViewModels;

namespace KoradPanel.App.Views;

/// <summary>Programmed test table. Rows are reordered by dragging the handle (live reorder while moving).</summary>
public partial class ProgramTestView : UserControl
{
    private ProgramStepViewModel? _dragged;

    public ProgramTestView() => InitializeComponent();

    private ProgramTestViewModel? Vm => DataContext as ProgramTestViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is not { } vm) return;
        vm.PickOpenPath = PickOpenPathAsync;
        vm.PickSavePath = PickSavePathAsync;
        vm.ConfirmClear = ConfirmClearAsync;
        vm.AskSaveChanges = () => AskSaveChangesAsync(TopLevel.GetTopLevel(this) as Window);
        vm.AskClearChart = AskClearChartAsync;
    }

    private static readonly FilePickerFileType ProgramFileType =
        new("KORAD Panel program") { Patterns = [$"*.{ProgramFile.Extension}"] };

    private async Task<string?> PickOpenPathAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("Prog.OpenTitle"),
            AllowMultiple = false,
            FileTypeFilter = [ProgramFileType, FilePickerFileTypes.All],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task<string?> PickSavePathAsync(string suggestedName)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("Prog.SaveTitle"),
            SuggestedFileName = suggestedName,
            DefaultExtension = ProgramFile.Extension,
            FileTypeChoices = [ProgramFileType],
        });
        return file?.TryGetLocalPath();
    }

    private async Task<bool> ConfirmClearAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return true;
        var result = await MessageDialog.ShowAsync(owner, Loc.T("Prog.ClearTitle"), Loc.T("Prog.ClearConfirm"),
            new DialogButton(Loc.T("Dlg.Delete"), "yes"),
            new DialogButton(Loc.T("Dlg.Cancel"), "no", IsDefault: true, IsCancel: true));
        return result == "yes";
    }

    private async Task<bool> AskClearChartAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return false;
        var result = await MessageDialog.ShowAsync(owner, Loc.T("Prog.ClearChartTitle"), Loc.T("Prog.ClearChartMessage"),
            new DialogButton(Loc.T("Dlg.Yes"), "yes", IsDefault: true),
            new DialogButton(Loc.T("Dlg.No"), "no", IsCancel: true));
        return result == "yes";
    }

    /// <summary>"Save changes?" dialog (also used by the main window when closing).</summary>
    public static async Task<SaveChoice> AskSaveChangesAsync(Window? owner)
    {
        if (owner is null) return SaveChoice.Discard;
        var result = await MessageDialog.ShowAsync(owner, Loc.T("Prog.UnsavedTitle"), Loc.T("Prog.UnsavedMessage"),
            new DialogButton(Loc.T("Dlg.Save"), nameof(SaveChoice.Save), IsDefault: true),
            new DialogButton(Loc.T("Dlg.DontSave"), nameof(SaveChoice.Discard)),
            new DialogButton(Loc.T("Dlg.Cancel"), nameof(SaveChoice.Cancel), IsCancel: true));
        return Enum.TryParse<SaveChoice>(result, out var c) ? c : SaveChoice.Cancel;
    }

    private void OnHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control handle || Vm is not { CanEdit: true }) return;
        if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
        _dragged = handle.DataContext as ProgramStepViewModel;
        if (_dragged is null) return;
        e.Pointer.Capture(StepsList);
        e.Handled = true;
    }

    private void OnListMoved(object? sender, PointerEventArgs e)
    {
        if (_dragged is null || Vm is not { } vm) return;
        var y = e.GetPosition(StepsList).Y;
        var target = IndexAt(y);
        var from = vm.Steps.IndexOf(_dragged);
        if (target >= 0 && from >= 0 && target != from) vm.MoveStep(from, target);
    }

    private void OnListReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragged is null) return;
        _dragged = null;
        e.Pointer.Capture(null);
    }

    private void OnListCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _dragged = null;

    /// <summary>Index of the row under the given Y position (relative to the list); clamps to first/last row.</summary>
    private int IndexAt(double y)
    {
        var count = StepsList.ItemCount;
        if (count == 0) return -1;
        for (var i = 0; i < count; i++)
        {
            if (StepsList.ContainerFromIndex(i) is not Control c) continue;
            var top = c.TranslatePoint(new Point(0, 0), StepsList)?.Y ?? 0;
            if (y < top + c.Bounds.Height) return i;
        }
        return count - 1;
    }
}
