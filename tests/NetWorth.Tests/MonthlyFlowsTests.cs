using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>
/// Income, spending, averages and the savings rate against an example worked out by hand (R13).
/// September: income 3000; housing 1000, groceries 200 with 20 back, so 1180 spent; 500 moved
/// between own accounts counts as neither. October: income 3000 and 30 without a category, so 3030;
/// groceries 250 and 50 without a category, so 300 spent. November: groceries 170, transport 1.
/// </summary>
public class MonthlyFlowsTests
{
    private static readonly MonthlyFlows Flows = new(
    [
        Flow(9, 1, Category.Income, 300_000),
        Flow(9, 3, Category.Housing, -100_000),
        Flow(9, 10, Category.Groceries, -20_000),
        Flow(9, 15, Category.Groceries, 2_000),
        Flow(9, 20, Category.OwnTransfer, -50_000),
        Flow(9, 20, Category.OwnTransfer, 50_000),
        Flow(10, 1, Category.Income, 300_000),
        Flow(10, 5, null, -5_000),
        Flow(10, 6, null, 3_000),
        Flow(10, 10, Category.Groceries, -25_000),
        Flow(11, 2, Category.Groceries, -17_000),
        Flow(11, 3, Category.Transport, -100),
    ]);

    private static readonly string[] SeptemberToNovember = ["2026-09", "2026-10", "2026-11"];

    [Fact]
    public void IncomeAndSpending_PerMonth_MatchTheHandCalculation()
    {
        Assert.Equal("2026-09", Flows.FirstMonth);
        Assert.Equal([300_000, 303_000, 0], SeptemberToNovember.Select(Flows.Income));
        Assert.Equal([118_000, 30_000, 17_100], SeptemberToNovember.Select(Flows.TotalSpending));
        Assert.Equal(18_000, Flows.Spending("2026-09", Category.Groceries));
        Assert.Equal(5_000, Flows.Spending("2026-10", null));
        Assert.Equal(0, Flows.Spending("2026-09", Category.OwnTransfer));
    }

    [Fact]
    public void Average_CountsOnlyTheMonthsFromTheFirstPayment_AndRounds()
    {
        // August is before the first payment: (180 + 250) / 2.
        Assert.Equal(21_500, Flows.Average(["2026-08", "2026-09", "2026-10"], Category.Groceries));
        Assert.Equal(20_000, Flows.Average(SeptemberToNovember, Category.Groceries));
        // 1 euro over three months is 33 cents.
        Assert.Equal(33, Flows.Average(SeptemberToNovember, Category.Transport));
        Assert.Null(Flows.Average(["2026-07", "2026-08"], Category.Groceries));
    }

    [Fact]
    public void Known_LeavesOutTheMonthsThePaymentsDoNotReach()
    {
        Assert.Equal(new DateOnly(2026, 11, 3), Flows.LastDate);
        Assert.Equal(SeptemberToNovember, Flows.Known(["2026-08", "2026-09", "2026-10", "2026-11", "2026-12"]));
        // December has no data, so it does not lower the average as a month with nothing spent would.
        Assert.Equal(17_000, Flows.Average(["2026-11", "2026-12"], Category.Groceries));
    }

    [Fact]
    public void SavingsRate_IsThePartOfTheIncomeNotSpent()
    {
        // Income 6030, spent 1180 + 300 + 171 = 1651.
        Assert.Equal((603_000 - 165_100) / 603_000.0, Flows.SavingsRate(SeptemberToNovember)!.Value, 10);
        Assert.Null(Flows.SavingsRate(["2026-11"]));
    }

    [Theory]
    [InlineData(Category.Income, -100, FlowKind.Income)]
    [InlineData(Category.OwnTransfer, -100, FlowKind.Neither)]
    [InlineData(Category.Moved, -100, FlowKind.Neither)]
    [InlineData(Category.Moved, 100, FlowKind.Neither)]
    [InlineData(Category.Groceries, 100, FlowKind.Spending)]
    [InlineData(null, 100, FlowKind.Income)]
    [InlineData(null, -100, FlowKind.Spending)]
    public void KindOf_GoesByTheCategory_AndByTheDirectionWithoutOne(Category? category, long cents, FlowKind expected) =>
        Assert.Equal(expected, MonthlyFlows.KindOf(category, cents));

    [Fact]
    public void Moved_CountsAsNeitherIncomeNorSpendingInBothDirections()
    {
        var flows = new MonthlyFlows(
        [
            Flow(9, 1, Category.Income, 300_000),
            Flow(9, 5, Category.Moved, -50_000),
            Flow(9, 20, Category.Moved, 20_000),
            Flow(9, 10, Category.Groceries, -20_000),
        ]);

        Assert.Equal(300_000, flows.Income("2026-09"));
        Assert.Equal(20_000, flows.TotalSpending("2026-09"));
        Assert.Equal(0, flows.Spending("2026-09", Category.Moved));
        // The savings rate treats the moved money as not spent.
        Assert.Equal((300_000 - 20_000) / 300_000.0, flows.SavingsRate(["2026-09"])!.Value, 10);
    }

    private static Flow Flow(int month, int day, Category? category, long cents) =>
        new(new DateOnly(2026, month, day), category, cents);
}
