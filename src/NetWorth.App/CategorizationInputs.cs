using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// What the categorizer needs besides the payment itself: the accounts, the household IBAN keys
/// and the learned rules, and the fields of the payment. The transaction rows, the preview count
/// and the category saved at the level that hides the texts all read them here, so the read stays
/// the same everywhere.
/// </summary>
internal static class CategorizationInputs
{
    public static (IReadOnlyList<Account> Accounts, HashSet<string> IbanKeys, IReadOnlyList<CategoryRule> Rules) Of(VaultSession session)
    {
        var accounts = session.ListAccounts();
        var ibanKeys = new HashSet<string>(accounts.SelectMany(IbanKeysOf), StringComparer.Ordinal);
        // Own accounts without a bank file, typed under Household.
        ibanKeys.UnionWith(session.ListOwnIbans().Select(own => own.Iban));
        return (accounts, ibanKeys, session.ListRules());
    }

    /// <summary>
    /// Whose each of the household's IBANs is, or null when that is not said. An account with a bank
    /// file says so itself and comes after the typed list, so it wins.
    /// </summary>
    public static Dictionary<string, AccountOwner?> OwnersByIban(VaultSession session)
    {
        var owners = session.ListOwnIbans().ToDictionary(own => own.Iban, own => own.Owner, StringComparer.Ordinal);
        foreach (var account in session.ListAccounts())
        {
            foreach (var key in IbanKeysOf(account))
            {
                owners[key] = account.Owner;
            }
        }

        return owners;
    }

    // A Trade Republic account is named without an IBAN; its typed IBAN is what a bank transfer shows.
    public static IEnumerable<string> IbanKeysOf(Account account) =>
        new[] { account.Iban, account.TransferIban }.OfType<string>().Select(Ibans.KeyOf);

    public static PaymentFields FieldsOf(Transaction transaction) =>
        new(transaction.CounterpartyIban, transaction.CounterpartyName, transaction.CreditorId, transaction.Description);

    public static PaymentFields FieldsOf(ImportRow row) =>
        new(row.CounterpartyIban, row.CounterpartyName, row.CreditorId, row.Description);
}
