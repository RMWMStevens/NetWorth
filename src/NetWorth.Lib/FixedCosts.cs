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

    // The days between two payments that fit an interval, with room for weekends and short months.
    // Monthly and every 4 weeks share a range and are told apart by the average.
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
            // amount, which tells apart two contracts with one payee.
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

    // Takes every series out of the open payments, newest first, and keeps the ones that still run.
    private static void Take(List<CostPayment> open, double within, DateOnly upTo, List<FixedCost> found)
    {
        for (var newest = open.Count - 1; newest >= 0; newest--)
        {
            var (series, range) = SeriesFrom(open, newest, within);
            if (range < 0)
                continue;

            var gap = Gaps[range];
            var needed = gap.Interval == FixedCostInterval.Yearly ? YearlyPaymentsNeeded : PaymentsNeeded;
            if (series.Count < needed)
                continue;

            var taken = series.Select(payment => payment.Id).ToHashSet();
            open.RemoveAll(payment => taken.Contains(payment.Id));
            // The rest of the series sat before this one, so the next older payment moved down.
            newest -= series.Count - 1;
            var latest = series[0];
            if (upTo.DayNumber - latest.Date.DayNumber > gap.Max)
                continue;

            var interval = gap.Interval;
            if (interval == FixedCostInterval.Monthly
                && (latest.Date.DayNumber - series[^1].Date.DayNumber) / (double)(series.Count - 1) < 29.5)
            {
                interval = FixedCostInterval.FourWeekly;
            }

            found.Add(new FixedCost(
                latest.Id,
                interval,
                latest.CostCents,
                latest.Date,
                series.FirstOrDefault(payment => latest.Date.DayNumber - payment.Date.DayNumber >= YearAgoDays)?.CostCents,
                series.TakeWhile(payment => payment.CostCents == latest.CostCents).Last().Date));
        }
    }

    // The series that ends at a payment, newest first, and the index of its gap range (-1 without
    // one). Each step back goes to the nearest earlier day with about the same amount, and to the
    // closest amount of that day; the series ends when that day does not fit the interval.
    private static (List<CostPayment> Series, int Range) SeriesFrom(IReadOnlyList<CostPayment> open, int newest, double within)
    {
        var series = new List<CostPayment> { open[newest] };
        var range = -1;
        var index = newest - 1;
        while (index >= 0)
        {
            var last = series[^1];
            CostPayment? previous = null;
            for (; index >= 0; index--)
            {
                var candidate = open[index];
                // No interval is longer than the last range, so nothing older can fit.
                if ((previous is not null && candidate.Date != previous.Date)
                    || last.Date.DayNumber - candidate.Date.DayNumber > Gaps[^1].Max)
                {
                    break;
                }

                if (candidate.Date == last.Date || !IsAboutTheSame(candidate.CostCents, last.CostCents, within))
                    continue;

                if (previous is null || Math.Abs(candidate.CostCents - last.CostCents) < Math.Abs(previous.CostCents - last.CostCents))
                {
                    previous = candidate;
                }
            }

            if (previous is null)
                break;

            var days = last.Date.DayNumber - previous.Date.DayNumber;
            var fits = Array.FindIndex(Gaps, gap => days >= gap.Min && days <= gap.Max);
            if (fits < 0 || (range >= 0 && fits != range))
                break;

            range = fits;
            series.Add(previous);
        }

        return (series, range);
    }

    private static bool IsAboutTheSame(long a, long b, double within) => Math.Max(a, b) <= Math.Min(a, b) * within;
}
