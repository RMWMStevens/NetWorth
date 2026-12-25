using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// What the import screen knows about whose a picked file is: the household IBANs and their owner,
/// and the names known for a person, both read from what is stored already.
/// </summary>
internal static class ImportOwners
{
    /// <summary>
    /// The household IBANs and whose they are, as keys. A joint account proves nothing, so it stays
    /// out, and so does an own IBAN whose owner is not said.
    /// </summary>
    public static Dictionary<string, AccountOwner> OwnerByIbanKey(VaultSession session)
    {
        var map = new Dictionary<string, AccountOwner>();
        foreach (var account in session.ListAccounts())
        {
            if (account.Owner == AccountOwner.Both)
            {
                continue;
            }

            foreach (var key in CategorizationInputs.IbanKeysOf(account))
            {
                map.TryAdd(key, account.Owner);
            }
        }

        foreach (var own in session.ListOwnIbans())
        {
            if (own.Owner is { } owner && owner != AccountOwner.Both)
            {
                map.TryAdd(Ibans.KeyOf(own.Iban), owner);
            }
        }

        return map;
    }

    /// <summary>
    /// The names known for a person, by <see cref="OwnerProofs.NameKey"/>: the counterparty name in
    /// the transfers of that person's Trade Republic account, and on payments to that person's
    /// accounts. Nothing new is stored for it.
    /// </summary>
    public static Dictionary<string, HashSet<AccountOwner>> OwnersByNameKey(VaultSession session)
    {
        var accounts = session.ListAccounts();
        var map = new Dictionary<string, HashSet<AccountOwner>>();
        void Add(string? name, AccountOwner owner)
        {
            if (name is not { Length: > 0 } || owner == AccountOwner.Both)
            {
                return;
            }

            var key = OwnerProofs.NameKey(name);
            if (!map.TryGetValue(key, out var owners))
            {
                map[key] = owners = [];
            }

            owners.Add(owner);
        }

        foreach (var account in accounts.Where(account => account.Bank == Bank.TradeRepublic && account.Owner != AccountOwner.Both))
        {
            foreach (var transaction in session.ListTransactions(account.Id))
            {
                Add(transaction.CounterpartyName, account.Owner);
            }
        }

        // A payment to a person's account names that person as its counterparty.
        var ownerByKey = OwnerByIbanKey(session);
        foreach (var account in accounts)
        {
            foreach (var transaction in session.ListTransactions(account.Id))
            {
                if (transaction.CounterpartyIban is { } iban
                    && ownerByKey.TryGetValue(Ibans.KeyOf(iban), out var owner))
                {
                    Add(transaction.CounterpartyName, owner);
                }
            }
        }

        return map;
    }
}
