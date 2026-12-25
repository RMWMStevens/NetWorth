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
    [InlineData("Accent", "Raised", 3)]
    [InlineData("Good", "Surface", 4.5)]
    [InlineData("Good", "Soft", 4.5)]
    [InlineData("Bad", "Surface", 4.5)]
    [InlineData("Bad", "Soft", 4.5)]
    [InlineData("Bad", "Bg", 4.5)]
    [InlineData("Warn", "Bg", 4.5)]
    [InlineData("Muted", "Soft", 4.5)]
    [InlineData("Bg", "Accent", 4.5)]
    [InlineData("Bg", "Violet", 4.5)]
    [InlineData("Warn", "WarnSoft", 4.5)]
    [InlineData("Warn", "Surface", 4.5)]
    // Text on the picked row's Line background (App.axaml), and the Surface separator pen of the
    // chart against the four band colours (NetWorthChart): an edge, so 3:1 is enough there.
    [InlineData("Ink", "Line", 4.5)]
    [InlineData("Muted", "Line", 4.5)]
    [InlineData("Good", "Line", 4.5)]
    [InlineData("Bad", "Line", 4.5)]
    [InlineData("Surface", "Warn", 3)]
    [InlineData("Surface", "Good", 3)]
    [InlineData("Surface", "Accent", 3)]
    [InlineData("Surface", "Violet", 3)]
    public void Colours_TextAndEdges_HaveEnoughContrast(string front, string back, double minimum)
    {
        var ratio = Ratio(ColorOf(front), ColorOf(back));

        Assert.True(ratio >= minimum, $"{front} on {back} is {ratio:0.00}:1, needs {minimum}:1");
    }

    /// <summary>Returns the WCAG contrast ratio of two opaque colours.</summary>
    internal static double Ratio(Color front, Color back)
    {
        var (first, second) = (Luminance(front), Luminance(back));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static Color ColorOf(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var resource), $"No colour {key}");
        return ((ISolidColorBrush)resource!).Color;
    }

    private static double Luminance(Color color) =>
        (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
