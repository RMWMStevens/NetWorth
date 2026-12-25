using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The net worth per month as stacked areas over a zero line: every band is a group (house, savings,
/// current, investments), positives stack up from zero and negatives hang under it, with a dark line
/// around each band so neighbours stay apart. The name and the amount of each band stand right of
/// the plot, near the height of its last month; small bands push their labels apart so they never
/// overlap. The same numbers sit in the table next to the chart, so the chart draws no text a screen
/// reader must read. The colours come from the app's resources, whose contrast ColorTests proves.
/// </summary>
public sealed class NetWorthChart : Control
{
    // The room right of the plot for the name and amount of each band.
    internal const double BandLabelWidth = 130;

    private IReadOnlyList<NetWorthBand> _bands = [];

    public static readonly DirectProperty<NetWorthChart, IReadOnlyList<NetWorthBand>> BandsProperty =
        AvaloniaProperty.RegisterDirect<NetWorthChart, IReadOnlyList<NetWorthBand>>(
            nameof(Bands),
            chart => chart.Bands,
            (chart, value) => chart.Bands = value);

    public IReadOnlyList<NetWorthBand> Bands
    {
        get => _bands;
        set
        {
            _bands = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bands = _bands;
        const double left = ChartParts.LabelWidth;
        const double top = ChartParts.TopPadding;
        var plotWidth = Bounds.Width - left - BandLabelWidth;
        var plotHeight = Bounds.Height - top - ChartParts.LabelHeight;
        var count = bands.Count == 0 ? 0 : bands.Min(band => band.Points.Count);
        if (count == 0 || plotWidth <= 0 || plotHeight <= 0)
        {
            return;
        }

        // Per month the stack runs in two directions from zero: positive values up, negative down.
        var lowers = new long[bands.Count][];
        var uppers = new long[bands.Count][];
        var positive = new long[count];
        var negative = new long[count];
        for (var band = 0; band < bands.Count; band++)
        {
            lowers[band] = new long[count];
            uppers[band] = new long[count];
            for (var month = 0; month < count; month++)
            {
                var cents = bands[band].Points[month].BalanceCents;
                if (cents >= 0)
                {
                    lowers[band][month] = positive[month];
                    uppers[band][month] = positive[month] + cents;
                    positive[month] += cents;
                }
                else
                {
                    uppers[band][month] = negative[month];
                    lowers[band][month] = negative[month] + cents;
                    negative[month] += cents;
                }
            }
        }

        var lowest = Math.Min(0, negative.Min());
        var highest = Math.Max(0, positive.Max());
        if (highest == lowest)
        {
            highest = lowest + 100;
        }

        double X(int index) => count == 1
            ? left + (plotWidth / 2)
            : left + (index * plotWidth / (count - 1));
        double Y(long cents) => top + ((highest - cents) * plotHeight / (highest - lowest));

        ChartParts.DrawAmountLines(context, lowest, highest, plotWidth, Y);

        // A band is the area between its lower and upper boundary over the months, with a dark line
        // around it so the bands stay apart also where their hues are close.
        var separator = new Pen(ChartParts.Resource("Surface"), 2);
        for (var band = 0; band < bands.Count; band++)
        {
            var geometry = new StreamGeometry();
            using (var open = geometry.Open())
            {
                open.BeginFigure(new Point(X(0), Y(uppers[band][0])), true);
                for (var month = 1; month < count; month++)
                {
                    open.LineTo(new Point(X(month), Y(uppers[band][month])));
                }

                for (var month = count - 1; month >= 0; month--)
                {
                    open.LineTo(new Point(X(month), Y(lowers[band][month])));
                }

                open.EndFigure(true);
            }

            context.DrawGeometry(ChartParts.Resource(bands[band].ColorKey), separator, geometry);
        }

        // The name and amount of each band, right of the plot. Small bands sit close together, so
        // the labels are placed from top to bottom, each at least one label height below the one
        // before, and the group shifts up when it passes the bottom, pulling together when it is
        // too tall for the plot.
        var ink = ChartParts.Resource("Ink");
        var muted = ChartParts.Resource("Muted");
        var labels = bands
            .Select((band, index) => (band, index))
            .Where(item => item.band.Points[count - 1].BalanceCents != 0)
            .Select(item =>
            {
                var middle = (lowers[item.index][count - 1] + uppers[item.index][count - 1]) / 2.0;
                var name = ChartParts.Label(item.band.Name, ink);
                var amount = ChartParts.Label(item.band.Amount, muted);
                var height = name.Height + 2 + amount.Height;
                return (name, amount, height, Desired: Y((long)middle) - (height / 2));
            })
            .OrderBy(label => label.Desired)
            .ToList();

        if (labels.Count > 0)
        {
            var tops = SpreadLabels(labels.Select(label => label.Desired).ToList(), labels.Max(label => label.height), top, plotHeight);
            var x = left + plotWidth + 8;
            for (var index = 0; index < labels.Count; index++)
            {
                context.DrawText(labels[index].name, new Point(x, tops[index]));
                context.DrawText(labels[index].amount, new Point(x, tops[index] + labels[index].name.Height + 2));
            }
        }

        foreach (var (index, text) in ChartParts.MonthLabels(bands[0].Points.Take(count).Select(point => point.Month).ToList(), plotWidth))
        {
            var label = ChartParts.Label(text, muted);
            var x = Math.Clamp(X(index) - (label.Width / 2), left, left + plotWidth - label.Width);
            context.DrawText(label, new Point(x, top + plotHeight + 6));
        }
    }

    // The tops of the band labels, in the order of their desired tops (highest first): each label
    // sits at its desired top or at least one label height below the one before. When the group
    // passes the bottom it shifts up as a whole, never above the top; when the first label already
    // sits at the top and the group is still too tall, the labels pull together, each at most one
    // label height above the next, and the group shifts into the plot, so no label is drawn over
    // the month labels under it.
    internal static IReadOnlyList<double> SpreadLabels(IReadOnlyList<double> desiredTops, double labelHeight, double top, double plotHeight)
    {
        var tops = new double[desiredTops.Count];
        var floor = top;
        for (var index = 0; index < desiredTops.Count; index++)
        {
            tops[index] = Math.Max(desiredTops[index], floor);
            floor = tops[index] + labelHeight;
        }

        if (tops.Length > 0)
        {
            var overflow = tops[^1] + labelHeight - (top + plotHeight);
            if (overflow > 0)
            {
                var shift = Math.Min(overflow, tops[0] - top);
                for (var index = 0; index < tops.Length; index++)
                {
                    tops[index] -= shift;
                }

                if (tops[^1] + labelHeight > top + plotHeight)
                {
                    // The shift had no room: pull the labels together from the bottom up, then
                    // shift the group into the plot. The group now needs at most one label height
                    // per label, which fits the plot the chart gives it.
                    for (var index = tops.Length - 2; index >= 0; index--)
                    {
                        tops[index] = Math.Max(tops[index], tops[index + 1] - labelHeight);
                    }

                    shift = Math.Min(tops[^1] + labelHeight - (top + plotHeight), tops[0] - top);
                    for (var index = 0; index < tops.Length; index++)
                    {
                        tops[index] -= shift;
                    }
                }
            }
        }

        return tops;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);
}
