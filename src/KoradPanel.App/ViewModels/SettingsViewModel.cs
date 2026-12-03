using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KoradPanel.App.Services;
using KoradPanel.Core.Serial;

namespace KoradPanel.App.ViewModels;

/// <summary>
/// Settings dialog. Edits are applied live (theme preview, connection editor); "Zapisz" writes them to
/// the settings file, "Anuluj" (or closing the window) restores the state from before opening.
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly MainWindowViewModel _main;
    private readonly AppTheme _originalTheme;
    private readonly string _originalLanguage;
    private readonly SerialConnectionSettings _originalSerial;
    private bool _closed;

    public SettingsViewModel(MainWindowViewModel main)
    {
        _main = main;
        _originalTheme = main.Theme;
        _originalLanguage = main.Language;
        _selectedLanguage = Loc.Languages.FirstOrDefault(l => l.Code == main.Language) ?? Loc.Languages[0];
        _originalSerial = main.Connection.BuildSettings();
        _selectedTheme = ThemeOptions.First(o => o.Value == main.Theme);
        _pollIntervalMs = main.ControlPanel.PollIntervalMs;
        _selectedChartWindow = main.ControlPanel.SelectedChartWindow;
        _liveSetpoints = main.ControlPanel.LiveSetpoints;
    }

    /// <summary>Raised when the window should close.</summary>
    public event EventHandler? CloseRequested;

    public ConnectionViewModel Connection => _main.Connection;
    public string SettingsFilePath => _main.SettingsFilePath;

    public IReadOnlyList<Option<AppTheme>> ThemeOptions { get; } =
    [
        Option<AppTheme>.Localized(AppTheme.Light, "Theme.Light"),
        Option<AppTheme>.Localized(AppTheme.Dark, "Theme.Dark"),
    ];

    [ObservableProperty] private Option<AppTheme> _selectedTheme;

    partial void OnSelectedThemeChanged(Option<AppTheme> value) => ThemeService.Apply(value.Value);

    public IReadOnlyList<LanguageInfo> Languages => Loc.Languages;

    [ObservableProperty] private LanguageInfo _selectedLanguage;

    /// <summary>Live preview; reverted on cancel.</summary>
    partial void OnSelectedLanguageChanged(LanguageInfo value) => Loc.SetLanguage(value.Code);

    // ---------- control panel (applied on Save) ----------
    [ObservableProperty] private bool _liveSetpoints;

    // ---------- measurement (applied on Save) ----------
    [ObservableProperty] private int? _pollIntervalMs;

    public IReadOnlyList<Option<int>> ChartWindows => _main.ControlPanel.ChartWindows;

    [ObservableProperty] private Option<int> _selectedChartWindow;

    [RelayCommand]
    private void Save()
    {
        if (PollIntervalMs is { } ms) _main.ControlPanel.PollIntervalMs = Math.Clamp(ms, 100, 5000);
        _main.ControlPanel.SelectedChartWindow = SelectedChartWindow;
        _main.ControlPanel.LiveSetpoints = LiveSetpoints;
        _main.Theme = SelectedTheme.Value;
        _main.Language = SelectedLanguage.Code;
        _main.SaveSettings();
        _closed = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Revert();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Called when the window is closed without saving (also via the title bar).</summary>
    public void Revert()
    {
        if (_closed) return;
        _closed = true;
        ThemeService.Apply(_originalTheme);
        Loc.SetLanguage(_originalLanguage);
        if (Connection.CanEditSettings) Connection.ApplySettings(_originalSerial);
    }
}
