using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;

namespace NetWorth.App;

/// <summary>One month of a bar chart: the filled bar, and the wider outlined bar behind it when it has one.</summary>
public sealed record MonthBar(string Month, long Cents, long? OutlineCents = null);

/// <summary>
/// Bars per month over a zero line, with an optional dashed line at the average. The spending of a
/// category is one bar a month; income against spending adds the income as an outline, so the two
/// differ in shape and not only in colour. The same numbers sit in a table next to the chart.
/// </summary>
public sealed class MonthBarsChart : Control
{
    private IReadOnlyList<MonthBar> _bars = [];
    private long? _averageCents;

    public static readonly DirectProperty<MonthBarsChart, IReadOnlyList<MonthBar>> BarsProperty =
        AvaloniaProperty.RegisterDirect<MonthBarsChart, IReadOnlyList<MonthBar>>(
            nameof(Bars),
            chart => chart.Bars,
            (chart, value) => chart.Bars = value);

    public static readonly DirectProperty<MonthBarsChart, long?> AverageCentsProperty =
        AvaloniaProperty.RegisterDirect<MonthBarsChart, long?>(
            nameof(AverageCents),
            chart => chart.AverageCents,
            (chart, value) => chart.AverageCents = value);

    public IReadOnlyList<MonthBar> Bars
    {
        get => _bars;
        set
        {
            _bars = value;
            InvalidateVisual();
        }
    }

    public long? AverageCents
    {
        get => _averageCents;
        set
        {
            _averageCents = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bars = _bars;
        const double left = ChartParts.LabelWidth;
        const double top = ChartParts.TopPadding;
        var plotWidth = Bounds.Width - left - ChartParts.RightPadding;
        var plotHeight = Bounds.Height - top - ChartParts.LabelHeight;
        if (bars.Count == 0 || plotWidth <= 0 || plotHeight <= 0)
        {
            return;
        }

        var values = bars.SelectMany(bar => new[] { bar.Cents, bar.OutlineCents ?? 0 }).Append(0).ToList();
        var lowest = values.Min();
        var highest = values.Max();
        if (highest == lowest)
        {
            highest = lowest + 100;
        }

        double Y(long cents) => top + ((highest - cents) * plotHeight / (highest - lowest));
        ChartParts.DrawAmountLines(context, lowest, highest, plotWidth, Y);

        var slot = plotWidth / bars.Count;
        var fill = ChartParts.Resource("Accent");
        var outline = new Pen(ChartParts.Resource("Good"), 2);
        var muted = ChartParts.Resource("Muted");

        // A bar from the zero line to its value, this part of the slot wide.
        Rect BarAt(int index, double part, long cents) =>
            new(new Point(left + (index * slot) + (slot * (1 - part) / 2), Y(cents)), new Point(left + (index * slot) + (slot * (1 + part) / 2), Y(0)));

        var every = ChartParts.LabelInterval(bars.Count, plotWidth);
        for (var index = 0; index < bars.Count; index++)
        {
            var bar = bars[index];
            if (bar.OutlineCents is { } outlined)
            {
                context.DrawRectangle(null, outline, BarAt(index, 0.76, outlined));
                context.DrawRectangle(fill, null, BarAt(index, 0.44, bar.Cents));
            }
            else
            {
                context.DrawRectangle(fill, null, BarAt(index, 0.68, bar.Cents));
            }

            if (index % every == 0)
            {
                var label = ChartParts.Label(ChartParts.MonthLabel(bar.Month, index == 0), muted);
                var x = Math.Clamp(left + (index * slot) + (slot / 2) - (label.Width / 2), left, left + plotWidth - label.Width);
                context.DrawText(label, new Point(x, top + plotHeight + 6));
            }
        }

        if (_averageCents is { } average && average >= lowest && average <= highest)
        {
            var dashed = new Pen(ChartParts.Resource("Ink"), 2, new DashStyle([3, 2], 0));
            context.DrawLine(dashed, new Point(left, Y(average)), new Point(left + plotWidth, Y(average)));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);
}
