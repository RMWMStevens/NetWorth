namespace NetWorth.Lib;

/// <summary>
/// Links the two sides of an own transfer: opposite amounts of the same size, each pointing at the
/// other side's account. A row sits in at most one pair, with the nearest date, so a repeated
/// monthly transfer pairs with its own month.
/// </summary>
public static class OwnTransferLinks
{
    /// <summary>The pairs of row Ids. <paramref name="accountIbanKeys"/> maps an account Id to the <see cref="Ibans.KeyOf"/> of its IBAN.</summary>
    public static IReadOnlyList<(long First, long Second)> Pair(IReadOnlyList<OwnTransferRow> rows, IReadOnlyDictionary<long, string> accountIbanKeys)
    {
        var candidates = rows.Where(row => row.CounterpartyIban is not null).ToList();
        var used = new HashSet<long>();
        var pairs = new List<(long, long)>();
        foreach (var row in candidates.OrderBy(row => row.BookingDate).ThenBy(row => row.Id))
        {
            if (used.Contains(row.Id) || !accountIbanKeys.TryGetValue(row.AccountId, out var ownAccountKey))
            {
                continue;
            }

            var pointedAt = Ibans.KeyOf(row.CounterpartyIban!);
            var other = candidates
                .Where(candidate => !used.Contains(candidate.Id)
                    && candidate.Id != row.Id
                    && candidate.AmountCents == -row.AmountCents
                    && accountIbanKeys.TryGetValue(candidate.AccountId, out var candidateAccountKey) && candidateAccountKey == pointedAt
                    && Ibans.KeyOf(candidate.CounterpartyIban!) == ownAccountKey)
                .OrderBy(candidate => Math.Abs(candidate.BookingDate.DayNumber - row.BookingDate.DayNumber))
                .ThenBy(candidate => candidate.Id)
                .FirstOrDefault();
            if (other is null)
            {
                continue;
            }

            used.Add(row.Id);
            used.Add(other.Id);
            pairs.Add((row.Id, other.Id));
        }

        return pairs;
    }
}
