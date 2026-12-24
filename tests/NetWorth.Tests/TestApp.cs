using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using NetWorth.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace NetWorth.Tests;

/// <summary>
/// The real app, without a screen. It opens no window of its own and saves nothing. Skia draws,
/// so a test can capture a rendered frame and the chart's Render runs.
/// </summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<NetWorth.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
