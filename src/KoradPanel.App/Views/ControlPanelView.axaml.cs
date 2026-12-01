using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using KoradPanel.App.Services;
using KoradPanel.App.ViewModels;

namespace KoradPanel.App.Views;

public partial class ControlPanelView : UserControl
{
    public ControlPanelView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ControlPanelViewModel vm)
            vm.SaveFileDialog = SaveFileAsync;
    }

    private async Task<Stream?> SaveFileAsync(string suggestedName)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("Chart.ExportTitle"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        return file is null ? null : await file.OpenWriteAsync();
    }
}
