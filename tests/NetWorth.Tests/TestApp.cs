using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Skia;
using NetWorth.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace NetWorth.Tests;

/// <summary>
/// The real app, without a screen. It opens no window of its own and saves nothing. Skia draws,
/// so a test can capture a rendered frame and the chart's Render runs. Set NETWORTH_TEST_FONT to
/// a font family name to draw with that font instead of the system default, the way the CI on
/// Linux draws with DejaVu Sans.
/// </summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<NetWorth.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var font = Environment.GetEnvironmentVariable("NETWORTH_TEST_FONT");
        if (!string.IsNullOrEmpty(font))
            builder.With(new FontManagerOptions { DefaultFamilyName = font });
        return builder;
    }
}
