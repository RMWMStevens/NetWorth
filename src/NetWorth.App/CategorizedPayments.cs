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
        // Every account is read, also one the filters leave out: the classifier learns from all of
        // them, so a guess does not change with a filter.
        var all = accounts
            .SelectMany(account => session.ListTransactions(account.Id).Select(transaction =>
            {
                var fields = CategorizationInputs.FieldsOf(transaction);
                var categorization = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, transaction.SavedCategory);
                return (Account: account, Transaction: transaction, Fields: fields, Categorization: categorization);
            }))
            .ToList();
        var classifier = CategoryClassifier.Learn(all
            .Where(payment => payment.Categorization.Category is { } category && IsSpending(category))
            .Select(payment => (payment.Fields, payment.Categorization.Category!.Value)));

        foreach (var (account, transaction, fields, categorization, amount) in Counted(all, shareOf, firstMonth))
        {
            // Only money going out gets a guess, and only of a spending category, so a guess never
            // moves money between income, spending and own transfers.
            var guess = categorization.Category is null && transaction.AmountCents < 0 ? classifier.Guess(fields) : null;
            var settled = guess is null ? categorization : new Categorization(guess.Category, CategoryWhy.Suggested, guess.Sure);
            yield return new CategorizedPayment(account, transaction, fields, settled, amount);
        }
    }

    // Income and own transfer sit outside the category tree; the rest is spending.
    private static bool IsSpending(Category category) => Categories.GroupOf(category) is not null;

    private static IEnumerable<(Account, Transaction, PaymentFields, Categorization, long)> Counted(
        IEnumerable<(Account Account, Transaction Transaction, PaymentFields Fields, Categorization Categorization)> all,
        Func<Account, double> shareOf,
        string? firstMonth)
    {
        foreach (var (account, transaction, fields, categorization) in all)
        {
            var share = shareOf(account);
            if (share == 0 || (firstMonth is not null && string.CompareOrdinal(BalanceSeries.MonthOf(transaction.BookingDate), firstMonth) < 0))
            {
                continue;
            }

            var amount = (long)Math.Round(share * transaction.AmountCents, MidpointRounding.AwayFromZero);
            yield return (account, transaction, fields, categorization, amount);
        }
    }
}
