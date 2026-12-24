using NetWorth.App;

namespace NetWorth.Tests;

/// <summary>The chart's month-label interval: the labels stay at least 64 px apart.</summary>
public class NetWorthChartTests
{
    // The old formula divided integers, which rounds down: 12 points on 700 px gave an interval
    // of 1, so the labels sat 58 px apart, under the 64 px their widths need.
    [Theory]
    [InlineData(12, 700.0)]
    [InlineData(13, 700.0)]
    [InlineData(24, 700.0)]
    [InlineData(100, 1000.0)]
    [InlineData(6, 900.0)]
    [InlineData(120, 500.0)]
    public void LabelInterval_KeepsLabelsAtLeast64PxApart(int pointCount, double plotWidth)
    {
        var every = NetWorthChart.LabelInterval(pointCount, plotWidth);
        Assert.True(
            every * plotWidth >= 64.0 * pointCount,
            $"{pointCount} points on {plotWidth} px: an interval of {every} puts the labels {every * plotWidth / pointCount:0.0} px apart");
    }

    [Theory]
    [InlineData(12, 700.0, 2)]
    [InlineData(24, 700.0, 3)]
    [InlineData(1, 700.0, 1)]
    [InlineData(0, 700.0, 1)]
    public void LabelInterval_RoundsUpAndNeverDropsBelowOne(int pointCount, double plotWidth, int expected)
    {
        Assert.Equal(expected, NetWorthChart.LabelInterval(pointCount, plotWidth));
    }
}
