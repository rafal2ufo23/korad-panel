using KoradPanel.Core.Serial;

namespace KoradPanel.App.Services;

public enum AppTheme { Light, Dark }

/// <summary>One step of the programmed test.</summary>
public sealed class ProgramStepData
{
    public bool Enabled { get; set; } = true;
    public double Voltage { get; set; }
    public double Current { get; set; }
    public double Seconds { get; set; } = 1;
}

public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.Light;

    /// <summary>UI language code: en (default), pl, de.</summary>
    public string Language { get; set; } = Loc.DefaultLanguage;
    public SerialConnectionSettings Serial { get; set; } = new();
    public bool AutoConnectOnStartup { get; set; }

    /// <summary>Measurement polling period (VOUT?, IOUT?, STATUS?).</summary>
    public int PollIntervalMs { get; set; } = 300;

    /// <summary>Setpoints are sent to the supply as soon as they change (no Set buttons).</summary>
    public bool LiveSetpoints { get; set; }

    /// <summary>Visible time span of the charts.</summary>
    public int ChartWindowSeconds { get; set; } = 60;

    /// <summary>Chart Y axes scaled to the data instead of the model's full range.</summary>
    public bool ChartAutoScale { get; set; }

    /// <summary>Visible chart traces (toggled in the legend).</summary>
    public bool ChartShowVoltage { get; set; } = true;
    public bool ChartShowCurrent { get; set; } = true;
    public bool ChartShowPower { get; set; }

    /// <summary>Learned M1–M5 contents per device (see <see cref="MemoryStore"/>).</summary>
    public Dictionary<string, MemorySlot?[]> Memories { get; set; } = new();

    /// <summary>Visibility of the programmed test panel (the steps are saved to program files, not here).</summary>
    public bool ShowProgramPanel { get; set; }

    /// <summary>Whether the communication log panel is expanded.</summary>
    public bool LogExpanded { get; set; }
}
