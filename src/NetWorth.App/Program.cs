using System.Globalization;
using Avalonia;
using NetWorth.Lib;

namespace NetWorth.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                CrashReports.TurnOff();
            }

            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception error) when (OperatingSystem.IsWindows())
        {
            // The app has no console and Windows reports nothing for it, so say what failed.
            var texts = Texts.For(CultureInfo.CurrentCulture.ToLanguage(saved: null));
            ErrorBox.Show($"{texts.Stopped}\n\n{error.Message}");
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
