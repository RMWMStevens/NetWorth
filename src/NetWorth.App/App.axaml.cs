using System.Globalization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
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
            desktop.MainWindow = new MainWindow { DataContext = new MainViewModel(language, LanguageFile.Write) };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
