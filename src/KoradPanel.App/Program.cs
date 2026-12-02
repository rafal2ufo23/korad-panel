using System.Globalization;
using Avalonia;

namespace KoradPanel.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Services.ErrorHandling.InstallProcessHandlers();
        UseDotDecimalSeparator();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    /// <summary>
    /// Numbers are always shown and entered with a dot as the decimal separator (like on the
    /// power supply), independent of the OS regional settings. The rest of the culture (dates,
    /// sorting) stays as configured in the system.
    /// </summary>
    private static void UseDotDecimalSeparator()
    {
        var culture = (CultureInfo)CultureInfo.CurrentCulture.Clone();
        var nf = culture.NumberFormat;
        nf.NumberDecimalSeparator = ".";
        // Avoid an ambiguous group separator (e.g. "." in German).
        if (nf.NumberGroupSeparator == ".") nf.NumberGroupSeparator = " ";

        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
    }
}
