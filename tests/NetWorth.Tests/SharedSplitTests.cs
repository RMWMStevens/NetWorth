using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

public class SharedSplitTests
{
    [Fact]
    public void Split_OfAnOddAmount_GivesTheTwoPartsThatAddUpToIt()
    {
        var split = new SharedSplit([new(null, Category.Groceries, -125_001)]);

        Assert.Equal(new SplitParts(62_501, 62_500), split.Half());
        // 3.000 and 2.000 of income: 60% of 1.250,01 is 750,006.
        Assert.Equal(new SplitParts(75_001, 50_000), split.ByIncome(300_000, 200_000));
    }

    [Theory]
    [InlineData(0, 200_000)]
    [InlineData(300_000, 0)]
    [InlineData(300_000, -100)]
    public void ByIncome_WhenOneHasNoIncome_IsNotKnown(long mine, long partner)
    {
        var split = new SharedSplit([new(null, Category.Groceries, -1_000)]);

        Assert.Null(split.ByIncome(mine, partner));
    }

    [Fact]
    public void Payments_FromNeitherPerson_AreCostsOrMoneyFromOthers()
    {
        var split = new SharedSplit(
        [
            // A move between two joint accounts counts for nothing.
            new(AccountOwner.Both, Category.OwnTransfer, -5_000),
            new(AccountOwner.Both, Category.OwnTransfer, 5_000),
            // To or from an own account without a said owner: no cost, and what comes in is from others.
            new(null, Category.OwnTransfer, -3_000),
            new(null, Category.OwnTransfer, 2_000),
            // Money in without a category.
            new(null, null, 700),
            // Money back with a spending category lowers the cost.
            new(null, Category.Groceries, -4_000),
            new(null, Category.Groceries, 1_000),
            new(null, null, -500),
        ]);

        Assert.Equal(new SplitParts(0, 0), split.PaidIn);
        Assert.Equal(2_700, split.FromOthersCents);
        Assert.Equal(3_500, split.CostCents);
        Assert.Equal([(Category.Groceries, 3_000L), (null, 500L)], split.Costs);
    }

    // As on the Spending screen, where a payment back in the category Income lowers the income.
    [Fact]
    public void Payments_WithTheCategoryIncomeThatGoOut_LowerWhatOthersPaidIn()
    {
        var split = new SharedSplit([new(null, Category.Income, 10_000), new(null, Category.Income, -4_000)]);

        Assert.Equal(6_000, split.FromOthersCents);
        Assert.Equal(0, split.CostCents);
    }

    [Fact]
    public void Payments_MovedToAPlatform_AreNoCostAndNotFromOthers()
    {
        // Money out to a platform is no cost, and money back from it is still the person's own.
        var split = new SharedSplit(
        [
            new(null, Category.Moved, -10_000),
            new(null, Category.Moved, 4_000),
        ]);

        Assert.Equal(0, split.CostCents);
        Assert.Equal(0, split.FromOthersCents);
        Assert.Empty(split.Costs);
        Assert.Equal(new SplitParts(0, 0), split.PaidIn);
    }
}
