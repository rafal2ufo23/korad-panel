using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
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
                vm.Log.CollectionChanged += OnLogChanged;
        };
    }

    // Auto-scroll the log to the newest entry.
    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || sender is not System.Collections.IList list || list.Count == 0) return;
        Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(list.Count - 1), DispatcherPriority.Background);
    }
}
