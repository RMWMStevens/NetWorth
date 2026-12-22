using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

public class App : Application
{
    /// <summary>The window the app starts with.</summary>
    internal enum StartWindow
    {
        Main,
        FirstRun,
        Unlock,
    }

    /// <summary>The choice of start window, with the open session for Main.</summary>
    internal readonly record struct StartChoice(StartWindow Window, AppDbContext? Session);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var language = CultureInfo.CurrentUICulture.ToLanguage(LanguageFile.Read());
            var texts = Texts.For(language);

            // The windows below decide when the app ends, so no window may end it by itself.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            if (!OperatingSystem.IsWindows())
            {
                // The database key opens with the Windows sign-in (DPAPI); there is no equivalent elsewhere.
                var message = new MessageWindow(texts, texts.NeedsWindows);
                message.Closed += (_, _) => desktop.Shutdown();
                desktop.MainWindow = message;
            }
            else
            {
                var vault = new Vault(Vault.DefaultFolder, new DpapiKeyProtector());
                var choice = ChooseStart(vault);
                if (choice.Window == StartWindow.Main)
                {
                    ShowMain(desktop, new MainWindow(choice.Session!, vault, language));
                }
                else
                {
                    var mode = choice.Window == StartWindow.FirstRun ? VaultMode.FirstRun : VaultMode.Unlock;
                    var window = new VaultWindow(vault, texts, mode);
                    window.Closed += (_, _) =>
                    {
                        if (window.Session is { } opened)
                            ShowMain(desktop, new MainWindow(opened, vault, language));
                        else
                            desktop.Shutdown();
                    };
                    desktop.MainWindow = window;
                }
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Picks the start window. No database: the first-run window. A database that opens with the
    /// Windows sign-in: the main window. Anything else: the unlock window, which asks the paper key.
    /// </summary>
    internal static StartChoice ChooseStart(Vault vault)
    {
        if (!vault.Exists)
            return new StartChoice(StartWindow.FirstRun, null);

        try
        {
            return new StartChoice(StartWindow.Main, vault.OpenWithWindowsKey());
        }
        catch (Exception)
        {
            return new StartChoice(StartWindow.Unlock, null);
        }
    }

    private static void ShowMain(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main)
    {
        main.Closed += (_, _) => desktop.Shutdown();
        desktop.MainWindow = main;
        main.Show();
    }
}
