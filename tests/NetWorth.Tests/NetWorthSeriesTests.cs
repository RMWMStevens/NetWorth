using NetWorth.Lib;

namespace NetWorth.Tests;

public class NetWorthSeriesTests
{
    [Fact]
    public void TotalPerMonth_WithTwoAccounts_SumsThemPerMonth()
    {
        var accounts = new List<AccountSeries>
        {
            new([new MonthBalance("2026-01", 1000), new MonthBalance("2026-02", 1500), new MonthBalance("2026-03", 1500)], 1.0),
            new([new MonthBalance("2026-02", 200), new MonthBalance("2026-03", 200)], 1.0),
        };

        var totals = NetWorthSeries.TotalPerMonth(accounts, "2026-01", "2026-03");

        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-01", 1000),
                new("2026-02", 1700),
                new("2026-03", 1700),
            },
            totals);
    }

    [Fact]
    public void TotalPerMonth_WithAHalfShare_RoundsHalfUpToWholeCents()
    {
        var accounts = new List<AccountSeries>
        {
            new([new MonthBalance("2026-01", 1001)], 0.5),
        };

        var totals = NetWorthSeries.TotalPerMonth(accounts, "2026-01", "2026-01");

        Assert.Equal(new List<MonthBalance> { new("2026-01", 501) }, totals);
    }

    [Fact]
    public void TotalPerMonth_WithAnAccountThatStartsLater_LeavesTheEarlierMonthsToTheOther()
    {
        var accounts = new List<AccountSeries>
        {
            new([new MonthBalance("2026-01", 1000), new MonthBalance("2026-02", 1000), new MonthBalance("2026-03", 1000)], 1.0),
            new([new MonthBalance("2026-03", 500)], 1.0),
        };

        var totals = NetWorthSeries.TotalPerMonth(accounts, "2026-01", "2026-03");

        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-01", 1000),
                new("2026-02", 1000),
                new("2026-03", 1500),
            },
            totals);
    }

    [Fact]
    public void TotalPerMonth_WithoutCarriedRows_LeavesTheGap()
    {
        var accounts = new List<AccountSeries>
        {
            new([new MonthBalance("2026-01", 1000), new MonthBalance("2026-03", 500)], 1.0),
        };

        var totals = NetWorthSeries.TotalPerMonth(accounts, "2026-01", "2026-03");

        Assert.Equal(new List<MonthBalance> { new("2026-01", 1000), new("2026-03", 500) }, totals);
    }

    [Fact]
    public void TotalPerMonth_WithoutAnyBalance_ReturnsNothing()
    {
        var accounts = new List<AccountSeries> { new([], 1.0) };

        Assert.Empty(NetWorthSeries.TotalPerMonth(accounts, "2026-01", "2026-03"));
    }
}
