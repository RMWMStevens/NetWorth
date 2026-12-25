namespace NetWorth.Lib;

/// <summary>
/// Whose file it is, worked out from its content. An IBAN in the transfers that belongs to accounts
/// of exactly one person proves that person and goes before a name; a joint account proves nothing.
/// Without an IBAN, the most used name in the transfers proves a person when it is a name known for
/// exactly one person. Names compare without case, dots and spaces, never by likeness: partners can
/// share a last name.
/// </summary>
public static class OwnerProofs
{
    /// <summary>A name as it compares: without case, dots and spaces.</summary>
    public static string NameKey(string name) =>
        string.Concat(name.Where(c => c is not '.' && !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>The IBANs a text holds, as keys.</summary>
    public static IEnumerable<string> IbanKeysIn(string? text)
    {
        if (text is null)
        {
            yield break;
        }

        var start = -1;
        for (var index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && char.IsAsciiLetterOrDigit(text[index]))
            {
                if (start < 0)
                {
                    start = index;
                }

                continue;
            }

            if (start >= 0 && Ibans.LooksLikeIban(text[start..index]))
            {
                yield return Ibans.KeyOf(text[start..index]);
            }

            start = -1;
        }
    }

    /// <summary>
    /// The proof from the transfers of one Trade Republic file. <paramref name="ownerByIbanKey"/>
    /// holds the household IBANs without the joint ones; <paramref name="ownersByNameKey"/> the names
    /// known for a person, by <see cref="NameKey"/>.
    /// </summary>
    public static OwnerProof OfRows(
        IReadOnlyList<ImportRow> rows,
        IReadOnlyDictionary<string, AccountOwner> ownerByIbanKey,
        IReadOnlyDictionary<string, HashSet<AccountOwner>> ownersByNameKey)
    {
        var transfers = rows.Where(row => TradeRepublicCsvReader.IsTransfer(row.Description)).ToList();
        var ibanKeys = transfers
            .SelectMany(row => IbanKeysIn(row.Description)
                .Concat(row.CounterpartyIban is { } iban ? [Ibans.KeyOf(iban)] : []))
            .ToHashSet();
        var owners = ibanKeys.Where(ownerByIbanKey.ContainsKey).Select(key => ownerByIbanKey[key]).Distinct().ToList();
        var byName = OfPaymentsTo(transfers.Select(row => row.CounterpartyName), ownersByNameKey);
        if (owners.Count != 1)
        {
            return byName;
        }

        var provingIban = ibanKeys.First(key => ownerByIbanKey.TryGetValue(key, out var found) && found == owners[0]);
        return byName with { Owner = owners[0], Iban = provingIban };
    }

    /// <summary>
    /// The proof for a new Rabobank account, from the names on payments to its IBAN, stored already
    /// or in another file of the same pick.
    /// </summary>
    public static OwnerProof OfPaymentsTo(
        IEnumerable<string?> namesOnPayments,
        IReadOnlyDictionary<string, HashSet<AccountOwner>> ownersByNameKey)
    {
        var mostUsed = MostUsedName(namesOnPayments);
        AccountOwner? owner = null;
        if (mostUsed is not null
            && ownersByNameKey.TryGetValue(NameKey(mostUsed), out var known) && known.Count == 1)
        {
            owner = known.First();
        }

        return new OwnerProof(owner, null, mostUsed);
    }

    // The most used name, as written; ties keep the first one seen.
    private static string? MostUsedName(IEnumerable<string?> names) =>
        names.OfType<string>()
            .Where(name => name.Length > 0)
            .GroupBy(NameKey)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault()?.First();
}
