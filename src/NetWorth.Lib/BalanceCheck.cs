namespace NetWorth.Lib;

/// <summary>One stored payment, as the balance check reads it.</summary>
public sealed record BalanceRow(DateOnly Date, long AmountCents, long? BalanceAfterCents, long? Sequence, long Id);

/// <summary>
/// The proof that an import is complete: per account, the balance after a row plus the amount of
/// the next row must equal the next balance. The rows sort by date, then sequence number, then
/// insertion.
/// </summary>
public static class BalanceCheck
{
    /// <summary>The dates of the rows before which the balance does not add up.</summary>
    public static IReadOnlyList<DateOnly> FindGaps(IReadOnlyList<BalanceRow> rows)
    {
        var sorted = rows.OrderBy(row => row.Date).ThenBy(row => row.Sequence ?? long.MaxValue).ThenBy(row => row.Id).ToList();
        var gaps = new List<DateOnly>();
        for (var index = 1; index < sorted.Count; index++)
        {
            var previous = sorted[index - 1];
            var current = sorted[index];
            if (previous.BalanceAfterCents is null || current.BalanceAfterCents is null)
            {
                continue;
            }

            if (previous.BalanceAfterCents.Value + current.AmountCents != current.BalanceAfterCents.Value)
            {
                gaps.Add(current.Date);
            }
        }

        return gaps.Distinct().ToList();
    }
}
