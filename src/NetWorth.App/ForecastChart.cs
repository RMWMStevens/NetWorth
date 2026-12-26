using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The expected balance per day as a dashed line, from the newest date the data reaches to the day
/// before the salary. The same numbers sit in the table next to it.
/// </summary>
public sealed class ForecastChart : Control
{
    private IReadOnlyList<ForecastDay> _days = [];

    public static readonly DirectProperty<ForecastChart, IReadOnlyList<ForecastDay>> DaysProperty =
        AvaloniaProperty.RegisterDirect<ForecastChart, IReadOnlyList<ForecastDay>>(
            nameof(Days),
            chart => chart.Days,
            (chart, value) => chart.Days = value);

    public IReadOnlyList<ForecastDay> Days
    {
        get => _days;
        set
        {
            _days = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var days = _days;
        const double left = ChartParts.LabelWidth;
        const double top = ChartParts.TopPadding;
        var plotWidth = Bounds.Width - left - ChartParts.RightPadding;
        var plotHeight = Bounds.Height - top - ChartParts.LabelHeight;
        if (days.Count == 0 || plotWidth <= 0 || plotHeight <= 0)
        {
            return;
        }

        var lowest = Math.Min(0, days.Min(day => day.BalanceCents));
        var highest = Math.Max(0, days.Max(day => day.BalanceCents));
        if (highest == lowest)
        {
            highest = lowest + 100;
        }

        double X(int index) => days.Count == 1
            ? left + (plotWidth / 2)
            : left + (index * plotWidth / (days.Count - 1));
        double Y(long cents) => top + ((highest - cents) * plotHeight / (highest - lowest));

        ChartParts.DrawAmountLines(context, lowest, highest, plotWidth, Y);

        var accent = ChartParts.Resource("Accent");
        var line = new StreamGeometry();
        using (var open = line.Open())
        {
            open.BeginFigure(new Point(X(0), Y(days[0].BalanceCents)), false);
            for (var index = 1; index < days.Count; index++)
            {
                open.LineTo(new Point(X(index), Y(days[index].BalanceCents)));
            }

            open.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(accent, 2, new DashStyle([3, 2], 0)), line);
        context.DrawEllipse(accent, null, new Point(X(0), Y(days[0].BalanceCents)), 4, 4);
        context.DrawEllipse(accent, null, new Point(X(days.Count - 1), Y(days[^1].BalanceCents)), 4, 4);

        // Only the first and the last day are named: the table has them all.
        var muted = ChartParts.Resource("Muted");
        var first = ChartParts.Label(DayLabel(days[0].Date), muted);
        // A single day sits in the middle, and so does its date.
        context.DrawText(first, new Point(days.Count == 1 ? X(0) - (first.Width / 2) : left, top + plotHeight + 6));
        if (days.Count > 1)
        {
            var last = ChartParts.Label(DayLabel(days[^1].Date), muted);
            context.DrawText(last, new Point(left + plotWidth - last.Width, top + plotHeight + 6));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);

    private static string DayLabel(DateOnly day) => day.ToString("d MMM", CultureInfo.CurrentCulture);
}
