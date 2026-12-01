using KoradPanel.Core.Serial;

namespace KoradPanel.App.Services;

public enum AppTheme { Light, Dark }

public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.Light;

    /// <summary>UI language code: en (default), pl, de.</summary>
    public string Language { get; set; } = Loc.DefaultLanguage;
    public SerialConnectionSettings Serial { get; set; } = new();
    public bool AutoConnectOnStartup { get; set; }

    /// <summary>Measurement polling period (VOUT?, IOUT?, STATUS?).</summary>
    public int PollIntervalMs { get; set; } = 300;

    /// <summary>Visible time span of the charts.</summary>
    public int ChartWindowSeconds { get; set; } = 60;

    /// <summary>Chart Y axes scaled to the data instead of the model's full range.</summary>
    public bool ChartAutoScale { get; set; }

    /// <summary>Learned M1–M5 contents per device (see <see cref="MemoryStore"/>).</summary>
    public Dictionary<string, MemorySlot?[]> Memories { get; set; } = new();

    /// <summary>Whether the communication log panel is expanded.</summary>
    public bool LogExpanded { get; set; }
}
