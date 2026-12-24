namespace NetWorth.Lib;

/// <summary>The net worth per month: the total of the accounts' balances, each with its share.</summary>
public static class NetWorthSeries
{
    /// <summary>
    /// Per month from firstMonth to lastMonth, the sum of the accounts' carried balances with their
    /// shares. A month is in the list when at least one account has a balance by then. A half share
    /// of an odd number of cents rounds half up, so the total stays in whole cents.
    /// </summary>
    public static IReadOnlyList<MonthBalance> TotalPerMonth(IReadOnlyList<AccountSeries> accounts, string firstMonth, string lastMonth)
    {
        // Each carried series holds one row per month from its first month on, so a pointer per
        // account walks the months in order.
        var carried = accounts
            .Select(account => (account.Share, Series: BalanceSeries.CarryForward(account.Balances, firstMonth, lastMonth)))
            .ToList();
        var pointers = new int[carried.Count];
        var totals = new List<MonthBalance>();
        for (var month = firstMonth; string.CompareOrdinal(month, lastMonth) <= 0; month = BalanceSeries.NextMonth(month))
        {
            double sum = 0;
            var any = false;
            for (var account = 0; account < carried.Count; account++)
            {
                var (share, series) = carried[account];
                while (pointers[account] < series.Count && string.CompareOrdinal(series[pointers[account]].Month, month) < 0)
                {
                    pointers[account]++;
                }

                if (pointers[account] < series.Count && series[pointers[account]].Month == month)
                {
                    sum += share * series[pointers[account]].BalanceCents;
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
