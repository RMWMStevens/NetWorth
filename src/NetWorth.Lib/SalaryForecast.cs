namespace NetWorth.Lib;

/// <summary>
/// An account the forecast may count: its latest balance, how far its payments go, the share the
/// person filter counts of it and the IBAN keys a transfer to it shows.
/// </summary>
public sealed record ForecastAccount(long Id, double Share, long BalanceCents, DateOnly DataUpTo, IReadOnlyList<string> IbanKeys);

/// <summary>A payment as the forecast reads it, with the whole amount whatever the person filter is.</summary>
public sealed record ForecastPayment(long Id, long AccountId, PaymentFields Fields, DateOnly Date, long AmountCents, FlowKind Kind);

/// <summary>The expected balance at the end of a day.</summary>
public sealed record ForecastDay(DateOnly Date, long BalanceCents);

/// <summary>Whether there is a forecast, and when not, why.</summary>
public enum ForecastStatus
{
    Ready,
    NoSalary,
    DataTooOld,
}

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
    // An account whose payments stop this much before the newest one is left out: its balance is old.
    private const int StaleDays = 14;

    // A payment this many days late is still to come.
    private const int LateDays = 3;

    private const int UsualDays = 91;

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
        if (accounts.Count == 0)
        {
            return new SalaryForecast(ForecastStatus.NoSalary);
        }

        var newest = accounts.Max(account => account.DataUpTo);
        var live = accounts.Where(account => account.DataUpTo >= newest.AddDays(-StaleDays)).ToDictionary(account => account.Id);
        var dataUpTo = accounts.ToDictionary(account => account.Id, account => account.DataUpTo);
        var byId = payments.ToDictionary(payment => payment.Id);
        long AccountOf(FixedCost series) => byId[series.LatestPaymentId].AccountId;

        var allIncome = Find(payments.Where(payment => payment.Kind == FlowKind.Income && payment.AmountCents > 0), dataUpTo)
            .Where(found => found.Interval is FixedCostInterval.Monthly or FixedCostInterval.FourWeekly)
            .ToList();
        var allCosts = Find(payments.Where(payment => payment.Kind == FlowKind.Spending && payment.AmountCents < 0), dataUpTo);
        // Only an account that would count is worth naming.
        var leftOut = allIncome.Concat(allCosts)
            .Select(AccountOf)
            .Where(id => !live.ContainsKey(id))
            .Distinct()
            .Order()
            .ToList();
        var own = payments.Where(payment => live.ContainsKey(payment.AccountId)).ToList();

        var income = allIncome.Where(found => live.ContainsKey(AccountOf(found))).ToList();
        var largest = income.Count == 0 ? 0 : income.Max(found => found.AmountCents);
        var salaries = income.Where(found => found.AmountCents * 2 >= largest).ToList();
        if (salaries.Count == 0)
        {
            return new SalaryForecast(ForecastStatus.NoSalary) { LeftOutAccountIds = leftOut };
        }

        // The first salary still expected. One that is a few days late is due now, so it is the next
        // day.
        var next = salaries
            .Select(salary => (Salary: salary, Date: salary.NextDateFrom(newest.AddDays(-LateDays))))
            .OrderBy(item => item.Date)
            .ThenByDescending(item => item.Salary.AmountCents)
            .First();
        var target = next.Date > newest ? next.Date : newest.AddDays(1);
        if (target < today)
        {
            return new SalaryForecast(ForecastStatus.DataTooOld)
            {
                SalaryDate = next.Date,
                SalaryPaymentId = next.Salary.LatestPaymentId,
                LeftOutAccountIds = leftOut,
            };
        }

        var costs = allCosts.Where(found => live.ContainsKey(AccountOf(found))).ToList();
        var counted = salaries.Concat(costs).Select(AccountOf).ToHashSet();
        var transfers = Find(
            own.Where(payment => payment.Kind == FlowKind.Neither && payment.AmountCents < 0 && counted.Contains(payment.AccountId)),
            dataUpTo);

        var events = new List<(DateOnly Date, double Cents)>();
        var toCome = 0;
        var toComeCents = 0.0;
        foreach (var cost in costs.Concat(transfers))
        {
            var latest = byId[cost.LatestPaymentId];
            var from = live[latest.AccountId];
            var toKey = latest.Kind == FlowKind.Neither ? latest.Fields.CounterpartyIban : null;
            var to = toKey is null
                ? null
                : live.Values.FirstOrDefault(account => counted.Contains(account.Id) && account.IbanKeys.Contains(Ibans.KeyOf(toKey)));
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

                events.Add((Later(date, from.DataUpTo), change));
                toCome++;
                toComeCents -= change;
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
        var usual = live.Values
            .Where(account => counted.Contains(account.Id))
            .Select(account => (account.DataUpTo, PerDay: UsualPerDay(account, own, fixedPayments) * account.Share))
            .ToList();

        var balance = live.Values.Where(account => counted.Contains(account.Id)).Sum(account => account.BalanceCents * account.Share);
        var days = new List<ForecastDay>();
        var last = target.AddDays(-1) > newest ? target.AddDays(-1) : newest;
        var taken = DateOnly.MinValue;
        for (var day = newest; day <= last; day = day.AddDays(1))
        {
            // The first day also takes what happened between the files of the accounts and the newest.
            balance += events.Where(item => item.Date > taken && (item.Date <= day || day == last)).Sum(item => item.Cents);
            balance -= usual.Sum(item => item.PerDay * DaysBetween(Max(item.DataUpTo, taken), day));
            taken = day;
            days.Add(new ForecastDay(day, Round(balance)));
        }

        return new SalaryForecast(ForecastStatus.Ready)
        {
            SalaryDate = target,
            SalaryPaymentId = next.Salary.LatestPaymentId,
            Days = days,
            AccountIds = live.Keys.Where(counted.Contains).Order().ToList(),
            LeftOutAccountIds = leftOut,
            PaymentsToCome = toCome,
            ToComeCents = Round(toComeCents),
            UsualPerDayCents = Round(usual.Sum(item => item.PerDay)),
        };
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
        if (mine.Count == 0)
        {
            return 0;
        }

        var start = Max(account.DataUpTo.AddDays(1 - UsualDays), mine.Min(payment => payment.Date));
        var spent = -mine
            .Where(payment => payment.Kind == FlowKind.Spending && payment.Date >= start && !fixedCosts.Contains(payment.Id))
            .Sum(payment => payment.AmountCents);
        return Math.Max(0, spent) / (double)(account.DataUpTo.DayNumber - start.DayNumber + 1);
    }

    private static DateOnly Later(DateOnly date, DateOnly dataUpTo) => Max(date, dataUpTo.AddDays(1));

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    private static int DaysBetween(DateOnly from, DateOnly to) => Math.Max(0, to.DayNumber - from.DayNumber);

    private static long Round(double cents) => (long)Math.Round(cents, MidpointRounding.AwayFromZero);
}
