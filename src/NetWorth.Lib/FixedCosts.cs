namespace NetWorth.Lib;

/// <summary>
/// Finds the fixed costs in a list of payments: the same payee on the same account, about the same
/// amount, at a regular interval. A payee is what a rule would key on (<see cref="RuleKey"/>).
/// </summary>
public static class FixedCosts
{
    // Two amounts are about the same when the larger is at most this many times the smaller, so a
    // price rise of up to half stays the same cost.
    private const double AboutTheSame = 1.5;

    // At a payee with more payment days than this per 30 days, a shop, amounts that are only about
    // the same come back by chance, so only the exact same amount counts.
    private const int ShopDaysPerMonth = 4;

    // A payment a year ago is at least this old, counted from the newest one.
    private const int YearAgoDays = 345;

    // Three payments show an interval; for a yearly cost that would take two years, so two do.
    private const int PaymentsNeeded = 3;
    private const int YearlyPaymentsNeeded = 2;

    // Four weeks and a month are told apart by the average days between payments. A month with
    // February in it can average 28.5, so below that only.
    private const double FourWeeklyBelowDays = 28.5;

    // The days between two payments that fit an interval, with room for weekends and short months.
    // The shortest comes first: it takes its payments before a longer one can pick them by chance.
    private static readonly (FixedCostInterval Interval, int Min, int Max)[] Gaps =
    [
        (FixedCostInterval.Monthly, 24, 37),
        (FixedCostInterval.Quarterly, 80, 101),
        (FixedCostInterval.HalfYearly, 170, 196),
        (FixedCostInterval.Yearly, 350, 380),
    ];

    /// <summary>
    /// The fixed costs that still run. <paramref name="dataUpTo"/> holds per account the date of its
    /// newest payment of any kind: a cost whose next payment should be there by then has stopped.
    /// </summary>
    public static IReadOnlyList<FixedCost> Find(IEnumerable<CostPayment> payments, IReadOnlyDictionary<long, DateOnly> dataUpTo)
    {
        var found = new List<FixedCost>();
        var payees = payments
            .Select(payment => (Payment: payment, Payee: PayeeOf(payment.Fields)))
            .Where(item => item.Payee is not null)
            .GroupBy(item => (item.Payment.AccountId, item.Payee), item => item.Payment);
        foreach (var payee in payees)
        {
            var open = payee.OrderBy(payment => payment.Date).ThenBy(payment => payment.Id).ToList();
            var upTo = dataUpTo[payee.Key.AccountId];
            // About the same amount first, so a price rise stays one cost. Then the exact same
            // amount, for the payments of a shop.
            if (!IsShop(open))
            {
                Take(open, AboutTheSame, upTo, found);
            }

            Take(open, 1, upTo, found);
        }

        return found;
    }

    private static (RuleKind Kind, string Key)? PayeeOf(PaymentFields fields) => RuleKey.For(fields) is { } match
        ? (match.Kind, match.Kind == RuleKind.Iban ? Ibans.KeyOf(match.Key) : match.Key.ToUpperInvariant())
        : null;

    private static bool IsShop(IReadOnlyList<CostPayment> payments)
    {
        var days = payments.Select(payment => payment.Date.DayNumber).Distinct().ToList();
        return days.Count * 30 > ShopDaysPerMonth * Math.Max(30, days[^1] - days[0]);
    }

    // Takes every series out of the open payments, one interval at a time and newest first, and
    // keeps the ones that still run.
    private static void Take(List<CostPayment> open, double within, DateOnly upTo, List<FixedCost> found)
    {
        foreach (var gap in Gaps)
        {
            var needed = gap.Interval == FixedCostInterval.Yearly ? YearlyPaymentsNeeded : PaymentsNeeded;
            for (var newest = open.Count - 1; newest >= 0; newest--)
            {
                var series = SeriesFrom(open, newest, within, gap.Min, gap.Max);
                if (series.Count < needed || IsChance(open, series, exact: within <= 1))
                    continue;

                var taken = series.Select(payment => payment.Id).ToHashSet();
                open.RemoveAll(payment => taken.Contains(payment.Id));
                // The rest of the series sat before this one, so the next older payment moved down.
                newest -= series.Count(payment => payment.Date <= series[0].Date) - 1;
                if (upTo.DayNumber - series[0].Date.DayNumber <= gap.Max)
                {
                    found.Add(CostOf(series, gap.Interval));
                }
            }
        }
    }

    // A payee paid at random times also has a few payments an interval apart. So amounts that are
    // only about the same count when most of what the payee got in that time is in the series.
    // Three times the exact same amount needs no such proof; two, the thinnest, only count with
    // nothing else in between.
    private static bool IsChance(IReadOnlyList<CostPayment> open, IReadOnlyList<CostPayment> series, bool exact)
    {
        var between = open.Count(payment => payment.Date > series[^1].Date && payment.Date < series[0].Date)
            - (series.Count - 2);
        return series.Count == 2 ? between > 0 : !exact && between >= series.Count;
    }

    private static FixedCost CostOf(IReadOnlyList<CostPayment> series, FixedCostInterval interval)
    {
        var latest = series[0];
        if (interval == FixedCostInterval.Monthly
            && (latest.Date.DayNumber - series[^1].Date.DayNumber) / (double)(series.Count - 1) < FourWeeklyBelowDays)
        {
            interval = FixedCostInterval.FourWeekly;
        }

        var yearAgo = series.FirstOrDefault(payment => latest.Date.DayNumber - payment.Date.DayNumber >= YearAgoDays);
        var sinceNewAmount = series.TakeWhile(payment => payment.CostCents == latest.CostCents).ToList();
        // A rise is a new price after a steady one. A bill that differs every time has no price to rise.
        var older = series.Skip(sinceNewAmount.Count).ToList();
        var isRise = yearAgo is not null && latest.CostCents > yearAgo.CostCents && older.Count > 0
            && (older[0].CostCents == yearAgo.CostCents || (older.Count > 1 && older[0].CostCents == older[1].CostCents));

        return new FixedCost(
            latest.Id,
            interval,
            latest.CostCents,
            latest.Date,
            yearAgo?.CostCents,
            sinceNewAmount[^1].Date,
            isRise);
    }

    // The series that ends at a payment, newest first. Each step back goes to the payment with the
    // closest amount among those an interval earlier; of equal amounts the nearest one. Payments
    // in between, such as a one-off bill of the same payee, are passed over.
    private static List<CostPayment> SeriesFrom(IReadOnlyList<CostPayment> open, int newest, double within, int min, int max)
    {
        var series = new List<CostPayment> { open[newest] };
        var index = newest - 1;
        while (index >= 0)
        {
            var last = series[^1];
            var previous = -1;
            for (; index >= 0; index--)
            {
                var candidate = open[index];
                var days = last.Date.DayNumber - candidate.Date.DayNumber;
                if (days > max)
                    break;

                if (days < min || !IsAboutTheSame(candidate.CostCents, last.CostCents, within))
                    continue;

                if (previous < 0 || Math.Abs(candidate.CostCents - last.CostCents) < Math.Abs(open[previous].CostCents - last.CostCents))
                {
                    previous = index;
                }
            }

            if (previous < 0)
                break;

            series.Add(open[previous]);
            index = previous - 1;
        }

        return series;
    }

    private static bool IsAboutTheSame(long a, long b, double within) => Math.Max(a, b) <= Math.Min(a, b) * within;
}
