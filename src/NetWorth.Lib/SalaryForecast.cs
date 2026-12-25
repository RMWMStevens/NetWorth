namespace NetWorth.Lib;

/// <summary>
/// The expected balance until the next salary. It runs from the newest payment to the day before the
/// salary, over the accounts with a salary or a fixed cost.
/// <list type="bullet">
/// <item>A salary is money in that counts as income, comes every month or 4 weeks and is at least
/// half as large as the largest such money in.</item>
/// <item>The next salary is the first one that is expected, of all the salaries.</item>
/// <item>Still to come: the fixed costs and the regular transfers to accounts that do not count, up
/// to the day before the salary. A transfer between two counted accounts changes only what a person
/// filter counts of them.</item>
/// <item>Usual spending: per day, the spending of the last 13 weeks that is no fixed cost.</item>
/// </list>
/// </summary>
public sealed record SalaryForecast(ForecastStatus Status)
{
    // An account whose payments stop more than this before the newest one is left out: its balance is
    // old.
    private const int StaleDays = 14;

    // A cost this many days late is still to come, and a file this far behind the newest one is as
    // new as it.
    private const int LateDays = 3;

    // A salary paid early before the holidays puts the next one expected days before its usual day,
    // and missing a salary is a whole month off.
    private const int SalaryLateDays = 10;

    // A salary whose newest payment is older than this, two months, is one that has ended.
    private const int EndedDays = 62;

    private const int UsualDays = 91;

    // Two payments of one monthly series are at least this far apart.
    private const int ShortestMonthDays = 24;

    public DateOnly SalaryDate { get; init; }

    /// <summary>The newest payment of the salary the forecast runs to.</summary>
    public long SalaryPaymentId { get; init; }

    public IReadOnlyList<ForecastDay> Days { get; init; } = [];

    public IReadOnlyList<long> AccountIds { get; init; } = [];

    /// <summary>The accounts left out because their payments stop long before the newest one.</summary>
    public IReadOnlyList<long> LeftOutAccountIds { get; init; } = [];

    public int PaymentsToCome { get; init; }

    /// <summary>What the payments still to come take from the balance.</summary>
    public long ToComeCents { get; init; }

    public long UsualPerDayCents { get; init; }

    public long ExpectedCents => Days[^1].BalanceCents;

    public static SalaryForecast Of(IReadOnlyList<ForecastAccount> accounts, IReadOnlyList<ForecastPayment> payments, DateOnly today)
    {
        // An account without a known balance is not given, and one without payments says nothing
        // about how far the data goes.
        var paying = payments.Select(payment => payment.AccountId).ToHashSet();
        var given = accounts.Where(account => paying.Contains(account.Id)).ToDictionary(account => account.Id);
        if (given.Count == 0)
        {
            return new SalaryForecast(ForecastStatus.NoSalary);
        }

        var known = payments.Where(payment => given.ContainsKey(payment.AccountId)).ToList();
        var newest = given.Values.Max(account => account.DataUpTo);
        var live = given.Values.Where(account => account.DataUpTo >= newest.AddDays(-StaleDays)).ToDictionary(account => account.Id);
        var dataUpTo = given.Values.ToDictionary(account => account.Id, account => account.DataUpTo);
        var byId = known.ToDictionary(payment => payment.Id);
        long AccountOf(FixedCost series) => byId[series.LatestPaymentId].AccountId;

        var allIncome = RegularIncome(known, dataUpTo);
        var allCosts = Find(known.Where(payment => payment.Kind == FlowKind.Spending && payment.AmountCents < 0), dataUpTo);
        // Only an account that would count is worth naming.
        var leftOut = allIncome.Concat(allCosts)
            .Select(AccountOf)
            .Where(id => !live.ContainsKey(id))
            .Distinct()
            .Order()
            .ToList();

        // Of all accounts, so a small benefit does not take the place of a salary on an account that
        // is left out. A salary that has ended, on an account out of use, does not count.
        var largest = allIncome.Where(found => found.LastDate >= newest.AddDays(-EndedDays))
            .Select(found => found.AmountCents)
            .DefaultIfEmpty()
            .Max();
        var salaries = allIncome.Where(found => live.ContainsKey(AccountOf(found)) && found.AmountCents * 2 >= largest).ToList();
        if (salaries.Count == 0)
        {
            return new SalaryForecast(ForecastStatus.NoSalary) { LeftOutAccountIds = leftOut };
        }

        var next = salaries
            .Select(salary => (Salary: salary, Date: NextSalaryDate(salary, live[AccountOf(salary)], newest)))
            .OrderBy(item => item.Date)
            .ThenByDescending(item => item.Salary.AmountCents)
            .First();
        // One that is late is due now, so it is the next day.
        var target = Max(next.Date, newest.AddDays(1));
        if (target < today)
        {
            return new SalaryForecast(ForecastStatus.DataTooOld)
            {
                SalaryDate = next.Date,
                SalaryPaymentId = next.Salary.LatestPaymentId,
                LeftOutAccountIds = leftOut,
            };
        }

        var own = known.Where(payment => live.ContainsKey(payment.AccountId)).ToList();
        var costs = allCosts.Where(found => live.ContainsKey(AccountOf(found))).ToList();
        var counted = salaries.Concat(costs).Select(AccountOf).ToHashSet();
        var countedAccounts = live.Values.Where(account => counted.Contains(account.Id)).ToList();
        var sent = own.Where(payment => payment.Kind == FlowKind.Neither && payment.AmountCents < 0 && counted.Contains(payment.AccountId)).ToList();

        // The counted account a transfer goes to, or null when it goes elsewhere.
        ForecastAccount? Receiver(ForecastPayment payment) =>
            payment.Kind == FlowKind.Neither && payment.Fields.CounterpartyIban is { } iban
                ? countedAccounts.FirstOrDefault(account => account.Id != payment.AccountId && account.IbanKeys.Contains(Ibans.KeyOf(iban)))
                : null;

        var events = new List<(DateOnly Date, double Cents)>();
        var toCome = 0;
        var toComeCents = 0.0;
        foreach (var cost in costs.Concat(Find(sent, dataUpTo)))
        {
            var latest = byId[cost.LatestPaymentId];
            var from = live[latest.AccountId];
            var to = Receiver(latest);
            foreach (var date in DatesOf(cost, from.DataUpTo.AddDays(-LateDays), target))
            {
                var change = -cost.AmountCents * from.Share;
                // The receiving account may already hold it, when its payments go further.
                if (to is not null && date > to.DataUpTo)
                {
                    change += cost.AmountCents * to.Share;
                }

                if (change == 0)
                {
                    continue;
                }

                events.Add((Max(date, from.DataUpTo.AddDays(1)), change));
                toCome++;
                toComeCents -= change;
            }
        }

        // A transfer to an account whose payments stop before it: the money is out of the balance of
        // the sender and not in that of the receiver yet. The sender may be an account that does not
        // count, such as savings.
        foreach (var payment in own.Where(payment => payment.AmountCents < 0))
        {
            if (Receiver(payment) is { } to && payment.Date > to.DataUpTo)
            {
                events.Add((payment.Date, -payment.AmountCents * to.Share));
            }
        }

        // A salary that arrived after the payments of its account stop, such as the partner's from an
        // older file.
        foreach (var salary in salaries)
        {
            var account = live[AccountOf(salary)];
            foreach (var date in DatesOf(salary, account.DataUpTo.AddDays(1), newest.AddDays(-LateDays)))
            {
                events.Add((date, salary.AmountCents * account.Share));
            }
        }

        var fixedPayments = costs.SelectMany(cost => cost.PaymentIds).ToHashSet();
        var usual = countedAccounts
            .Select(account => (account.DataUpTo, PerDay: UsualPerDay(account, own, fixedPayments) * account.Share))
            .ToList();

        return new SalaryForecast(ForecastStatus.Ready)
        {
            SalaryDate = target,
            SalaryPaymentId = next.Salary.LatestPaymentId,
            Days = DaysFrom(newest, target, countedAccounts.Sum(account => account.BalanceCents * account.Share), events, usual),
            AccountIds = counted.Order().ToList(),
            LeftOutAccountIds = leftOut,
            PaymentsToCome = toCome,
            ToComeCents = Round(toComeCents),
            UsualPerDayCents = Round(usual.Sum(item => item.PerDay)),
        };
    }

    // The money in that comes every month or 4 weeks. Holiday pay or a 13th month in the same payment
    // would end such a series, so a payment far above the usual pay of its payer counts as that pay.
    // One paid on its own, next to the usual pay, is left out: it would move the salary day.
    private static List<FixedCost> RegularIncome(IEnumerable<ForecastPayment> payments, IReadOnlyDictionary<long, DateOnly> dataUpTo)
    {
        var income = payments
            .Where(payment => payment.Kind == FlowKind.Income && payment.AmountCents > 0)
            .GroupBy(payment => (payment.AccountId, Payer: FixedCosts.PayeeOf(payment.Fields)))
            .SelectMany(payer =>
            {
                var usual = UsualPay(payer);
                bool IsHigh(ForecastPayment payment) => payment.AmountCents * 2 > usual * 3;
                bool IsBesidePay(ForecastPayment high) => payer.Any(other => !IsHigh(other)
                    && other.AmountCents * 3 >= usual * 2
                    && Math.Abs(other.Date.DayNumber - high.Date.DayNumber) < ShortestMonthDays);
                return payer
                    .Where(payment => !IsHigh(payment) || !IsBesidePay(payment))
                    .Select(payment => IsHigh(payment) ? payment with { AmountCents = usual } : payment);
            });
        return Find(income, dataUpTo)
            .Where(found => found.Interval is FixedCostInterval.Monthly or FixedCostInterval.FourWeekly)
            .ToList();
    }

    // The median of the largest payment per month, over the last 12 months the payer paid in, so
    // small payments next to a salary, such as expenses paid back, do not count.
    private static long UsualPay(IEnumerable<ForecastPayment> payments)
    {
        var largest = payments
            .GroupBy(payment => (payment.Date.Year, payment.Date.Month))
            .OrderByDescending(month => month.Key)
            .Take(12)
            .Select(month => month.Max(payment => payment.AmountCents))
            .Order()
            .ToList();
        return largest[largest.Count / 2];
    }

    private static DateOnly NextSalaryDate(FixedCost salary, ForecastAccount account, DateOnly newest)
    {
        // A date the file of the account reaches, without the salary in it, is late. A date after an
        // older file stops has more likely been paid since than not.
        var due = salary.NextDateFrom(account.DataUpTo.AddDays(-SalaryLateDays));
        return due <= account.DataUpTo || account.DataUpTo >= newest.AddDays(-LateDays)
            ? due
            : salary.NextDateFrom(newest.AddDays(-LateDays));
    }

    // The balance at the end of each day, from the newest payment to the day before the salary.
    private static List<ForecastDay> DaysFrom(
        DateOnly newest,
        DateOnly target,
        double balance,
        IReadOnlyList<(DateOnly Date, double Cents)> events,
        IReadOnlyList<(DateOnly DataUpTo, double PerDay)> usual)
    {
        var days = new List<ForecastDay>();
        var last = target.AddDays(-1);
        var taken = DateOnly.MinValue;
        for (var day = newest; day <= last; day = day.AddDays(1))
        {
            // The first day also takes what happened between the files of the accounts and the newest.
            balance += events.Where(item => item.Date > taken && (item.Date <= day || day == last)).Sum(item => item.Cents);
            balance -= usual.Sum(item => item.PerDay * DaysBetween(Max(item.DataUpTo, taken), day));
            taken = day;
            days.Add(new ForecastDay(day, Round(balance)));
        }

        return days;
    }

    private static IReadOnlyList<FixedCost> Find(IEnumerable<ForecastPayment> payments, IReadOnlyDictionary<long, DateOnly> dataUpTo) =>
        FixedCosts.Find(
            payments.Select(payment => new CostPayment(
                payment.Id, payment.AccountId, payment.Fields, payment.Date, Math.Abs(payment.AmountCents))),
            dataUpTo);

    // The dates a series is expected on, from the first day given up to the day before the end.
    private static IEnumerable<DateOnly> DatesOf(FixedCost series, DateOnly from, DateOnly end)
    {
        for (var date = series.NextDateFrom(from); date < end; date = series.NextDateFrom(date.AddDays(1)))
        {
            yield return date;
        }
    }

    // What is spent on a day on average, over the last weeks of the account or since its first
    // payment. Money back lowers it.
    private static double UsualPerDay(ForecastAccount account, IReadOnlyList<ForecastPayment> payments, HashSet<long> fixedCosts)
    {
        var mine = payments.Where(payment => payment.AccountId == account.Id).ToList();
        var start = Max(account.DataUpTo.AddDays(1 - UsualDays), mine.Min(payment => payment.Date));
        var spent = -mine
            .Where(payment => payment.Kind == FlowKind.Spending && payment.Date >= start && !fixedCosts.Contains(payment.Id))
            .Sum(payment => payment.AmountCents);
        return Math.Max(0, spent) / (double)(account.DataUpTo.DayNumber - start.DayNumber + 1);
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    private static int DaysBetween(DateOnly from, DateOnly to) => Math.Max(0, to.DayNumber - from.DayNumber);

    private static long Round(double cents) => (long)Math.Round(cents, MidpointRounding.AwayFromZero);
}
