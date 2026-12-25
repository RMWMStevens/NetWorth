using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>What the Spending screen and the overview both show about spending.</summary>
internal static class SpendingPanels
{
    // A difference under this counts as usual.
    private const long UsualWithinCents = 1000;

    // The average is taken over at most this many months before the shown one.
    private const int AverageMonths = 12;

    // A month is worth a look when a category is this much above its average, in money and in share.
    private const long SpikeCents = 5000;
    private const double SpikeShare = 0.25;

    /// <summary>
    /// The totals of the euro accounts under the filters, with the payments they came from and the
    /// number of accounts that save only a balance, so their payments are missing. Another currency
    /// would add apples and pears.
    /// </summary>
    public static (MonthlyFlows Flows, IReadOnlyList<CategorizedPayment> Payments, int BalancesOnly) Read(VaultSession session, FiltersViewModel filters)
    {
        var payments = CategorizedPayments.Of(session, filters).Where(payment => payment.Account.Currency == "EUR").ToList();
        var balancesOnly = session.ListAccounts().Count(account =>
            account.Level == AccountLevel.BalancesOnly && account.Currency == "EUR" && filters.ShareOf(account) > 0);
        return (FlowsOf(payments), payments, balancesOnly);
    }

    /// <summary>The payments as totals per month, so income and spending count the same on each screen.</summary>
    public static MonthlyFlows FlowsOf(IEnumerable<CategorizedPayment> payments) =>
        new(payments.Select(payment => new Flow(payment.Transaction.BookingDate, payment.Categorization.Category, payment.AmountCents)));

    /// <summary>The last month that is over: the month the spending is shown of.</summary>
    public static string LastFullMonth(TimeProvider clock) =>
        BalanceSeries.MonthsBefore(BalanceSeries.MonthOf(DateOnly.FromDateTime(clock.GetLocalNow().DateTime)), 1);

    public static string MonthName(string month) =>
        BalanceSeries.DateOf(month).ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>The month alone, without the year, as the heading of a month column; the title above the list has the year.</summary>
    public static string MonthHeading(string month) =>
        BalanceSeries.DateOf(month).ToString("MMMM", CultureInfo.CurrentCulture);

    public static string NameOf(Texts texts, Category? category) =>
        category is { } named ? CategoryNames.Of(texts, named) : texts.NoCategory;

    public static string? BalancesOnlyNote(Texts texts, int accounts) =>
        accounts > 0 ? string.Format(texts.BalancesOnlyNote, accounts) : null;

    /// <summary>
    /// How far the payments go, when they stop before the end of the shown month: its numbers may
    /// then be short. Null when they reach the end.
    /// </summary>
    public static string? PaymentsUpToNote(Texts texts, MonthlyFlows flows, string month, TimeProvider clock) =>
        flows.LastDate is { } last && last < BalanceSeries.DateOf(month).AddMonths(1).AddDays(-1)
            ? string.Format(texts.PaymentsUpTo, DisplayText.Date(last, DateOnly.FromDateTime(clock.GetLocalNow().DateTime)))
            : null;

    /// <summary>The average a month's spending in a category is held against: that of the months before it.</summary>
    public static long? Average(MonthlyFlows flows, string month, Category? category) =>
        flows.Average(BalanceSeries.MonthsUpTo(BalanceSeries.MonthsBefore(month, 1), AverageMonths), category);

    /// <summary>
    /// The categories that are far above their average in a month, the furthest first, with how
    /// much more it is. Spending without a category is not one.
    /// </summary>
    public static IReadOnlyList<(Category Category, long MoreCents)> Spikes(MonthlyFlows flows, string month) =>
        flows.Known([month]).Count == 0
            ? []
            : Categories.All
                .Select(category => (Category: category, Now: flows.Spending(month, category), Average: Average(flows, month, category)))
                .Where(value => value.Average is { } average
                    && value.Now - average >= SpikeCents
                    && value.Now - average >= average * SpikeShare)
                .Select(value => (value.Category, MoreCents: value.Now - value.Average!.Value))
                .OrderByDescending(value => value.MoreCents)
                .ToList();

    /// <summary>
    /// The spending categories the filter shows, the largest of the month first. The row for
    /// spending without a category is there only when it holds something. A month the payments do
    /// not reach has no amounts.
    /// </summary>
    public static IReadOnlyList<CategorySpendingRow> Rows(MonthlyFlows flows, string month, CategoryFilter filter, Texts texts)
    {
        var year = BalanceSeries.MonthsUpTo(month, AverageMonths);
        var known = flows.Known([month]).Count > 0;
        var values = Enum.GetValues<CategoryGroup>()
            .SelectMany(Categories.Of)
            .Select(category => (Category?)category)
            .Append(null)
            .Where(filter.Matches)
            .Where(category => category is not null || year.Any(shown => flows.Spending(shown, null) != 0))
            .Select(category => (Category: category, Now: flows.Spending(month, category), Average: Average(flows, month, category)))
            .OrderByDescending(value => value.Now)
            .ThenByDescending(value => value.Average ?? 0)
            .ToList();
        var top = (double)Math.Max(1, values.Count == 0 ? 0 : values.Max(value => Math.Max(value.Now, value.Average ?? 0)));

        return values.Select(value =>
        {
            var difference = known ? value.Now - value.Average : null;
            var isMore = difference >= UsualWithinCents;
            var isLess = difference <= -UsualWithinCents;
            var text = difference is not { } cents ? "-"
                : isMore ? string.Format(texts.MoreThanUsual, AmountText.Euros(cents))
                : isLess ? string.Format(texts.LessThanUsual, AmountText.Euros(-cents))
                : texts.AsUsual;
            return new CategorySpendingRow(
                value.Category,
                NameOf(texts, value.Category),
                Math.Max(0, value.Now) / top,
                value.Average is { } average ? Math.Max(0, average) / top : null,
                known ? AmountText.Euros(value.Now) : "-",
                text,
                isMore,
                isLess);
        }).ToList();
    }

    /// <summary>The total of the categories the filter shows, in one month.</summary>
    public static long Total(MonthlyFlows flows, string month, CategoryFilter filter) =>
        Categories.All.Select(category => (Category?)category).Append(null)
            .Where(filter.Matches)
            .Sum(category => flows.Spending(month, category));

    /// <summary>The total as text; a dash for a month the payments do not reach.</summary>
    public static string TotalText(MonthlyFlows flows, string month, CategoryFilter filter) =>
        flows.Known([month]).Count > 0 ? AmountText.Euros(Total(flows, month, filter)) : "-";
}
