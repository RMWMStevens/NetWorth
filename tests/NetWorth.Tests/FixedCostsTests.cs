using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>Which made-up payments count as a fixed cost.</summary>
public sealed class FixedCostsTests
{
    private const long Account = 1;

    private static readonly DateOnly UpTo = new(2026, 11, 30);

    private readonly List<CostPayment> _payments = [];

    private void Pay(DateOnly date, long cents, string payee = "Verzekering Voorbeeld") =>
        _payments.Add(new CostPayment(_payments.Count + 1, Account, new PaymentFields(null, payee, null, null), date, cents));

    // The last of the payments is the newest one at or before the end of the data.
    private void Monthly(long cents, int months, int day = 2, string payee = "Verzekering Voorbeeld", int lastMonth = 11)
    {
        for (var back = months - 1; back >= 0; back--)
        {
            Pay(new DateOnly(2026, lastMonth, day).AddMonths(-back), cents, payee);
        }
    }

    private IReadOnlyList<FixedCost> Find(DateOnly? upTo = null) =>
        FixedCosts.Find(_payments, new Dictionary<long, DateOnly> { [Account] = upTo ?? UpTo });

    [Fact]
    public void Find_APriceRise_StaysOneCostWithTheAmountOfAYearAgo()
    {
        for (var back = 13; back >= 2; back--)
        {
            Pay(new DateOnly(2026, 11, 2).AddMonths(-back), 15_240);
        }

        Monthly(16_000, 2);

        var cost = Assert.Single(Find());

        Assert.Equal(FixedCostInterval.Monthly, cost.Interval);
        Assert.Equal(16_000, cost.AmountCents);
        Assert.Equal(15_240, cost.YearAgoCents);
        Assert.Equal(760, cost.RiseCents);
        Assert.Equal(new DateOnly(2026, 10, 2), cost.AmountSince);
        Assert.Equal(16_000, cost.PerMonthCents);
        Assert.Equal(192_000, cost.PerYearCents);
        Assert.Equal(new DateOnly(2026, 12, 2), cost.NextDate);
    }

    // A large rise, such as a new energy contract, is still a rise from the first payment on.
    [Fact]
    public void Find_ARiseOfAHalf_StaysOneCost()
    {
        Monthly(10_000, 6, lastMonth: 10);
        Pay(new DateOnly(2026, 11, 2), 15_000);

        var cost = Assert.Single(Find());

        Assert.Equal(15_000, cost.AmountCents);
        Assert.Equal(new DateOnly(2026, 11, 2), cost.AmountSince);
    }

    [Theory]
    [InlineData(28, 3, FixedCostInterval.FourWeekly, 13)]
    [InlineData(91, 3, FixedCostInterval.Quarterly, 4)]
    [InlineData(182, 3, FixedCostInterval.HalfYearly, 2)]
    [InlineData(365, 2, FixedCostInterval.Yearly, 1)]
    public void Find_PaymentsAtAnInterval_GivesThatInterval(int days, int count, FixedCostInterval interval, int perYear)
    {
        for (var back = count - 1; back >= 0; back--)
        {
            Pay(UpTo.AddDays(-back * days), 12_000);
        }

        var cost = Assert.Single(Find());

        Assert.Equal(interval, cost.Interval);
        Assert.Equal(12_000 * perYear, cost.PerYearCents);
    }

    [Fact]
    public void Find_TooFewPayments_GivesNothing()
    {
        Monthly(1_000, 2);
        Pay(UpTo, 5_000, "Eenmalig Voorbeeld");

        Assert.Empty(Find());
    }

    [Theory]
    // Two contracts paid on the same day, and two on different days with amounts close together.
    [InlineData(2, 2)]
    [InlineData(5, 20)]
    public void Find_TwoContractsOfOnePayee_GivesBoth(int firstDay, int secondDay)
    {
        Monthly(1_750, 6, firstDay);
        Monthly(2_100, 6, secondDay);

        var costs = Find();

        Assert.Equal([1_750, 2_100], costs.Select(cost => cost.AmountCents).Order());
    }

    [Fact]
    public void Find_AYearlyCostNextToAMonthlyOne_GivesBoth()
    {
        Monthly(6_000, 14);
        Pay(new DateOnly(2025, 9, 20), 40_000);
        Pay(new DateOnly(2026, 9, 20), 41_000);

        var costs = Find();

        Assert.Equal([FixedCostInterval.Monthly, FixedCostInterval.Yearly], costs.Select(cost => cost.Interval).Order());
    }

    [Fact]
    public void Find_ABillThatVaries_IsOneCost()
    {
        long[] amounts = [1_750, 1_980, 1_750, 1_832, 1_750, 2_015];
        for (var index = 0; index < amounts.Length; index++)
        {
            Pay(new DateOnly(2026, 6, 12).AddMonths(index), amounts[index]);
        }

        var cost = Assert.Single(Find());

        Assert.Equal(2_015, cost.AmountCents);
        // Younger than a year, so there is nothing to compare with.
        Assert.Null(cost.YearAgoCents);
    }

    [Fact]
    public void Find_ShopsWithChangingAmounts_GivesNothing()
    {
        // Two years of visits on days and with amounts that jump around, the same on every run.
        for (var month = 0; month < 24; month++)
        {
            var first = new DateOnly(2024, 12, 1).AddMonths(month);
            for (var visit = 0; visit < 13; visit++)
            {
                var seed = month * 31 + visit * 7;
                Pay(first.AddDays(seed * 11 % 27), 1_800 + seed * 977 % 6_400, "Buurtsuper Voorbeeld");
            }

            for (var visit = 0; visit < 2; visit++)
            {
                var seed = month * 17 + visit * 5;
                Pay(first.AddDays(seed * 13 % 27), 4_200 + seed * 631 % 2_900, "Tankstation Voorbeeld");
            }
        }

        Assert.Empty(Find());
    }

    [Fact]
    public void Find_ASubscriptionAtAShop_IsFoundByItsExactAmount()
    {
        Monthly(899, 8, 7, "Webwinkel Voorbeeld");
        for (var day = 0; day < 210; day += 4)
        {
            Pay(new DateOnly(2026, 4, 20).AddDays(day), 2_000 + day * 13, "Webwinkel Voorbeeld");
        }

        var cost = Assert.Single(Find());

        Assert.Equal(899, cost.AmountCents);
    }

    [Fact]
    public void Find_ACostThatStopped_IsGone()
    {
        Monthly(3_250, 6, lastMonth: 9);

        Assert.Empty(Find());
        // With data up to just after the last payment it still runs.
        Assert.Single(Find(new DateOnly(2026, 10, 1)));
    }

    [Fact]
    public void Find_APaymentWithoutAPayee_IsLeftOut()
    {
        for (var back = 0; back < 6; back++)
        {
            _payments.Add(new CostPayment(back + 1, Account, new PaymentFields(null, null, null, null), UpTo.AddMonths(-back), 1_000));
        }

        Assert.Empty(Find());
    }
}
