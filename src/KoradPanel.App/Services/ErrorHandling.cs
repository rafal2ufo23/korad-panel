using Avalonia.Threading;

namespace KoradPanel.App.Services;

/// <summary>
/// Last line of defence: unexpected exceptions are logged (communication log + crash.log next to the
/// settings file) instead of terminating the application.
/// </summary>
public static class ErrorHandling
{
    private static Action<Exception>? _uiLog;

    public static string CrashLogPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KoradPanel", "crash.log");

    /// <summary>Process-wide handlers; call once at startup (before the UI).</summary>
    public static void InstallProcessHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            WriteCrashLog("AppDomain (terminating=" + e.IsTerminating + ")", e.ExceptionObject as Exception);

        // Faulted fire-and-forget tasks must never bring the process down.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrashLog("UnobservedTask", e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>UI-thread handler: exceptions from event handlers / commands are logged and swallowed.</summary>
    public static void InstallUiHandler(Action<Exception> log)
    {
        _uiLog = log;
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            WriteCrashLog("UI thread", e.Exception);
            try { _uiLog?.Invoke(e.Exception); } catch { /* never throw from here */ }
            e.Handled = true;
        };
    }

    public static void WriteCrashLog(string source, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.AppendAllText(CrashLogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{source}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* ignore */ }
    }
}
