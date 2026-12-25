using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The chart's own math and pixels: the month-label interval and the open line.</summary>
public class NetWorthChartTests
{
    // LabelInterval rounds up, because integer division lets the labels slip under the 64 px they need.
    // Under three years the months are named; from there on only the years, and on a narrow plot
    // only every few years.
    [Theory]
    [InlineData(35, 3000.0, "")]
    [InlineData(36, 3000.0, "2024,2025,2026")]
    [InlineData(100, 1000.0, "2024,2025,2026,2027,2028,2029,2030,2031")]
    [InlineData(100, 300.0, "2024,2026,2028,2030")]
    public void MonthLabels_NameOnlyTheYears_FromThreeYears(int months, double plotWidth, string years)
    {
        var list = Enumerable.Range(0, months).Select(offset => BalanceSeries.MonthOf(new DateOnly(2023, 2, 1).AddMonths(offset))).ToList();

        var labels = ChartParts.MonthLabels(list, plotWidth).Select(label => label.Text).ToList();

        if (years.Length == 0)
        {
            Assert.DoesNotContain(labels, label => label.All(char.IsDigit));
        }
        else
        {
            Assert.Equal(years.Split(','), labels);
        }
    }

    [Theory]
    [InlineData(12, 700.0)]
    [InlineData(13, 700.0)]
    [InlineData(24, 700.0)]
    [InlineData(100, 1000.0)]
    [InlineData(6, 900.0)]
    [InlineData(120, 500.0)]
    public void LabelInterval_KeepsLabelsAtLeast64PxApart(int pointCount, double plotWidth)
    {
        var every = ChartParts.LabelInterval(pointCount, plotWidth);
        // The chart spaces its points by plotWidth / (pointCount - 1); a single point has one label.
        var labelGap = pointCount > 1 ? every * plotWidth / (pointCount - 1) : plotWidth;
        Assert.True(
            every * plotWidth >= 64.0 * pointCount,
            $"{pointCount} points on {plotWidth} px: an interval of {every} puts the labels {labelGap:0.0} px apart");
    }

    [Theory]
    [InlineData(12, 700.0, 2)]
    [InlineData(24, 700.0, 3)]
    [InlineData(1, 700.0, 1)]
    [InlineData(0, 700.0, 1)]
    public void LabelInterval_RoundsUpAndNeverDropsBelowOne(int pointCount, double plotWidth, int expected)
    {
        Assert.Equal(expected, ChartParts.LabelInterval(pointCount, plotWidth));
    }

    [AvaloniaFact]
    public void Chart_WithBalancesAboveZero_DrawsNoAccentAlongTheZeroLine()
    {
        var points = Enumerable.Range(0, 12)
            .Select(index => new MonthBalance($"2025-{index + 1:00}", 100_00L + index * 10_00L))
            .ToList();
        var chart = new NetWorthChart { Points = points };
        var window = new Window { Width = 800, Height = 300, Content = chart };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            var bounds = chart.Bounds;
            Assert.True(bounds.Width > 100 && bounds.Height > 100, $"the chart is {bounds.Width}x{bounds.Height}");
            var origin = chart.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(origin);

            // The render ran: the month line leaves Accent pixels inside the chart.
            var accent = FramePixels.AccentColor();
            var inChart = FramePixels.Count(frame, new Rect(origin.Value, bounds.Size), accent);
            Assert.True(inChart > 20, $"only {inChart} accent pixels inside the chart, so the line did not draw");

            // Every balance is above zero, so the zero line is the plot's bottom edge; the open
            // line draws nothing along it.
            var zeroY = bounds.Height - ChartParts.LabelHeight;
            var band = new Rect(
                origin.Value.X + ChartParts.LabelWidth + 16,
                origin.Value.Y + zeroY - 3,
                bounds.Width - ChartParts.LabelWidth - ChartParts.RightPadding - 32,
                6);
            var onZeroLine = FramePixels.Count(frame, band, accent);
            Assert.Equal(0, onZeroLine);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
