using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The net worth per month as an area chart over a zero line. The same numbers sit in the table
/// next to it, so the chart draws no text a screen reader must read. The colours come from
/// the app's resources, whose contrast ColorTests proves.
/// </summary>
public sealed class NetWorthChart : Control
{
    // Internal so a test can compute where the plot and its zero line sit.
    internal const double LabelWidth = 72;
    internal const double LabelHeight = 24;
    private const double TopPadding = 8;
    internal const double RightPadding = 8;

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
        if (points.Count == 0 || width <= LabelWidth + RightPadding || height <= TopPadding + LabelHeight)
        {
            return;
        }

        var left = LabelWidth;
        var top = TopPadding;
        var plotWidth = width - LabelWidth - RightPadding;
        var plotHeight = height - TopPadding - LabelHeight;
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

        var line = Resource("Line");
        var muted = Resource("Muted");
        var gridPen = new Pen(line, 1);
        var typeface = Typeface.Default;

        // The gridlines and their amounts, four steps over the range.
        for (var step = 0; step <= 4; step++)
        {
            var cents = lowest + ((highest - lowest) * step / 4);
            var y = Y(cents);
            context.DrawLine(gridPen, new Point(left, y), new Point(left + plotWidth, y));
            var label = new FormattedText(AmountText.Euros(cents), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, muted);
            context.DrawText(label, new Point(left - 6 - label.Width, y - (label.Height / 2)));
        }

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

        context.DrawGeometry(Resource("Soft"), null, areaGeometry);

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

        context.DrawGeometry(null, new Pen(Resource("Accent"), 2), lineGeometry);

        // The month labels, every so many months so they do not overlap: round up, so the labels
        // sit at least 64 px apart instead of slipping under it.
        var every = LabelInterval(points.Count, plotWidth);
        for (var index = 0; index < points.Count; index += every)
        {
            var label = new FormattedText(MonthLabel(points[index].Month, index == 0), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, muted);
            var x = Math.Clamp(X(index) - (label.Width / 2), left, left + plotWidth - label.Width);
            context.DrawText(label, new Point(x, top + plotHeight + 6));
        }
    }

    // How many months sit between two month labels, so the labels stay at least 64 px apart:
    // rounded up, because rounding down lets them slip under that.
    internal static int LabelInterval(int pointCount, double plotWidth) =>
        Math.Max(1, (int)Math.Ceiling(pointCount * 64.0 / plotWidth));

    // The short month name, with the year on the first label and on every January.
    private static string MonthLabel(string month, bool first)
    {
        var date = BalanceSeries.DateOf(month);
        var name = date.ToString("MMM", CultureInfo.CurrentCulture);
        return first || date.Month == 1 ? $"{name} '{date:yy}" : name;
    }

    private static IBrush Resource(string key) =>
        Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var value)
            ? (IBrush)value!
            : throw new InvalidOperationException($"The app has no brush named '{key}', so the chart cannot draw.");

    // A screen reader gets the chart as an image with its name; the same numbers sit in the table
    // next to it, so the chart itself draws no text to read.
    protected override AutomationPeer OnCreateAutomationPeer() => new ChartAutomationPeer(this);

    private sealed class ChartAutomationPeer : ControlAutomationPeer
    {
        private readonly NetWorthChart _chart;

        public ChartAutomationPeer(NetWorthChart chart) : base(chart) => _chart = chart;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string? GetNameCore() => AutomationProperties.GetName(_chart);
    }
}
