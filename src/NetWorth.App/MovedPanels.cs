using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One platform in the panel on the Spending screen, with what went out and came back.</summary>
public sealed record MovedRow(
    string Platform,
    string MonthOut,
    string YearOut,
    string YearBack,
    string AllOut,
    string AllBack,
    bool IsTotal);

/// <summary>
/// The panel on the Spending screen and the line on the Overview for money sent to an investment
/// platform: it is not spending, and money that comes back is not income. Out and back are separate
/// numbers, never subtracted. A platform is named by the words of the keyword rule that categorized
/// the payment, else by its payee.
/// </summary>
internal static class MovedPanels
{
    /// <summary>The platform a payment in the category Moved goes under.</summary>
    public static string PlatformOf(Texts texts, CategorizedPayment payment) =>
        payment.Categorization.Why == CategoryWhy.RuleKeyword && payment.Categorization.MatchedRuleKey is { Length: > 0 } words
            ? words
            : payment.Fields.CounterpartyName is { } payee ? RuleKey.NameToMatch(payee) : texts.NoPayeeSaved;

    /// <summary>What went out in a month over the given payments, as a positive amount.</summary>
    public static long OutInMonth(IEnumerable<CategorizedPayment> moved, string month) =>
        moved.Where(payment => BalanceSeries.MonthOf(payment.Transaction.BookingDate) == month && payment.AmountCents < 0)
            .Sum(payment => -payment.AmountCents);

    /// <summary>Whether any of the given payments sits in the month.</summary>
    public static bool HasInMonth(IEnumerable<CategorizedPayment> moved, string month) =>
        moved.Any(payment => BalanceSeries.MonthOf(payment.Transaction.BookingDate) == month);

    /// <summary>
    /// The panel rows: per platform what went out in the last full month, and out and back over the
    /// twelve months up to it and over all payments, then the total. Empty without such a payment.
    /// </summary>
    public static IReadOnlyList<MovedRow> Rows(Texts texts, IReadOnlyList<CategorizedPayment> payments, string month, int yearMonths)
    {
        // A month the payments do not reach shows a dash, as in the rest of the screen.
        var reached = SpendingPanels.FlowsOf(payments).Known([month]).Count > 0;
        var moved = payments.Where(payment => payment.Categorization.Category == Category.Moved).ToList();
        if (moved.Count == 0)
        {
            return [];
        }

        var year = BalanceSeries.MonthsUpTo(month, yearMonths).ToHashSet(StringComparer.Ordinal);
        var rows = moved
            .GroupBy(payment => PlatformOf(texts, payment), StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => RowOf(group.Key, group.ToList(), false))
            .ToList();
        rows.Add(RowOf(texts.Total, moved, true));
        return rows;

        MovedRow RowOf(string name, List<CategorizedPayment> of, bool isTotal)
        {
            long Out(Func<CategorizedPayment, bool> when) => of.Where(when).Where(payment => payment.AmountCents < 0).Sum(payment => -payment.AmountCents);
            long Back(Func<CategorizedPayment, bool> when) => of.Where(when).Where(payment => payment.AmountCents > 0).Sum(payment => payment.AmountCents);
            bool InMonth(CategorizedPayment payment) => BalanceSeries.MonthOf(payment.Transaction.BookingDate) == month;
            bool InYear(CategorizedPayment payment) => year.Contains(BalanceSeries.MonthOf(payment.Transaction.BookingDate));
            return new MovedRow(
                name,
                reached ? AmountText.Euros(Out(InMonth)) : "-",
                AmountText.Euros(Out(InYear)),
                AmountText.Euros(Back(InYear)),
                AmountText.Euros(Out(_ => true)),
                AmountText.Euros(Back(_ => true)),
                isTotal);
        }
    }
}
