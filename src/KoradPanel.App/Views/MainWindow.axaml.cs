using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using KoradPanel.App.Services;
using KoradPanel.App.ViewModels;

namespace KoradPanel.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.Log.CollectionChanged += OnLogChanged;
                vm.Connection.ShowErrorDialog = (title, message) =>
                    MessageDialog.ShowAsync(this, title, message, new DialogButton(Loc.T("Dlg.Ok"), "ok", IsDefault: true, IsCancel: true));
                vm.PropertyChanged += (_, e) =>
                {
                    // After expanding the log show the newest entries.
                    if (e.PropertyName == nameof(MainWindowViewModel.LogExpanded) && vm.LogExpanded && vm.Log.Count > 0)
                        Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(vm.Log.Count - 1), DispatcherPriority.Background);
                };
            }
        };
    }

    private bool _closeConfirmed;

    /// <summary>Asks about unsaved programmed-test changes before the window closes.</summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || e.Cancel || DataContext is not MainWindowViewModel vm || !vm.Program.IsDirty) return;
        e.Cancel = true;
        bool canClose;
        try { canClose = await vm.Program.ConfirmUnsavedAsync(); }
        catch (Exception ex)
        {
            ErrorHandling.WriteCrashLog("closing", ex);
            canClose = true;   // never keep the user from closing because of an error
        }
        if (canClose)
        {
            _closeConfirmed = true;
            Close();
        }
    }

    private async void OnSettingsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        try
        {
            var dialog = new SettingsWindow { DataContext = new SettingsViewModel(vm) };
            await dialog.ShowDialog(this);
        }
        catch (Exception ex)
        {
            vm.AddLog(LogKind.Error, Loc.F("Err.Unexpected", ex.Message));
        }
    }

    // Auto-scroll the log to the newest entry.
    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || sender is not System.Collections.IList list || list.Count == 0) return;
        Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(list.Count - 1), DispatcherPriority.Background);
    }
}
