using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;

namespace NetWorth.Tests;

public class ColorTests
{
    // Text needs 4.5:1, and the edges of fields and the bar of the open screen need 3:1 (WCAG 2.2 AA).
    [AvaloniaTheory]
    [InlineData("Ink", "Bg", 4.5)]
    [InlineData("Ink", "Surface", 4.5)]
    [InlineData("Ink", "Raised", 4.5)]
    [InlineData("Muted", "Bg", 4.5)]
    [InlineData("Muted", "Surface", 4.5)]
    [InlineData("Accent", "Soft", 4.5)]
    [InlineData("Accent", "Surface", 3)]
    [InlineData("Edge", "Surface", 3)]
    [InlineData("Edge", "Raised", 3)]
    public void Colours_TextAndEdges_HaveEnoughContrast(string front, string back, double minimum)
    {
        var (first, second) = (Luminance(front), Luminance(back));

        var ratio = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);

        Assert.True(ratio >= minimum, $"{front} on {back} is {ratio:0.00}:1, needs {minimum}:1");
    }

    private static double Luminance(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var resource), $"No colour {key}");
        var color = ((ISolidColorBrush)resource!).Color;
        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
    }

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
