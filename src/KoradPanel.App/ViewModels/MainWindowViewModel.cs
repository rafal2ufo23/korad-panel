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
        _logExpanded = _settings.LogExpanded;
        Theme = _settings.Theme;
        ThemeService.Apply(Theme);
        Language = _settings.Language;
        Loc.SetLanguage(Language);
        AddLog(LogKind.Info, Loc.F("Log.Startup", Version, _settingsService.FilePath));
        Connection = new ConnectionViewModel(_settings.Serial, AddLog);
        Connection.ConnectionChanged += (_, _) => SaveSettings();
        ControlPanel = new ControlPanelViewModel(Connection, AddLog, _settings.PollIntervalMs, _settings.ChartWindowSeconds,
            new MemoryStore(_settings, () => _settingsService.Save(_settings)), _settings.ChartAutoScale);
        Program = new ProgramTestViewModel(ControlPanel, Connection, AddLog);
        _showProgramPanel = _settings.ShowProgramPanel;
        ControlPanel.LiveSetpoints = _settings.LiveSetpoints;
        ControlPanel.ShowVoltageTrace = _settings.ChartShowVoltage;
        ControlPanel.ShowCurrentTrace = _settings.ChartShowCurrent;
        ControlPanel.ShowPowerTrace = _settings.ChartShowPower;
        ControlPanel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ControlPanelViewModel.ChartAutoScale)
                or nameof(ControlPanelViewModel.ShowVoltageTrace)
                or nameof(ControlPanelViewModel.ShowCurrentTrace)
                or nameof(ControlPanelViewModel.ShowPowerTrace))
                SaveSettings();
        };
    }

    /// <summary>Design-time constructor.</summary>
    public MainWindowViewModel() : this(new SettingsService()) { }

    public ConnectionViewModel Connection { get; }
    public AppTheme Theme { get; set; }
    public string Language { get; set; } = Loc.DefaultLanguage;
    public string SettingsFilePath => _settingsService.FilePath;
    public ControlPanelViewModel ControlPanel { get; }
    public ProgramTestViewModel Program { get; }

    [ObservableProperty] private bool _showProgramPanel;   // hidden by default, saved in settings

    partial void OnShowProgramPanelChanged(bool value) => SaveSettings();

    public ObservableCollection<LogEntry> Log { get; } = [];

    [ObservableProperty] private bool _logTraffic = true;
    [ObservableProperty] private bool _logPolling;
    [ObservableProperty] private bool _logExpanded;

    public string Title => $"KORAD Panel {Version}";

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    public void AddLog(LogKind kind, string message, bool background = false)
    {
        if (kind is LogKind.Tx or LogKind.Rx && (!LogTraffic || (background && !LogPolling))) return;
        Log.Add(new LogEntry(DateTime.Now, kind, message));
        while (Log.Count > MaxLogEntries) Log.RemoveAt(0);
    }

    [RelayCommand]
    private void ClearLog() => Log.Clear();

    public void SaveSettings()
    {
        _settings.Theme = Theme;
        _settings.Language = Language;
        _settings.Serial = Connection.BuildSettings();
        _settings.PollIntervalMs = ControlPanel.PollIntervalMs ?? _settings.PollIntervalMs;
        _settings.LogExpanded = LogExpanded;
        _settings.ShowProgramPanel = ShowProgramPanel;
        _settings.ChartAutoScale = ControlPanel.ChartAutoScale;
        _settings.LiveSetpoints = ControlPanel.LiveSetpoints;
        _settings.ChartShowVoltage = ControlPanel.ShowVoltageTrace;
        _settings.ChartShowCurrent = ControlPanel.ShowCurrentTrace;
        _settings.ChartShowPower = ControlPanel.ShowPowerTrace;
        _settings.ChartWindowSeconds = ControlPanel.SelectedChartWindow.Value;
        _settingsService.Save(_settings);
    }

    public void Shutdown()
    {
        Program.Stop();
        SaveSettings();
        ControlPanel.Dispose();
        Connection.Dispose();
    }
}
