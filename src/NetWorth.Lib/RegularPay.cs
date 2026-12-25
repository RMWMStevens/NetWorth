namespace NetWorth.Lib;

/// <summary>
/// The money in as the search for salaries reads it: per payer, without what comes on top of the pay,
/// which would end a series or move the salary day.
/// <list type="bullet">
/// <item>Holiday pay or a 13th month in the same payment counts as the usual pay.</item>
/// <item>Of two payments of about the pay in one month, the one further from the pay day is left
/// out.</item>
/// <item>A large payment days before the pay day, such as a bonus, is left out.</item>
/// <item>December pay that comes early counts on the pay day.</item>
/// </list>
/// </summary>
internal static class RegularPay
{
    // Two payments of one monthly series are at least this far apart.
    private const int ShortestMonthDays = 24;

    // Weekends and holidays move a pay day this much.
    private const int DaysOff = 4;

    public static IEnumerable<ForecastPayment> Of(IEnumerable<ForecastPayment> payments) =>
        payments
            .Where(payment => payment.Kind == FlowKind.Income && payment.AmountCents > 0)
            .GroupBy(payment => (payment.AccountId, Payer: FixedCosts.PayeeOf(payment.Fields)))
            .SelectMany(payer => OfPayer(payer.OrderBy(payment => payment.Date).ThenBy(payment => payment.Id).ToList()));

    private static IEnumerable<ForecastPayment> OfPayer(IReadOnlyList<ForecastPayment> payments)
    {
        // The largest payment per month over the last 12 months the payer paid in, so small payments
        // next to a salary, such as expenses paid back, do not count.
        var largest = payments
            .GroupBy(payment => (payment.Date.Year, payment.Date.Month))
            .OrderByDescending(month => month.Key)
            .Take(12)
            .Select(month => month.MaxBy(payment => payment.AmountCents)!)
            .ToList();
        var usual = Median(largest.Select(payment => payment.AmountCents));
        bool IsHigh(ForecastPayment payment) => payment.AmountCents * 2 > usual * 3;
        bool IsAboutThePay(ForecastPayment payment) => payment.AmountCents * 3 >= usual * 2;

        var pay = payments.Where(IsAboutThePay).ToList();
        var payDay = (int)Median(largest.Where(IsAboutThePay).Select(payment => (long)payment.Date.Day).DefaultIfEmpty(1));
        // The days a date is before the pay day, around the turn of the month.
        int Before(DateOnly date) => ((payDay - date.Day + 46) % 31) - 15;
        // Pay every 4 weeks moves through the month and has no pay day.
        var hasPayDay = pay.Count(payment => Math.Abs(Before(payment.Date)) <= DaysOff) * 4 >= pay.Count * 3;

        var kept = new List<ForecastPayment>();
        foreach (var payment in pay)
        {
            if (hasPayDay && IsHigh(payment) && payment.Date.Month != 12 && Before(payment.Date) > DaysOff)
            {
                continue;
            }

            var next = payment;
            if (kept.Count > 0 && payment.Date.DayNumber - kept[^1].Date.DayNumber < ShortestMonthDays)
            {
                var last = kept[^1];
                if ((last.Date.Year, last.Date.Month) == (payment.Date.Year, payment.Date.Month))
                {
                    var further = Math.Abs(Before(payment.Date)) - Math.Abs(Before(last.Date));
                    if (further < 0 || (further == 0 && payment.AmountCents < last.AmountCents))
                    {
                        kept[^1] = payment;
                    }

                    continue;
                }

                if (payment.Date.Month == 12 && payment.Date.Day < payDay)
                {
                    next = payment with { Date = new DateOnly(payment.Date.Year, 12, payDay) };
                }
            }

            kept.Add(next);
        }

        return payments.Where(payment => !IsAboutThePay(payment))
            .Concat(kept.Select(payment => IsHigh(payment) ? payment with { AmountCents = usual } : payment));
    }

    private static long Median(IEnumerable<long> values)
    {
        var sorted = values.Order().ToList();
        return sorted[sorted.Count / 2];
    }
}
