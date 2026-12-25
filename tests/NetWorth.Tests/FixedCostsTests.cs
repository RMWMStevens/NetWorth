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
    public void Find_AServiceWithAnotherNumberEachTime_GroupsByItsIban()
    {
        // The payee is only the service, so a rule keys on the description with its own number.
        for (var month = 6; month <= 11; month++)
        {
            var fields = new PaymentFields("NL00TEST0000000009", "PayPal Europe", null, $"{month}4711 Abonnement");
            _payments.Add(new CostPayment(month, Account, fields, new DateOnly(2026, month, 2), 999));
        }

        Assert.Equal(999, Assert.Single(Find()).AmountCents);
    }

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
        Assert.Equal(new DateOnly(2026, 12, 2), cost.NextDateFrom(new DateOnly(2026, 11, 30)));
        // With months that are not imported yet, the next date is still not in the past.
        Assert.Equal(new DateOnly(2027, 2, 2), cost.NextDateFrom(new DateOnly(2027, 1, 3)));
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
    public void Find_TwoContractsOfOnePayeeAndOneRises_KeepsBoth()
    {
        Monthly(1_750, 14, 5);
        Monthly(2_100, 13, 20, lastMonth: 10);
        Pay(new DateOnly(2026, 11, 20), 2_200);
        _payments.Sort((a, b) => a.Date.CompareTo(b.Date));

        var costs = Find().OrderBy(cost => cost.AmountCents).ToList();

        Assert.Equal([1_750, 2_200], costs.Select(cost => cost.AmountCents));
        Assert.Equal([null, 100L], costs.Select(cost => cost.RiseCents));
    }

    [Fact]
    public void Find_ThreeContractsOfOnePayeeAndOneRises_KeepsAll()
    {
        Monthly(1_750, 14, 5);
        Monthly(1_900, 14, 12);
        Monthly(2_100, 13, 20, lastMonth: 10);
        Pay(new DateOnly(2026, 11, 20), 2_200);
        _payments.Sort((a, b) => a.Date.CompareTo(b.Date));

        Assert.Equal([1_750, 1_900, 2_200], Find().Select(cost => cost.AmountCents).Order());
    }

    // Paid every week or every two weeks is none of the intervals.
    [Theory]
    [InlineData(7)]
    [InlineData(14)]
    public void Find_TheSameAmountMoreOftenThanMonthly_GivesNothing(int days)
    {
        for (var back = 25; back >= 0; back--)
        {
            Pay(UpTo.AddDays(-back * days), 4_000);
        }

        Assert.Empty(Find());
    }

    // A pro-rata month between the old price and the new one.
    [Fact]
    public void Find_ARiseWithAnAmountInBetween_IsStillARise()
    {
        Monthly(10_000, 13, lastMonth: 9);
        Pay(new DateOnly(2026, 10, 2), 11_700);
        Pay(new DateOnly(2026, 11, 2), 13_000);

        Assert.Equal(3_000, Assert.Single(Find()).RiseCents);
    }

    [Fact]
    public void Find_AYearlyCostWithAnotherBillInBetween_IsFound()
    {
        Pay(new DateOnly(2025, 9, 20), 40_000);
        Pay(new DateOnly(2026, 3, 1), 5_000);
        Pay(new DateOnly(2026, 6, 1), 7_500);
        Pay(new DateOnly(2026, 9, 20), 41_000);

        Assert.Equal(41_000, Assert.Single(Find()).AmountCents);
    }

    [Fact]
    public void Find_AYearlyCostThatRoseALotWithAnotherBillInBetween_IsFound()
    {
        Pay(new DateOnly(2025, 9, 20), 40_000);
        Pay(new DateOnly(2026, 3, 1), 5_000);
        Pay(new DateOnly(2026, 9, 20), 46_000);

        Assert.Equal(6_000, Assert.Single(Find()).RiseCents);
    }

    // Two payments a year apart with other payments in between are too thin a proof when they are
    // not on one day of the month, when the others are many, or when one of them is about as large.
    [Theory]
    [InlineData(30, 1, 5_000)]
    [InlineData(20, 4, 5_000)]
    [InlineData(20, 1, 39_000)]
    public void Find_TwoPaymentsAYearApartWithOthersInBetween_GivesNothing(int lastDay, int others, long otherCents)
    {
        DateOnly[] dates = [new(2025, 12, 1), new(2026, 2, 10), new(2026, 5, 1), new(2026, 7, 10)];
        Pay(new DateOnly(2025, 9, 20), 40_000);
        for (var index = 0; index < others; index++)
        {
            Pay(dates[index], otherCents + (index * 3_000));
        }

        Pay(new DateOnly(2026, 9, lastDay), 40_000);

        Assert.Empty(Find());
    }

    // A second bill of the same payee, such as the own risk of a health insurer.
    [Theory]
    [InlineData(2026, 10, 20)]
    [InlineData(2026, 9, 20)]
    [InlineData(2026, 11, 20)]
    [InlineData(2026, 11, 28)]
    public void Find_AOneOffBillOfThePayee_LeavesTheCost(int year, int month, int day)
    {
        Monthly(15_240, 14);
        Pay(new DateOnly(year, month, day), 14_000);

        var cost = Assert.Single(Find());

        Assert.Equal(15_240, cost.AmountCents);
        Assert.Equal(15_240, cost.YearAgoCents);
    }

    // February makes the average of three monthly payments 29 days.
    [Fact]
    public void Find_AMonthlyCostOverFebruary_IsNotEveryFourWeeks()
    {
        Pay(new DateOnly(2026, 2, 2), 1_000);
        Pay(new DateOnly(2026, 3, 2), 1_000);
        Pay(new DateOnly(2026, 4, 1), 1_000);

        var cost = Assert.Single(Find(new DateOnly(2026, 4, 10)));

        Assert.Equal(FixedCostInterval.Monthly, cost.Interval);
    }

    // Such as two or three phone subscriptions of one price, also young ones.
    [Theory]
    [InlineData(12, new[] { 5, 5 })]
    [InlineData(12, new[] { 5, 20 })]
    [InlineData(3, new[] { 5, 20 })]
    [InlineData(12, new[] { 5, 12, 20 })]
    [InlineData(3, new[] { 5, 12, 20 })]
    public void Find_ContractsOfTheSamePrice_GivesEach(int months, int[] days)
    {
        foreach (var day in days)
        {
            Monthly(2_500, months, day);
        }

        _payments.Sort((a, b) => a.Date.CompareTo(b.Date));

        Assert.Equal(Enumerable.Repeat(2_500L, days.Length), Find().Select(cost => cost.AmountCents));
    }

    // January to March is 59 days: an average of 29.5, the least a contract may have.
    [Fact]
    public void Find_YoungContractsOverFebruary_GivesEach()
    {
        foreach (var month in new[] { 1, 2, 3 })
        {
            Pay(new DateOnly(2026, month, 5), 2_500);
            Pay(new DateOnly(2026, month, 20), 2_500);
        }

        Assert.Equal(2, Find(new DateOnly(2026, 3, 25)).Count);
    }

    [Fact]
    public void Find_AYoungCostWithOneExtraOfTheSameAmount_IsFound()
    {
        Monthly(899, 3);
        Pay(new DateOnly(2026, 10, 14), 899);
        _payments.Sort((a, b) => a.Date.CompareTo(b.Date));

        Assert.Equal(899, Assert.Single(Find()).AmountCents);
    }

    // Such as saving on four set days of the month: more often than monthly, not four contracts.
    // Over two years the payee is no shop.
    [Fact]
    public void Find_TheSameAmountOnFourDaysAMonth_GivesNothing()
    {
        foreach (var day in new[] { 1, 8, 15, 22 })
        {
            Monthly(2_500, 24, day);
        }

        _payments.Sort((a, b) => a.Date.CompareTo(b.Date));

        Assert.Empty(Find());
    }

    // Such as a cleaner in the first months, also when the last payment is a day or two late: two
    // payments about 28 days apart are not two contracts.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Find_EveryTwoWeeksForAFewMonths_GivesNothing(int late)
    {
        var last = new DateOnly(2025, 3, 1);
        for (var back = 5; back >= 1; back--)
        {
            Pay(last.AddDays(-back * 14), 4_000);
        }

        Pay(last.AddDays(late), 4_000);

        Assert.Empty(Find(last.AddDays(late)));
    }

    [Fact]
    public void Find_TwoExtrasOfTheSameAmountOnOtherDays_GivesNothing()
    {
        Monthly(899, 3);
        Pay(new DateOnly(2026, 9, 20), 899);
        Pay(new DateOnly(2026, 10, 14), 899);
        _payments.Sort((a, b) => a.Date.CompareTo(b.Date));

        Assert.Empty(Find());
    }

    [Fact]
    public void Find_TheSameAmountAgainAndNoFixedDay_GivesNothing()
    {
        Pay(new DateOnly(2026, 9, 2), 899);
        Pay(new DateOnly(2026, 10, 4), 899);
        Pay(new DateOnly(2026, 10, 20), 899);
        Pay(new DateOnly(2026, 11, 9), 899);

        Assert.Empty(Find());
    }

    // A debit on the 1st moves to the next working day: the 4th of May, then the 1st of June.
    [Fact]
    public void Find_ARiseAfterAMovedDay_KeepsTheCost()
    {
        Pay(new DateOnly(2026, 3, 2), 95_000);
        Pay(new DateOnly(2026, 4, 1), 95_000);
        Pay(new DateOnly(2026, 5, 4), 95_000);
        Pay(new DateOnly(2026, 6, 1), 99_000);

        var cost = Assert.Single(Find(new DateOnly(2026, 6, 30)));

        Assert.Equal(99_000, cost.AmountCents);
    }

    // One month above the new price, for arrears, or below the old one, for a credit.
    [Theory]
    [InlineData(11_500, 10_500)]
    [InlineData(9_500, 13_000)]
    public void Find_ARiseAfterOneOtherAmount_IsARiseOnceTheNewPriceIsPaidTwice(long other, long price)
    {
        Monthly(10_000, 12, lastMonth: 8);
        Pay(new DateOnly(2026, 9, 2), other);
        Pay(new DateOnly(2026, 10, 2), price);
        Pay(new DateOnly(2026, 11, 2), price);

        Assert.Equal(price - 10_000, Assert.Single(Find()).RiseCents);
    }

    // A phone bill with extra use in one month and less the next.
    [Fact]
    public void Find_ABillAboveUsualTwoMonths_IsNoPriceRise()
    {
        Monthly(2_500, 13, lastMonth: 9);
        Pay(new DateOnly(2026, 10, 2), 3_100);
        Pay(new DateOnly(2026, 11, 2), 2_700);

        Assert.Null(Assert.Single(Find()).RiseCents);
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
    public void Find_ABillThatVariesForOverAYear_IsNoPriceRise()
    {
        long[] amounts = [1_750, 1_980, 1_895, 1_832, 1_760, 1_990, 1_810, 1_875, 1_940, 1_785, 1_920, 1_850, 1_905, 2_015];
        for (var index = 0; index < amounts.Length; index++)
        {
            Pay(new DateOnly(2025, 10, 12).AddMonths(index), amounts[index]);
        }

        var cost = Assert.Single(Find());

        Assert.NotNull(cost.YearAgoCents);
        Assert.Null(cost.RiseCents);
    }

    // 200 shops with 156 visits each in two years, on days and with amounts that jump around, the
    // same on every run.
    [Fact]
    public void Find_ShopsWithChangingAmounts_GivesNothing()
    {
        ulong state = 20261225;
        int Next(int below)
        {
            state = (state * 6364136223846793005UL) + 1442695040888963407UL;
            return (int)((state >> 33) % (ulong)below);
        }

        for (var shop = 0; shop < 200; shop++)
        {
            foreach (var day in Enumerable.Range(0, 156).Select(_ => Next(730)).Order().ToList())
            {
                Pay(new DateOnly(2024, 12, 1).AddDays(day), 1_800 + Next(6_400), $"Buurtsuper {shop}");
            }
        }

        Assert.Empty(Find());
    }

    // The same at shops where only a few prices exist, so an amount comes back often. Some of the
    // 200 still line up by chance, about 1 in 6, but not nearly all of them.
    [Fact]
    public void Find_ShopsWithAFewPrices_GivesAlmostNothing()
    {
        long[] prices = [1_000, 2_000, 2_500, 5_000];
        ulong state = 20261225;
        int Next(int below)
        {
            state = (state * 6364136223846793005UL) + 1442695040888963407UL;
            return (int)((state >> 33) % (ulong)below);
        }

        for (var shop = 0; shop < 200; shop++)
        {
            foreach (var day in Enumerable.Range(0, 156).Select(_ => Next(730)).Order().ToList())
            {
                Pay(new DateOnly(2024, 12, 1).AddDays(day), prices[Next(prices.Length)], $"Kiosk {shop}");
            }
        }

        Assert.InRange(Find().Count, 0, 40);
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
