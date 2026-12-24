using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The net worth per month as an area chart over a zero line. The same numbers sit in the table
/// next to it, so the chart draws no text a screen reader must read. The colours come from
/// the app's resources, whose contrast ColorTests proves.
/// </summary>
public sealed class NetWorthChart : Control
{
    private IReadOnlyList<MonthBalance> _points = [];

    public static readonly DirectProperty<NetWorthChart, IReadOnlyList<MonthBalance>> PointsProperty =
        AvaloniaProperty.RegisterDirect<NetWorthChart, IReadOnlyList<MonthBalance>>(
            nameof(Points),
            chart => chart.Points,
            (chart, value) => chart.Points = value);

    public IReadOnlyList<MonthBalance> Points
    {
        get => _points;
        set
        {
            _points = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var points = _points;
        var width = Bounds.Width;
        var height = Bounds.Height;
        const double left = ChartParts.LabelWidth;
        const double top = ChartParts.TopPadding;
        var plotWidth = width - left - ChartParts.RightPadding;
        var plotHeight = height - top - ChartParts.LabelHeight;
        if (points.Count == 0 || plotWidth <= 0 || plotHeight <= 0)
        {
            return;
        }

        var lowest = Math.Min(0, points.Min(point => point.BalanceCents));
        var highest = Math.Max(0, points.Max(point => point.BalanceCents));
        if (highest == lowest)
        {
            highest = lowest + 100;
        }

        double X(int index) => points.Count == 1
            ? left + (plotWidth / 2)
            : left + (index * plotWidth / (points.Count - 1));
        double Y(long cents) => top + ((highest - cents) * plotHeight / (highest - lowest));

        ChartParts.DrawAmountLines(context, lowest, highest, plotWidth, Y);

        // The area under the line, down to the zero line: filled only, without a pen, so no frame
        // appears around it.
        var areaGeometry = new StreamGeometry();
        using (var open = areaGeometry.Open())
        {
            open.BeginFigure(new Point(X(0), Y(points[0].BalanceCents)), true);
            for (var index = 1; index < points.Count; index++)
            {
                open.LineTo(new Point(X(index), Y(points[index].BalanceCents)));
            }

            open.LineTo(new Point(X(points.Count - 1), Y(0)));
            open.LineTo(new Point(X(0), Y(0)));
            open.EndFigure(true);
        }

        context.DrawGeometry(ChartParts.Resource("Soft"), null, areaGeometry);

        // The line itself: an open figure along the months, so no verticals show at the first and
        // last month or along zero.
        var lineGeometry = new StreamGeometry();
        using (var open = lineGeometry.Open())
        {
            open.BeginFigure(new Point(X(0), Y(points[0].BalanceCents)), false);
            for (var index = 1; index < points.Count; index++)
            {
                open.LineTo(new Point(X(index), Y(points[index].BalanceCents)));
            }

            open.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(ChartParts.Resource("Accent"), 2), lineGeometry);

        // The month labels, every so many months so they do not overlap.
        var muted = ChartParts.Resource("Muted");
        var every = ChartParts.LabelInterval(points.Count, plotWidth);
        for (var index = 0; index < points.Count; index += every)
        {
            var label = ChartParts.Label(ChartParts.MonthLabel(points[index].Month, index == 0), muted);
            var x = Math.Clamp(X(index) - (label.Width / 2), left, left + plotWidth - label.Width);
            context.DrawText(label, new Point(x, top + plotHeight + 6));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);
}
