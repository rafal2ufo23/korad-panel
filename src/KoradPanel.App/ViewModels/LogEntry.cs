namespace KoradPanel.App.ViewModels;

public enum LogKind { Info, Tx, Rx, Error }

/// <summary>Log callback. <paramref name="background"/> marks cyclic polling traffic.</summary>
public delegate void LogSink(LogKind kind, string message, bool background = false);

public sealed record LogEntry(DateTime Timestamp, LogKind Kind, string Message)
{
    public string Time => Timestamp.ToString("HH:mm:ss.fff");

    public string Prefix => Kind switch
    {
        LogKind.Tx => "→",
        LogKind.Rx => "←",
        LogKind.Error => "!",
        _ => "•",
    };

    public string Line => $"{Time}  {Prefix}  {Message}";
}
