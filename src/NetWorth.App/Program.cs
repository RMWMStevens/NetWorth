using System.Globalization;
using Avalonia;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        StartTime.Begin(Vault.DefaultFolder);
        return OperatingSystem.IsWindows() ? Run(() => Start(args), ErrorBox.Show) : Start(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();

    /// <summary>
    /// Returns what <paramref name="start"/> returns, or 1 after showing why it failed. The app has
    /// no console and Windows reports nothing for it, so without this it would just be gone.
    /// </summary>
    internal static int Run(Func<int> start, Action<string> show)
    {
        try
        {
            return start();
        }
        catch (Exception error)
        {
            // Windows' display language, or the chosen one once the window is open. The saved file
            // is not read: it may be what failed.
            var texts = Texts.For(CultureInfo.CurrentUICulture.ToLanguage(saved: null));
            show($"{texts.Stopped}\n\n{error.Message}");
            return 1;
        }
    }

    private static int Start(string[] args)
    {
        if (OperatingSystem.IsWindows())
        {
            CrashReports.TurnOff();
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }
}
