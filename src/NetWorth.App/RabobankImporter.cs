using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// Imports one Rabobank CSV file into the open database, all or nothing. The reader, the keys and
/// the balance check are pure functions in NetWorth.Lib; this class composes them with the session.
/// A row whose key is already there with other content stops the whole file, unless it was saved at
/// a stricter level and the wider level fills in what it saves again.
/// </summary>
internal sealed class RabobankImporter
{
    private readonly Func<string, string> _pathGuard;

    // A test can hand in a guard with its own STACK folders; the app uses the real one.
    public RabobankImporter(Func<string, string>? pathGuard = null) =>
        _pathGuard = pathGuard ?? (path => DataPath.OutsideStack(DataPath.OutsideGit(path)));

    /// <summary>Validates the path and reads the rows, for the preview before the import.</summary>
    public IReadOnlyList<RabobankRow> ReadRows(string path) => RabobankCsvReader.Read(_pathGuard(path));

    public FileImportReport ImportFile(VaultSession session, string path, IReadOnlyDictionary<AccountKey, NewAccountChoice> newAccounts)
    {
        var rows = ReadRows(path);
        var report = new FileImportReport { FileName = Path.GetFileName(path) };
        var touched = new List<(Account Account, AccountImportReport Report)>();
        // New rows at the level that hides the texts: their category is computed after the whole
        // file is in, so an own transfer sees every account the file brings.
        var savedCategoryRows = new List<(Transaction Transaction, RabobankRow Row)>();
        using var transaction = session.BeginTransaction();
        foreach (var group in rows.GroupBy(row => new AccountKey(row.Iban, row.Currency)))
        {
            var key = group.Key;
            var account = session.FindAccount(key.Iban, key.Currency);
            if (account is null)
            {
                var choice = newAccounts.TryGetValue(key, out var found) ? found : new NewAccountChoice(AccountOwner.Me, AccountLevel.Everything);
                account = new Account { Iban = key.Iban, Currency = key.Currency, Owner = choice.Owner, Level = choice.Level };
                session.AddAccount(account);
            }

            var accountReport = new AccountImportReport { Account = key };
            report.Accounts.Add(accountReport);
            touched.Add((account, accountReport));
            var keyed = ImportKey.Assign(group.ToList(), account.Level);
            if (account.Level == AccountLevel.BalancesOnly)
            {
                accountReport.NoPaymentsSaved = true;
                SaveMonthlyBalances(session, account.Id, keyed);
                // The account holds no payments, so the completeness check runs over this file's
                // own rows, which are in memory.
                accountReport.BalanceGaps = BalanceCheck.FindGaps(keyed.Select((item, index) => BalanceRowOf(item.Row, index)).ToList());
                continue;
            }

            foreach (var item in keyed)
            {
                var existing = session.FindTransaction(account.Id, item.DedupKey);
                if (existing is null)
                {
                    var added = ToTransaction(account.Id, item, account.Level);
                    session.AddTransaction(added);
                    if (account.Level == AccountLevel.AmountsAndCategories)
                    {
                        savedCategoryRows.Add((added, item.Row));
                    }

                    accountReport.Imported++;
                }
                else if (existing.ContentHash == item.ContentHash)
                {
                    accountReport.AlreadyThere++;
                }
                else if (account.Level == AccountLevel.Everything
                    && existing.ContentHash == ImportKey.ContentHashOf(item.Row, AccountLevel.AmountsAndCategories))
                {
                    // The row was saved at the stricter level Amounts and categories, and the wider
                    // level fills in what it saves again. The level that saves no payments leaves no
                    // stored row, so Amounts and categories is the only lower level this can come from.
                    var filled = ToTransaction(account.Id, item, account.Level);
                    filled.Id = existing.Id;
                    session.FillInDetails(filled);
                    accountReport.Imported++;
                }
                else
                {
                    // Same key, other content: the whole file stops and saves nothing. The dispose
                    // of the transaction rolls back what this file already did.
                    report.Stopped = true;
                    report.ConflictDate = item.Row.BookingDate;
                    report.Accounts.Clear();
                    return report;
                }
            }
        }

        SaveComputedCategories(session, savedCategoryRows);
        transaction.Commit();

        // The completeness check runs over everything the account holds now, not only this file.
        foreach (var (account, accountReport) in touched)
        {
            if (accountReport.NoPaymentsSaved)
            {
                continue;
            }

            accountReport.BalanceGaps = BalanceCheck.FindGaps(session.ListBalanceRows(account.Id));
        }

        return report;
    }

    private static BalanceRow BalanceRowOf(RabobankRow row, long id) =>
        new(row.BookingDate, row.AmountCents, row.BalanceAfterCents, BalanceRow.SequenceOf(row.Volgnr), id);

    // At the level that hides the texts, the category is computed now, from the full row, and saved
    // with the payment: on read the texts are gone, so no rule could find the row again. The
    // computation runs after the whole file is in, so an own transfer sees every account.
    private static void SaveComputedCategories(VaultSession session, List<(Transaction Transaction, RabobankRow Row)> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var accounts = session.ListAccounts();
        var ibanKeys = new HashSet<string>(accounts.Select(account => Ibans.KeyOf(account.Iban)), StringComparer.Ordinal);
        var rules = session.ListRules();
        foreach (var (transaction, row) in rows)
        {
            var fields = new PaymentFields(row.CounterpartyIban, row.CounterpartyName, row.CreditorId, row.Description);
            var category = Categorizer.Of(fields, ibanKeys, rules, null, null).Category;
            if (category is { } saved)
            {
                session.SetSavedCategory(transaction.Id, saved);
            }
        }
    }

    // One balance per month: the balance after the last row of that month that has one.
    private static void SaveMonthlyBalances(VaultSession session, long accountId, IReadOnlyList<KeyedRow> keyed)
    {
        var rows = keyed.Select((item, index) => BalanceRowOf(item.Row, index)).ToList();
        foreach (var row in MonthlyBalanceRows.LastWithBalancePerMonth(rows))
        {
            session.SetMonthlyBalance(new MonthlyBalance
            {
                AccountId = accountId,
                Month = BalanceSeries.MonthOf(row.Date),
                BalanceDate = row.Date,
                BalanceCents = row.BalanceAfterCents!.Value,
            });
        }
    }

    private static Transaction ToTransaction(long accountId, KeyedRow item, AccountLevel level)
    {
        var row = item.Row;
        var everything = level == AccountLevel.Everything;
        return new Transaction
        {
            AccountId = accountId,
            DedupKey = item.DedupKey,
            ContentHash = item.ContentHash,
            BookingDate = row.BookingDate,
            ValueDate = row.ValueDate,
            AmountCents = row.AmountCents,
            BalanceAfterCents = row.BalanceAfterCents,
            Volgnr = row.Volgnr,
            CounterpartyIban = everything ? row.CounterpartyIban : null,
            CounterpartyName = everything ? row.CounterpartyName : null,
            CreditorId = everything ? row.CreditorId : null,
            Description = everything ? row.Description : null,
        };
    }
}
