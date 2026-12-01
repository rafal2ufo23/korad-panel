using Avalonia.Controls;
using KoradPanel.App.ViewModels;

namespace KoradPanel.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is SettingsViewModel vm)
            vm.CloseRequested += (_, _) => Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        // Closing with the title bar button = cancel (no-op after "Zapisz").
        (DataContext as SettingsViewModel)?.Revert();
        base.OnClosed(e);
    }
}
