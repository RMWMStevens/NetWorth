using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>What the drawn charts share: the brushes, the amount lines and the month labels.</summary>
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

    /// <summary>
    /// Draws the amount lines at round steps over the range, each with its amount on the left. The
    /// step is a round number near a quarter of the range, so the labels read as round amounts.
    /// </summary>
    public static void DrawAmountLines(DrawingContext context, long lowest, long highest, double plotWidth, Func<long, double> y)
    {
        var pen = new Pen(Resource("Line"), 1);
        var muted = Resource("Muted");
        var step = RoundStep(highest - lowest);
        var first = (long)Math.Ceiling(lowest / (double)step) * step;
        for (var cents = first; cents <= highest; cents += step)
        {
            var at = y(cents);
            context.DrawLine(pen, new Point(LabelWidth, at), new Point(LabelWidth + plotWidth, at));
            var label = Label(AmountText.Axis(cents), muted);
            context.DrawText(label, new Point(LabelWidth - 6 - label.Width, at - (label.Height / 2)));
        }
    }

    /// <summary>
    /// A round step near a quarter of the range: 1, 2, 2.5 or 5 times a power of ten, whichever is
    /// nearest; a tie takes the larger step, so a range keeps at most five lines.
    /// </summary>
    public static long RoundStep(long range)
    {
        var target = Math.Max(1.0, range / 4.0);
        var power = Math.Pow(10, Math.Floor(Math.Log10(target)));
        var best = double.MaxValue;
        var bestDistance = double.MaxValue;
        foreach (var factor in new[] { 1.0, 2.0, 2.5, 5.0, 10.0 })
        {
            var candidate = factor * power;
            var distance = Math.Abs(candidate - target);
            if (distance < bestDistance || (distance == bestDistance && candidate > best))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return Math.Max(1, (long)Math.Round(best));
    }

    public static FormattedText Label(string text, IBrush brush, double size = 11) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);

    // How many months sit between two month labels, so the labels stay at least 64 px apart:
    // rounded up, because rounding down lets them slip under that.
    public static int LabelInterval(int pointCount, double plotWidth) =>
        Math.Max(1, (int)Math.Ceiling(pointCount * 64.0 / plotWidth));

    /// <summary>From this many months on, a chart labels years instead of months.</summary>
    public const int YearLabelsFrom = 36;

    /// <summary>The labels under a chart: the point each one belongs to and its text.</summary>
    public static IEnumerable<(int Index, string Text)> MonthLabels(IReadOnlyList<string> months, double plotWidth)
    {
        var every = LabelInterval(months.Count, plotWidth);
        if (months.Count < YearLabelsFrom)
        {
            for (var index = 0; index < months.Count; index += every)
            {
                yield return (index, MonthLabel(months[index], index == 0));
            }

            yield break;
        }

        // Each January, or every so many years when they would sit too close.
        var everyYears = (int)Math.Ceiling(every / 12.0);
        for (var index = 0; index < months.Count; index++)
        {
            var date = BalanceSeries.DateOf(months[index]);
            if (date.Month == 1 && date.Year % everyYears == 0)
            {
                yield return (index, date.Year.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    /// <summary>The short month name, with the year on the first label and on every January.</summary>
    public static string MonthLabel(string month, bool first)
    {
        var date = BalanceSeries.DateOf(month);
        var name = date.ToString("MMM", CultureInfo.CurrentCulture);
        return first || date.Month == 1 ? $"{name} '{date:yy}" : name;
    }
}
