using System.Globalization;
using System.Security.Cryptography;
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
        Failed,
    }

    /// <summary>The choice of start window, with the open session for Main and the message for Failed.</summary>
    internal readonly record struct StartChoice(StartWindow Window, VaultSession? Session, string? Error);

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
                var choice = ChooseStart(vault, texts);
                if (choice.Window == StartWindow.Main)
                {
                    ShowMain(desktop, new MainWindow(choice.Session!, vault, language, LanguageFile.Write));
                }
                else
                {
                    var mode = choice.Window switch
                    {
                        StartWindow.FirstRun => VaultMode.FirstRun,
                        StartWindow.Unlock => VaultMode.Unlock,
                        _ => VaultMode.Failed,
                    };
                    var window = new VaultWindow(vault, texts, mode, initialError: choice.Error);
                    window.Closed += (_, _) =>
                    {
                        if (window.Session is { } opened)
                            ShowMain(desktop, new MainWindow(opened, vault, language, LanguageFile.Write));
                        else
                            desktop.Shutdown();
                    };
                    desktop.MainWindow = window;
                }
            }

#if !DEBUG
            if (desktop.MainWindow is { } firstWindow)
            {
                // One line per start, after the second drawn frame of the first window. Only Release
                // builds record: a Debug start (dotnet run) would mix into the same log.
                StartTime.RecordAfterFirstFrames(firstWindow);
            }
#endif
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Picks the start window. A restore that stopped halfway is put back first. No database: the
    /// first-run window. A database that opens with the Windows sign-in: the main window. When
    /// Windows cannot open the key, or key.dpapi is missing: the unlock window, which asks the
    /// paper key. Any other failure: the failed window, which shows the cause.
    /// </summary>
    internal static StartChoice ChooseStart(Vault vault, Texts texts)
    {
        vault.PutBackAsideFiles();
        if (!vault.Exists)
            return new StartChoice(StartWindow.FirstRun, null, null);

        try
        {
            return new StartChoice(StartWindow.Main, vault.OpenWithWindowsKey(), null);
        }
        catch (Exception error) when (error is CryptographicException or FileNotFoundException)
        {
            return new StartChoice(StartWindow.Unlock, null, null);
        }
        catch (Exception error)
        {
            // A locked file, a disk error, a damaged database: show the cause, not a key question.
            return new StartChoice(StartWindow.Failed, null, ErrorText.For(texts, error));
        }
    }

    private static void ShowMain(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main)
    {
        main.Closed += (_, _) => desktop.Shutdown();
        desktop.MainWindow = main;
        main.Show();
    }
}
