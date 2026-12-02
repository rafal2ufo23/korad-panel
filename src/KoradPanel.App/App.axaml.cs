using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using KoradPanel.App.Services;
using KoradPanel.App.ViewModels;
using KoradPanel.App.Views;

namespace KoradPanel.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Controls.NumericUpDownBehavior.Register();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = new SettingsService();
            var vm = new MainWindowViewModel(settings);
            ErrorHandling.InstallUiHandler(ex => vm.AddLog(LogKind.Error, Loc.F("Err.Unexpected", Loc.Error(ex))));
            desktop.MainWindow = new MainWindow { DataContext = vm };
            desktop.ShutdownRequested += (_, _) => vm.Shutdown();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
