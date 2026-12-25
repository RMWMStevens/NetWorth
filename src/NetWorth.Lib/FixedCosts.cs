namespace NetWorth.Lib;

/// <summary>
/// Finds the fixed costs in a list of payments: the same payee on the same account, about the same
/// amount, at a regular interval. A payee is what a rule would key on (<see cref="RuleKey"/>),
/// except that a payment a rule would key on words is grouped by its creditor ID or IBAN, when it
/// has one.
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

    // For a yearly cost seen twice with other payments of the payee in between: how close an amount
    // of those others is too close, and how many there may be.
    private const double Close = 1.1;
    private const int OthersInAYear = 3;

    // How far the newest payment of another amount may be off the usual day, in days: months and
    // weekends move it up to this much.
    private const int DaysOff = 4;

    // Four weeks and a month are told apart by the average days between payments. A month with
    // February in it can average 28.5, so below that only.
    private const double FourWeeklyBelowDays = 28.5;

    // The least average days between the payments of a contract next to another of its price.
    // Payments every two weeks with one a day or two late average up to 29. A young pair of
    // contracts over February can average that too, and is then left out until it has more history.
    private const double ContractDaysApart = 29.5;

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
            var isShop = IsShop(open);
            if (!isShop)
            {
                Take(open, AboutTheSame, isShop, upTo, found);
            }

            Take(open, 1, isShop, upTo, found);
        }

        return found;
    }

    internal static (RuleKind Kind, string Key)? PayeeOf(PaymentFields fields)
    {
        if (RuleKey.For(fields) is not { } match)
        {
            return null;
        }

        // A keyword key is the whole description, which can hold another number on every payment.
        // The amounts and the interval keep the shops of one service apart.
        if (match.Kind == RuleKind.Keyword)
        {
            if (fields.CreditorId is { Length: > 0 } creditorId)
            {
                return (RuleKind.CreditorId, creditorId.ToUpperInvariant());
            }

            if (fields.CounterpartyIban is { Length: > 0 } iban)
            {
                return (RuleKind.Iban, Ibans.KeyOf(iban));
            }
        }

        return (match.Kind, match.Kind == RuleKind.Iban ? Ibans.KeyOf(match.Key) : match.Key.ToUpperInvariant());
    }

    private static bool IsShop(IReadOnlyList<CostPayment> payments)
    {
        var days = payments.Select(payment => payment.Date.DayNumber).Distinct().ToList();
        return days.Count * 30 > ShopDaysPerMonth * Math.Max(30, days[^1] - days[0]);
    }

    // Takes every series out of the open payments, one interval at a time and newest first, and
    // keeps the ones that still run.
    private static void Take(List<CostPayment> open, double within, bool isShop, DateOnly upTo, List<FixedCost> found)
    {
        foreach (var gap in Gaps)
        {
            var needed = gap.Interval == FixedCostInterval.Yearly ? YearlyPaymentsNeeded : PaymentsNeeded;
            for (var newest = open.Count - 1; newest >= 0; newest--)
            {
                var series = SeriesFrom(open, newest, within, gap.Min, gap.Max);
                if (series.Count < needed
                    || IsOffItsDay(series, upTo, gap.Max)
                    || IsChance(open, series, exact: within <= 1, isShop))
                {
                    continue;
                }

                var taken = series.Select(payment => payment.Id).ToHashSet();
                open.RemoveAll(payment => taken.Contains(payment.Id));
                // The rest of the series sat before this one, so the next older payment moved down.
                newest -= series.Count - 1;
                if (upTo.DayNumber - series[0].Date.DayNumber <= gap.Max)
                {
                    found.Add(CostOf(series, gap.Interval));
                }
            }
        }
    }

    // A newest payment with another amount, well off the day of a steady cost that still runs
    // without it, is another bill of the payee: the series starts at the one before it.
    private static bool IsOffItsDay(IReadOnlyList<CostPayment> series, DateOnly upTo, int longestGap) =>
        series.Count > 2
        && upTo.DayNumber - series[1].Date.DayNumber <= longestGap
        && series[0].CostCents != series[1].CostCents
        && series[1].CostCents == series[2].CostCents
        && Math.Abs(
            series[0].Date.DayNumber - series[1].Date.DayNumber
            - (series[1].Date.DayNumber - series[2].Date.DayNumber)) > DaysOff;

    // A payee paid at random times, or more often than the interval, also has payments an interval
    // apart. Such a series is chance.
    private static bool IsChance(
        IReadOnlyList<CostPayment> open,
        IReadOnlyList<CostPayment> series,
        bool exact,
        bool isShop)
    {
        var taken = series.Select(payment => payment.Id).ToHashSet();
        var between = open
            .Where(payment => payment.Date > series[^1].Date && payment.Date < series[0].Date && !taken.Contains(payment.Id))
            .ToList();
        // Two payments are thin proof. With other payments in between, both must be on one day of
        // the month, and the others few and unlike them.
        if (series.Count == 2)
        {
            return between.Count > 0
                && (between.Count > OthersInAYear
                    || !IsOnOneDay(series)
                    || between.Any(payment => IsAboutTheSame(payment.CostCents, series[0].CostCents, Close)));
        }

        // The same amounts coming back in between: the payee is paid more often than this. At a
        // payee that is no shop one such payment can be an extra one, if the series has a fixed day.
        var amounts = series.Select(payment => payment.CostCents).ToHashSet();
        var days = series.Select(payment => payment.Date).ToHashSet();
        var again = between.Where(payment => amounts.Contains(payment.CostCents) && !days.Contains(payment.Date)).ToList();
        if (again.Count * 2 >= series.Count - 1
            && (exact || again.Count > 1 || !IsOnOneDay(series))
            && (isShop || !AreOtherContracts(series, again)))
        {
            return true;
        }

        if (exact)
        {
            return false;
        }

        // Amounts that are only about the same need the series to be most of what the payee got. An
        // amount that comes back three times is another cost of the payee and does not count.
        var common = open.GroupBy(payment => payment.CostCents).Where(group => group.Count() >= PaymentsNeeded)
            .Select(group => group.Key).ToHashSet();
        return between.Count(payment => !common.Contains(payment.CostCents)) >= series.Count;
    }

    // Contracts of one price are each paid on their own day of the month. Payments every week or
    // two move through the month, but in a short history they can look like two contracts, so the
    // payments of the series must also be a full month apart on average. Finds up to three such
    // contracts.
    private static bool AreOtherContracts(IReadOnlyList<CostPayment> series, IReadOnlyList<CostPayment> others) =>
        IsOnOneDay(series)
        && DaysApart(series) >= ContractDaysApart
        && others.Count <= 2 * series.Count
        && others.All(one => others.Count(other => IsOnOneDay([one, other])) > 1);

    private static bool IsOnOneDay(IReadOnlyList<CostPayment> payments)
    {
        // Days apart within a month of 31, so the 31st and the 1st are next to each other.
        var apart = payments.Select(payment => ((payment.Date.Day - payments[0].Date.Day + 46) % 31) - 15).ToList();
        return apart.Max() - apart.Min() <= DaysOff;
    }

    // The average days between the payments of a series.
    private static double DaysApart(IReadOnlyList<CostPayment> series) =>
        (series[0].Date.DayNumber - series[^1].Date.DayNumber) / (double)(series.Count - 1);

    private static FixedCost CostOf(IReadOnlyList<CostPayment> series, FixedCostInterval interval)
    {
        var latest = series[0];
        if (interval == FixedCostInterval.Monthly && DaysApart(series) < FourWeeklyBelowDays)
        {
            interval = FixedCostInterval.FourWeekly;
        }

        var yearAgo = series.FirstOrDefault(payment => latest.Date.DayNumber - payment.Date.DayNumber >= YearAgoDays);
        var sinceNewAmount = series.TakeWhile(payment => payment.CostCents == latest.CostCents).ToList();
        // A rise is a new price after a steady one. A bill that differs every time has no price to rise.
        // One payment may sit between the old price and the new: a part of a month, between the two,
        // or any other amount, such as arrears, once the new price is paid twice.
        var older = series.Skip(sinceNewAmount.Count).Select(payment => payment.CostCents).ToList();
        bool IsSteadyAt(int index) => index < older.Count
            && (older[index] == yearAgo.CostCents || (index + 1 < older.Count && older[index] == older[index + 1]));
        var isRise = yearAgo is not null && latest.CostCents > yearAgo.CostCents
            && (IsSteadyAt(0)
                || (IsSteadyAt(1)
                    && (sinceNewAmount.Count > 1 || (older[0] > yearAgo.CostCents && older[0] < latest.CostCents))));

        return new FixedCost(
            latest.Id,
            interval,
            latest.CostCents,
            latest.Date,
            yearAgo?.CostCents,
            sinceNewAmount[^1].Date,
            isRise)
        {
            PaymentIds = series.Select(payment => payment.Id).ToList(),
        };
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
