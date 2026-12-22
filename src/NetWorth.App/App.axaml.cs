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
                var session = OpenWithWindowsKey(vault);
                if (session is not null)
                {
                    ShowMain(desktop, new MainWindow(session, vault, language));
                }
                else
                {
                    var window = new VaultWindow(vault, texts, vault.Exists ? VaultMode.Unlock : VaultMode.FirstRun);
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

    /// <summary>Returns null when the Windows sign-in cannot open the key: then the paper key is asked.</summary>
    private static VaultSession? OpenWithWindowsKey(Vault vault)
    {
        if (!vault.Exists)
            return null;

        try
        {
            return vault.OpenWithWindowsKey();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void ShowMain(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main)
    {
        main.Closed += (_, _) => desktop.Shutdown();
        desktop.MainWindow = main;
        main.Show();
    }
}
