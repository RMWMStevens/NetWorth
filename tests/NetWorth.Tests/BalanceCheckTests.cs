using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The balance check of R4: balance plus amount must equal the next balance.</summary>
public sealed class BalanceCheckTests
{
    private static BalanceRow Row(int day, long amountCents, long? balanceCents, long sequence) =>
        new(new DateOnly(2026, 1, day), amountCents, balanceCents, sequence, sequence);

    [Fact]
    public void FindGaps_AddingUp_ReturnsNoGaps()
    {
        var gaps = BalanceCheck.FindGaps([Row(2, 1000, 1000, 1), Row(5, -250, 750, 2), Row(9, 50, 800, 3)]);

        Assert.Empty(gaps);
    }

    [Fact]
    public void FindGaps_ABreak_ReportsTheDateOfTheRow()
    {
        var gaps = BalanceCheck.FindGaps([Row(2, 1000, 1000, 1), Row(5, -250, 700, 2)]);

        Assert.Equal([new DateOnly(2026, 1, 5)], gaps);
    }

    [Fact]
    public void FindGaps_WithoutABalance_SkipsThePair()
    {
        var gaps = BalanceCheck.FindGaps([Row(2, 1000, 1000, 1), Row(5, -250, null, 2), Row(9, 50, 800, 3)]);

        Assert.Empty(gaps);
    }

    [Fact]
    public void FindGaps_RowsOutOfOrder_SortsByDateAndSequence()
    {
        var gaps = BalanceCheck.FindGaps([Row(9, 50, 800, 3), Row(2, 1000, 1000, 1), Row(5, -250, 750, 2)]);

        Assert.Empty(gaps);
    }

    [Fact]
    public void FindGaps_SameDate_OrdersBySequenceNumber()
    {
        var gaps = BalanceCheck.FindGaps([Row(5, -250, 700, 2), Row(5, 1000, 1000, 1)]);

        Assert.Equal([new DateOnly(2026, 1, 5)], gaps);
    }
}
