using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The net worth per month as stacked areas over a zero line: every band is a group (house, savings,
/// current, investments), positives stack up from zero and negatives hang under it. The name and the
/// amount of each band stand right of the plot, at the height of its last month. The same numbers sit
/// in the table next to the chart, so the chart draws no text a screen reader must read. The colours
/// come from the app's resources, whose contrast ColorTests proves.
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

        // A band is the area between its lower and upper boundary over the months.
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

            context.DrawGeometry(ChartParts.Resource(bands[band].ColorKey), null, geometry);
        }

        // The name and amount of each band, right of the plot at the height of its last month.
        var ink = ChartParts.Resource("Ink");
        var muted = ChartParts.Resource("Muted");
        foreach (var band in bands.Select((band, index) => (band, index)))
        {
            if (band.band.Points[count - 1].BalanceCents == 0)
            {
                continue;
            }

            var middle = (lowers[band.index][count - 1] + uppers[band.index][count - 1]) / 2.0;
            var name = ChartParts.Label(band.band.Name, ink);
            var amount = ChartParts.Label(band.band.Amount, muted);
            var height = name.Height + 2 + amount.Height;
            var y = Math.Clamp(Y((long)middle) - (height / 2), top, top + plotHeight - height);
            var x = left + plotWidth + 8;
            context.DrawText(name, new Point(x, y));
            context.DrawText(amount, new Point(x, y + name.Height + 2));
        }

        foreach (var (index, text) in ChartParts.MonthLabels(bands[0].Points.Take(count).Select(point => point.Month).ToList(), plotWidth))
        {
            var label = ChartParts.Label(text, muted);
            var x = Math.Clamp(X(index) - (label.Width / 2), left, left + plotWidth - label.Width);
            context.DrawText(label, new Point(x, top + plotHeight + 6));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);
}
