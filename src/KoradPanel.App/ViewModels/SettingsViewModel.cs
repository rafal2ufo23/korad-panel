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
    private readonly SerialConnectionSettings _originalSerial;
    private bool _closed;

    public SettingsViewModel(MainWindowViewModel main)
    {
        _main = main;
        _originalTheme = main.Theme;
        _originalSerial = main.Connection.BuildSettings();
        _selectedTheme = ThemeOptions.First(o => o.Value == main.Theme);
    }

    /// <summary>Raised when the window should close.</summary>
    public event EventHandler? CloseRequested;

    public ConnectionViewModel Connection => _main.Connection;
    public string SettingsFilePath => _main.SettingsFilePath;

    public IReadOnlyList<Option<AppTheme>> ThemeOptions { get; } =
    [
        new(AppTheme.Light, "Jasny"),
        new(AppTheme.Dark, "Ciemny"),
    ];

    [ObservableProperty] private Option<AppTheme> _selectedTheme;

    partial void OnSelectedThemeChanged(Option<AppTheme> value) => ThemeService.Apply(value.Value);

    [RelayCommand]
    private void Save()
    {
        _main.Theme = SelectedTheme.Value;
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
        if (Connection.CanEditSettings) Connection.ApplySettings(_originalSerial);
    }
}
