using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The payments every screen with categories reads, so a payment counts the same on each.</summary>
internal static class CategorizedPayments
{
    /// <summary>
    /// The payments of the accounts under the person and account filters, from
    /// <paramref name="firstMonth"/> (yyyy-MM) on, or all of them without it. With one person
    /// picked, a joint account counts for that person's share, rounded per payment.
    /// </summary>
    public static IEnumerable<CategorizedPayment> Of(VaultSession session, FiltersViewModel filters, string? firstMonth = null) =>
        Of(session, filters.ShareOf, firstMonth);

    /// <summary>The same, for the part of each account that <paramref name="shareOf"/> gives; 0 leaves it out.</summary>
    public static IEnumerable<CategorizedPayment> Of(VaultSession session, Func<Account, double> shareOf, string? firstMonth = null)
    {
        var (accounts, ibanKeys, rules) = CategorizationInputs.Of(session);
        foreach (var account in accounts)
        {
            var share = shareOf(account);
            if (share == 0)
            {
                continue;
            }

            foreach (var transaction in session.ListTransactions(account.Id))
            {
                if (firstMonth is not null && string.CompareOrdinal(BalanceSeries.MonthOf(transaction.BookingDate), firstMonth) < 0)
                {
                    continue;
                }

                var fields = CategorizationInputs.FieldsOf(transaction);
                var categorization = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, transaction.SavedCategory);
                var amount = (long)Math.Round(share * transaction.AmountCents, MidpointRounding.AwayFromZero);
                yield return new CategorizedPayment(account, transaction, fields, categorization, amount);
            }
        }
    }
}
