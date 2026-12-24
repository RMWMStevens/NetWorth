using System.Globalization;

namespace NetWorth.Lib;

/// <summary>
/// The balance of an account per month, carried forward: a month without a row of its own keeps the
/// balance of the latest month before it, so a chart line does not break when a month has no payments.
/// Months before the first known balance stay out of the series: the account was not there yet.
/// </summary>
public static class BalanceSeries
{
    /// <summary>The month of a date, as yyyy-MM.</summary>
    public static string MonthOf(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>The month a number of months before the given one.</summary>
    public static string MonthsBefore(string month, int count)
    {
        var date = DateOf(month).AddMonths(-count);
        return MonthOf(date);
    }

    /// <summary>The given number of months that end with the given one, oldest first.</summary>
    public static IReadOnlyList<string> MonthsUpTo(string lastMonth, int count) =>
        Enumerable.Range(0, count).Select(index => MonthsBefore(lastMonth, count - 1 - index)).ToList();

    /// <summary>The month after the given one.</summary>
    public static string NextMonth(string month) => MonthsBefore(month, -1);

    /// <summary>The first day of a month (yyyy-MM).</summary>
    public static DateOnly DateOf(string month) =>
        DateOnly.ParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Per month from firstMonth to lastMonth, the balance of the latest month with one up to that
    /// month. The input holds at most one balance per month, ordered by month; months before the
    /// first balance are left out.
    /// </summary>
    public static IReadOnlyList<MonthBalance> CarryForward(IReadOnlyList<MonthBalance> balances, string firstMonth, string lastMonth)
    {
        var series = new List<MonthBalance>();
        var index = 0;
        long? carried = null;
        for (var month = firstMonth; string.CompareOrdinal(month, lastMonth) <= 0; month = NextMonth(month))
        {
            while (index < balances.Count && string.CompareOrdinal(balances[index].Month, month) <= 0)
            {
                carried = balances[index].BalanceCents;
                index++;
            }

            if (carried is { } cents)
            {
                series.Add(new MonthBalance(month, cents));
            }
        }

        return series;
    }
}
