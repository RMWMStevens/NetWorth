using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The month balance of an account that saves no payments: the last row with a balance per month.</summary>
public sealed class MonthlyBalanceRowsTests
{
    private static BalanceRow Row(int day, long? balanceCents, long sequence, long id) =>
        new(new DateOnly(2026, 1, day), 0, balanceCents, sequence, id);

    [Fact]
    public void LastWithBalancePerMonth_WithARowWithoutABalanceLast_KeepsTheEarlierBalance()
    {
        var rows = new[] { Row(2, 1000, 1, 1), Row(5, 750, 2, 2), Row(9, null, 3, 3) };

        var month = Assert.Single(MonthlyBalanceRows.LastWithBalancePerMonth(rows));

        Assert.Equal(new DateOnly(2026, 1, 5), month.Date);
        Assert.Equal(750, month.BalanceAfterCents);
    }

    [Fact]
    public void LastWithBalancePerMonth_WithSeveralMonths_ReturnsOneRowPerMonth()
    {
        var rows = new[]
        {
            Row(2, 1000, 1, 1),
            Row(5, 750, 2, 2),
            new BalanceRow(new DateOnly(2026, 2, 1), 0, 900, 1, 3),
            new BalanceRow(new DateOnly(2026, 2, 3), 0, null, 2, 4),
        };

        var months = MonthlyBalanceRows.LastWithBalancePerMonth(rows);

        Assert.Equal(2, months.Count);
        Assert.Equal(new DateOnly(2026, 1, 5), months[0].Date);
        Assert.Equal(new DateOnly(2026, 2, 1), months[1].Date);
    }

    [Fact]
    public void LastWithBalancePerMonth_OnTheSameDate_OrdersBySequenceThenInsertion()
    {
        // The higher sequence number wins; on an equal sequence the later insertion wins.
        var bySequence = MonthlyBalanceRows.LastWithBalancePerMonth(new[] { Row(5, 700, 1, 1), Row(5, 800, 2, 2) });
        Assert.Equal(800, Assert.Single(bySequence).BalanceAfterCents);

        var byInsertion = MonthlyBalanceRows.LastWithBalancePerMonth(new[] { Row(5, 700, 1, 1), Row(5, 1000, 1, 2) });
        Assert.Equal(1000, Assert.Single(byInsertion).BalanceAfterCents);
    }
}
