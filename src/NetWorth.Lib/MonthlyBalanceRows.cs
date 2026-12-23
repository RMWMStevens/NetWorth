using System.Globalization;

namespace NetWorth.Lib;

/// <summary>
/// The balance of a month, for an account whose level saves no payments: the balance after the
/// last row of that month that has one. A month whose last row has no balance keeps the balance of
/// an earlier row, so that month's balance is not lost.
/// </summary>
public static class MonthlyBalanceRows
{
    /// <summary>Per month, the last row with a balance, ordered by date, then sequence, then insertion.</summary>
    public static IReadOnlyList<BalanceRow> LastWithBalancePerMonth(IReadOnlyList<BalanceRow> rows) =>
        rows.Where(row => row.BalanceAfterCents is not null)
            .GroupBy(row => row.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture))
            .Select(month => month.OrderBy(row => row.Date).ThenBy(row => row.Sequence ?? long.MaxValue).ThenBy(row => row.Id).Last())
            .ToList();
}
