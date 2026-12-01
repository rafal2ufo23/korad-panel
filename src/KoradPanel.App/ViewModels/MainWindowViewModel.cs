using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KoradPanel.App.Services;

namespace KoradPanel.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private const int MaxLogEntries = 2000;
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;

    public MainWindowViewModel(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _settings = settingsService.Load();
        AddLog(LogKind.Info, $"KORAD Panel {Version} — ustawienia: {_settingsService.FilePath}");
        Connection = new ConnectionViewModel(_settings.Serial, AddLog);
        Connection.ConnectionChanged += (_, _) => SaveSettings();
    }

    /// <summary>Design-time constructor.</summary>
    public MainWindowViewModel() : this(new SettingsService()) { }

    public ConnectionViewModel Connection { get; }

    public ObservableCollection<LogEntry> Log { get; } = [];

    [ObservableProperty] private bool _logTraffic = true;

    public string Title => $"KORAD Panel {Version}";

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    public void AddLog(LogKind kind, string message)
    {
        if (!LogTraffic && kind is LogKind.Tx or LogKind.Rx) return;
        Log.Add(new LogEntry(DateTime.Now, kind, message));
        while (Log.Count > MaxLogEntries) Log.RemoveAt(0);
    }

    [RelayCommand]
    private void ClearLog() => Log.Clear();

    private void SaveSettings()
    {
        _settings.Serial = Connection.BuildSettings();
        _settingsService.Save(_settings);
    }

    public void Shutdown()
    {
        SaveSettings();
        Connection.Dispose();
    }
}
