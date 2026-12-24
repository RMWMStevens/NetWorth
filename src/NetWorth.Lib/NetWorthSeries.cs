namespace NetWorth.Lib;

/// <summary>The net worth per month: the total of the accounts' balances, each with its share.</summary>
public static class NetWorthSeries
{
    /// <summary>
    /// Per month from firstMonth to lastMonth, the sum of the accounts' balances with their shares.
    /// Each series is already carried forward, one row per month from its first month on, so a
    /// pointer per account walks the months in order; a month without a row is not filled in. A
    /// month is in the list when at least one account has a balance by then. A half share of an odd
    /// number of cents rounds away from zero, so the total stays in whole cents.
    /// </summary>
    public static IReadOnlyList<MonthBalance> TotalPerMonth(IReadOnlyList<AccountSeries> accounts, string firstMonth, string lastMonth)
    {
        var pointers = new int[accounts.Count];
        var totals = new List<MonthBalance>();
        for (var month = firstMonth; string.CompareOrdinal(month, lastMonth) <= 0; month = BalanceSeries.NextMonth(month))
        {
            double sum = 0;
            var any = false;
            for (var account = 0; account < accounts.Count; account++)
            {
                var (balances, share) = accounts[account];
                while (pointers[account] < balances.Count && string.CompareOrdinal(balances[pointers[account]].Month, month) < 0)
                {
                    pointers[account]++;
                }

                if (pointers[account] < balances.Count && balances[pointers[account]].Month == month)
                {
                    sum += share * balances[pointers[account]].BalanceCents;
                    any = true;
                }
            }

            if (any)
            {
                totals.Add(new MonthBalance(month, (long)Math.Round(sum, MidpointRounding.AwayFromZero)));
            }
        }

        return totals;
    }
}
