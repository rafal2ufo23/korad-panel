using KoradPanel.Core.Serial;

namespace KoradPanel.App.Services;

public sealed class AppSettings
{
    public SerialConnectionSettings Serial { get; set; } = new();
    public bool AutoConnectOnStartup { get; set; }
}
