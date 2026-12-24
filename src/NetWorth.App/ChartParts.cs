using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>What the drawn charts share: the brushes, the amount lines, the month labels and the screen reader's view.</summary>
internal static class ChartParts
{
    public const double LabelWidth = 72;
    public const double LabelHeight = 24;
    public const double TopPadding = 8;
    public const double RightPadding = 8;

    public static IBrush Resource(string key) =>
        Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var value)
            ? (IBrush)value!
            : throw new InvalidOperationException($"The app has no brush named '{key}', so the chart cannot draw.");

    /// <summary>Draws the lines of four steps over the range, each with its amount on the left.</summary>
    public static void DrawAmountLines(DrawingContext context, long lowest, long highest, double plotWidth, Func<long, double> y)
    {
        var pen = new Pen(Resource("Line"), 1);
        var muted = Resource("Muted");
        for (var step = 0; step <= 4; step++)
        {
            var cents = lowest + ((highest - lowest) * step / 4);
            var at = y(cents);
            context.DrawLine(pen, new Point(LabelWidth, at), new Point(LabelWidth + plotWidth, at));
            var label = Label(AmountText.Euros(cents), muted);
            context.DrawText(label, new Point(LabelWidth - 6 - label.Width, at - (label.Height / 2)));
        }
    }

    public static FormattedText Label(string text, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 11, brush);

    // How many months sit between two month labels, so the labels stay at least 64 px apart:
    // rounded up, because rounding down lets them slip under that.
    public static int LabelInterval(int pointCount, double plotWidth) =>
        Math.Max(1, (int)Math.Ceiling(pointCount * 64.0 / plotWidth));

    /// <summary>The short month name, with the year on the first label and on every January.</summary>
    public static string MonthLabel(string month, bool first)
    {
        var date = BalanceSeries.DateOf(month);
        var name = date.ToString("MMM", CultureInfo.CurrentCulture);
        return first || date.Month == 1 ? $"{name} '{date:yy}" : name;
    }
}

// A screen reader gets a chart as an image with its name; the same numbers sit in a table next to
// it, so the chart itself draws no text to read.
internal sealed class ChartAutomationPeer(Control chart) : ControlAutomationPeer(chart)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

    protected override string? GetNameCore() => AutomationProperties.GetName(Owner);
}
