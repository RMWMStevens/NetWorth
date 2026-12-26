using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The month balances of an account, the same for every screen that shows a balance.</summary>
internal static class AccountBalances
{
    /// <summary>
    /// From both sources: the payments of the account and its saved monthly balances. Per month the
    /// row with the later date wins, so a re-import at a wider level cannot move a balance back.
    /// Also how far its data goes: the newest row or the coverage of the imported files.
    /// </summary>
    public static (List<MonthBalance> Balances, DateOnly? DataUpTo) Of(VaultSession session, Account account)
    {
        var rows = session.ListBalanceRows(account);
        var monthly = session.ListMonthlyBalances(account.Id);
        var byMonth = new Dictionary<string, (DateOnly Date, long Cents)>();
        foreach (var row in MonthlyBalanceRows.LastWithBalancePerMonth(rows))
        {
            byMonth[BalanceSeries.MonthOf(row.Date)] = (row.Date, row.BalanceAfterCents!.Value);
        }

        foreach (var balance in monthly)
        {
            if (!byMonth.TryGetValue(balance.Month, out var existing) || balance.BalanceDate > existing.Date)
            {
                byMonth[balance.Month] = (balance.BalanceDate, balance.BalanceCents);
            }
        }

        var balances = byMonth.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new MonthBalance(pair.Key, pair.Value.Cents))
            .ToList();
        var dataUpTo = rows.Select(row => (DateOnly?)row.Date)
            .Concat(monthly.Select(balance => (DateOnly?)balance.BalanceDate))
            .Concat([account.FileDataUpTo])
            .Max();
        return (balances, dataUpTo);
    }
}
