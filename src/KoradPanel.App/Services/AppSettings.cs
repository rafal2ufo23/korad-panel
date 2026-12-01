using KoradPanel.Core.Serial;

namespace KoradPanel.App.Services;

public sealed class AppSettings
{
    public SerialConnectionSettings Serial { get; set; } = new();
    public bool AutoConnectOnStartup { get; set; }

    /// <summary>Measurement polling period (VOUT?, IOUT?, STATUS?).</summary>
    public int PollIntervalMs { get; set; } = 300;

    /// <summary>Visible time span of the charts.</summary>
    public int ChartWindowSeconds { get; set; } = 60;

    /// <summary>Whether the communication log panel is expanded.</summary>
    public bool LogExpanded { get; set; }
}
