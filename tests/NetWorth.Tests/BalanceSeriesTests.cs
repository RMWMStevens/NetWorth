using NetWorth.Lib;

namespace NetWorth.Tests;

public class BalanceSeriesTests
{
    [Fact]
    public void CarryForward_WithAGap_KeepsTheEarlierBalance()
    {
        var balances = new List<MonthBalance>
        {
            new("2026-01", 1000),
            new("2026-03", 3000),
        };

        var series = BalanceSeries.CarryForward(balances, "2026-01", "2026-04");

        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-01", 1000),
                new("2026-02", 1000),
                new("2026-03", 3000),
                new("2026-04", 3000),
            },
            series);
    }

    [Fact]
    public void CarryForward_BeforeTheFirstBalance_LeavesTheMonthsOut()
    {
        var balances = new List<MonthBalance> { new("2026-03", 3000) };

        var series = BalanceSeries.CarryForward(balances, "2026-01", "2026-04");

        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-03", 3000),
                new("2026-04", 3000),
            },
            series);
    }

    [Fact]
    public void CarryForward_WithABalanceBeforeTheRange_CarriesItIn()
    {
        var balances = new List<MonthBalance> { new("2025-11", 500) };

        var series = BalanceSeries.CarryForward(balances, "2026-01", "2026-02");

        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-01", 500),
                new("2026-02", 500),
            },
            series);
    }

    [Fact]
    public void MonthsBefore_AcrossAYearBoundary_GoesBackTheRightMonths()
    {
        Assert.Equal("2025-11", BalanceSeries.MonthsBefore("2026-01", 2));
        Assert.Equal("2026-12", BalanceSeries.MonthsBefore("2026-01", -11));
    }

    [Fact]
    public void NextMonth_InDecember_RollsIntoTheNextYear()
    {
        Assert.Equal("2027-01", BalanceSeries.NextMonth("2026-12"));
    }
}
