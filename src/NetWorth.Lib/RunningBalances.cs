namespace NetWorth.Lib;

/// <summary>
/// The balance after each row for a bank that gives none: the sum of all rows up to it, by date
/// and then by id. Right only when the rows start at the opening of the account.
/// </summary>
public static class RunningBalances
{
    public static IReadOnlyList<BalanceRow> Of(IEnumerable<BalanceRow> rows)
    {
        var balance = 0L;
        return rows.OrderBy(row => row.Date).ThenBy(row => row.Id)
            .Select(row => row with { BalanceAfterCents = balance += row.AmountCents })
            .ToList();
    }
}
