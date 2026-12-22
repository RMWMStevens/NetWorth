using Avalonia;
using Avalonia.Headless;
using NetWorth.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace NetWorth.Tests;

/// <summary>The real app, without a screen. It opens no window of its own and saves nothing.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<NetWorth.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
