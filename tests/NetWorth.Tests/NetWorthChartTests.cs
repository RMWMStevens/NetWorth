using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The chart's own math and pixels: the month-label interval, the round steps and the stacked bands.</summary>
public class NetWorthChartTests
{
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

    // LabelInterval rounds up, because integer division lets the labels slip under the 64 px they need.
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

    // A round step near a quarter of the range: 1, 2, 2.5 or 5 times a power of ten; a tie takes
    // the larger step.
    [Theory]
    [InlineData(2_400_000, 500_000)]
    [InlineData(3_000_000, 1_000_000)]
    [InlineData(1_200_000, 250_000)]
    [InlineData(100, 25)]
    [InlineData(4, 1)]
    public void RoundStep_IsARoundNumberNearAQuarterOfTheRange(long range, long expected)
    {
        Assert.Equal(expected, ChartParts.RoundStep(range));
    }

    // The mockup's own amounts on a 188 px plot: Investments (€ 10.102) and Current (€ 38.446) of
    // a total of € 230.392 put their labels at 0 and 8 px, each about 32 px high, so they overlap.
    [Fact]
    public void SpreadLabels_MovesOverlappingLabelsApart()
    {
        var tops = NetWorthChart.SpreadLabels([0, 8], 32, 0, 188);

        Assert.Equal(0, tops[0]);
        Assert.True(tops[1] - tops[0] >= 32, $"the labels sit {tops[1] - tops[0]} px apart");
    }

    [Fact]
    public void SpreadLabels_KeepsApartLabelsAtTheirHeightAndShiftsAGroupUp()
    {
        // Labels that already sit apart keep their height.
        Assert.Equal(new[] { 0.0, 100.0 }, NetWorthChart.SpreadLabels([0, 100], 32, 0, 188));

        // A group that passes the bottom shifts up as a whole, never above the top.
        var shifted = NetWorthChart.SpreadLabels([170, 178], 32, 0, 188);
        Assert.True(shifted[0] >= 0);
        Assert.True(shifted[^1] + 32 <= 188, $"the last label ends at {shifted[^1] + 32} px in a plot of 188 px");
    }

    // One dominant band puts its label at the plot top and small bands cluster near the zero line
    // at the bottom: the group is taller than the plot, so the labels pull together and the group
    // shifts into the plot instead of drawing over the month labels under it.
    [Fact]
    public void SpreadLabels_PullsATooTallGroupIntoThePlot()
    {
        var tops = NetWorthChart.SpreadLabels([8, 170, 172, 174], 32, 8, 188);

        Assert.Equal(4, tops.Count);
        for (var index = 0; index < tops.Count; index++)
        {
            Assert.True(tops[index] >= 8, $"label {index} sits at {tops[index]} px, above the plot top of 8 px");
            if (index > 0)
            {
                Assert.True(tops[index] - tops[index - 1] >= 32, $"labels {index - 1} and {index} sit {tops[index] - tops[index - 1]} px apart");
            }
        }

        Assert.True(tops[^1] + 32 <= 196, $"the last label ends at {tops[^1] + 32} px in a plot that ends at 196 px");
    }

    [AvaloniaFact]
    public void Chart_StacksTheBandsFromTheZeroLineUp()
    {
        var months = Enumerable.Range(0, 12).Select(index => $"2025-{index + 1:00}").ToList();
        var chart = new NetWorthChart
        {
            Bands =
            [
                new NetWorthBand("House", "€ 100", "Warn", months.Select(month => new MonthBalance(month, 100_00)).ToList()),
                new NetWorthBand("Current", "€ 50", "Accent", months.Select(month => new MonthBalance(month, 50_00)).ToList()),
            ],
        };
        var window = new Window { Width = 800, Height = 300, Content = chart };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            var origin = chart.TranslatePoint(new Point(0, 0), window)!.Value;
            var bounds = chart.Bounds;
            var plotWidth = bounds.Width - ChartParts.LabelWidth - NetWorthChart.BandLabelWidth;
            var plotHeight = bounds.Height - ChartParts.TopPadding - ChartParts.LabelHeight;
            // The house band (100 of the 150) takes the lower two thirds, the current band the upper third.
            var middleX = origin.X + ChartParts.LabelWidth + (plotWidth / 2);
            var house = new Rect(middleX - 5, origin.Y + ChartParts.TopPadding + (plotHeight / 2), 10, (plotHeight / 2) - 10);
            var current = new Rect(middleX - 5, origin.Y + ChartParts.TopPadding + 5, 10, (plotHeight / 3) - 10);
            Assert.True(FramePixels.Count(frame, house, FramePixels.ColorOf("Warn")) > 100, "the house band did not draw in its colour");
            Assert.True(FramePixels.Count(frame, current, FramePixels.AccentColor()) > 100, "the current band did not draw above the house band");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Chart_HangsANegativeBandUnderTheZeroLine()
    {
        var months = Enumerable.Range(0, 12).Select(index => $"2025-{index + 1:00}").ToList();
        var points = months.Select((month, index) => new MonthBalance(month, index < 6 ? 100_00 : -50_00)).ToList();
        var chart = new NetWorthChart { Bands = [new NetWorthBand("Current", "-€ 50", "Accent", points)] };
        var window = new Window { Width = 800, Height = 300, Content = chart };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            var origin = chart.TranslatePoint(new Point(0, 0), window)!.Value;
            var bounds = chart.Bounds;
            var plotWidth = bounds.Width - ChartParts.LabelWidth - NetWorthChart.BandLabelWidth;
            var plotHeight = bounds.Height - ChartParts.TopPadding - ChartParts.LabelHeight;
            // The range runs from -50 to 100, so zero sits at two thirds of the plot height.
            var zeroY = origin.Y + ChartParts.TopPadding + (plotHeight * 100_00 / 150_00);
            var above = new Rect(
                origin.X + ChartParts.LabelWidth + 5,
                origin.Y + ChartParts.TopPadding + 5,
                plotWidth * 0.40,
                zeroY - origin.Y - ChartParts.TopPadding - 10);
            var below = new Rect(
                origin.X + ChartParts.LabelWidth + (plotWidth * 0.60),
                zeroY + 5,
                plotWidth * 0.35,
                origin.Y + ChartParts.TopPadding + plotHeight - zeroY - 10);
            Assert.True(FramePixels.Count(frame, above, FramePixels.AccentColor()) > 100, "the positive months did not draw above the zero line");
            Assert.True(FramePixels.Count(frame, below, FramePixels.AccentColor()) > 100, "the negative months did not hang under the zero line");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
