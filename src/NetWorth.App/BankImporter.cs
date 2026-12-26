using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// Imports one bank CSV file (Rabobank or Trade Republic) into the open database, all or nothing.
/// The readers, the keys and the balance check are pure functions in NetWorth.Lib; this class
/// composes them with the session. A row whose key is already there with other content stops the
/// whole file, unless it was saved at a stricter level and the wider level fills in what it saves
/// again.
/// </summary>
internal sealed class BankImporter
{
    private readonly Func<string, string> _pathGuard;

    // A test can hand in a guard with its own STACK folders; the app uses the real one.
    public BankImporter(Func<string, string>? pathGuard = null) =>
        _pathGuard = pathGuard ?? (path => DataPath.OutsideStack(DataPath.OutsideGit(path)));

    /// <summary>Validates the path and reads the file, for the preview before the import.</summary>
    public BankFile Read(string path) => BankCsv.Read(_pathGuard(path));

    /// <summary>
    /// The Trade Republic account that already holds one of these rows. Its file names no account,
    /// so the transaction ids are what tie a file to one.
    /// </summary>
    public static Account? HolderOf(VaultSession session, IReadOnlyList<ImportRow> rows, string currency)
    {
        var keys = rows.Select(row => row.TransactionId)
            .OfType<string>()
            .Select(ImportKey.OfTransactionId)
            .ToList();
        return session.ListAccounts().FirstOrDefault(account =>
            account.Bank == Bank.TradeRepublic && account.Currency == currency
            && keys.Any(key => session.FindTransaction(account.Id, key) is not null));
    }

    /// <summary>
    /// The owner's own Trade Republic account in one currency, when he has one. The preview reads
    /// the same account, so the two cannot drift apart.
    /// </summary>
    internal static Account? FindOwnAccount(VaultSession session, string currency, AccountOwner owner) =>
        session.ListAccounts().FirstOrDefault(account =>
            account.Bank == Bank.TradeRepublic && account.Currency == currency && account.Owner == owner);

    /// <summary>
    /// <paramref name="newAccounts"/> holds the choice per new Rabobank account.
    /// <paramref name="tradeRepublic"/> says whose Trade Republic account a file is, when no row of
    /// it is there yet, and the level when that person has none.
    /// </summary>
    public FileImportReport ImportFile(
        VaultSession session,
        string path,
        IReadOnlyDictionary<AccountKey, NewAccountChoice> newAccounts,
        NewAccountChoice? tradeRepublic = null)
    {
        var (bank, rows) = Read(path);
        var report = new FileImportReport { FileName = Path.GetFileName(path) };
        var touched = new List<(Account Account, AccountImportReport Report)>();
        // Rows at the level that hides the texts, new or already there: their category is computed
        // after the whole file is in, so an own transfer sees every account the file brings.
        var savedCategoryRows = new List<(Transaction Transaction, ImportRow Row)>();
        using var transaction = session.BeginTransaction();
        foreach (var group in rows.GroupBy(row => new AccountKey(row.Iban, row.Currency)))
        {
            var key = group.Key;
            var groupRows = group.ToList();
            var account = bank == Bank.TradeRepublic
                ? TradeRepublicAccount(session, groupRows, key.Currency, tradeRepublic ?? Default)
                : session.FindAccount(key.Iban, key.Currency)
                    ?? Add(session, key.Iban, key.Currency, bank, newAccounts.TryGetValue(key, out var found) ? found : Default);

            var accountReport = new AccountImportReport
            {
                Account = new AccountKey(account.Iban, account.Currency),
                Name = account.DisplayName(),
                Owner = account.Owner,
                SumsAllRows = bank == Bank.TradeRepublic,
                AsksTransferIban = bank == Bank.TradeRepublic && account.TransferIban is null,
            };
            report.Accounts.Add(accountReport);
            touched.Add((account, accountReport));
            var keyed = ImportKey.Assign(groupRows, account.Level);
            if (account.Level == AccountLevel.BalancesOnly)
            {
                accountReport.NoPaymentsSaved = true;
                // The account holds no payments, so the balances and the completeness check come
                // from this file's own rows, which are in memory.
                var balances = keyed.Select((item, index) => BalanceRowOf(item.Row, index)).ToList();
                var complete = bank == Bank.TradeRepublic ? RunningBalances.Of(balances) : balances;
                SaveMonthlyBalances(session, account.Id, complete);
                accountReport.BalanceGaps = BalanceCheck.FindGaps(complete);
                continue;
            }

            foreach (var item in keyed)
            {
                var existing = session.FindTransaction(account.Id, item.DedupKey);
                var match = Match(existing?.ContentHash, item, account.Level);
                if (match == RowMatch.New)
                {
                    var added = ToTransaction(account.Id, item, account.Level);
                    session.AddTransaction(added);
                    ComputeCategoryLater(savedCategoryRows, account, added, item.Row);
                    accountReport.Imported++;
                }
                else if (match == RowMatch.Known)
                {
                    // The file holds the texts the stored row lacks, so its category can change now,
                    // for example after an IBAN was typed under Household.
                    ComputeCategoryLater(savedCategoryRows, account, existing!, item.Row);
                    accountReport.AlreadyThere++;
                }
                else if (match == RowMatch.FillIn)
                {
                    // The row was saved at the stricter level Amounts and categories, and the wider
                    // level fills in what it saves again. The level that saves no payments leaves no
                    // stored row, so Amounts and categories is the only lower level this can come from.
                    var filled = ToTransaction(account.Id, item, account.Level);
                    filled.Id = existing!.Id;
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

        // How far this file's data goes, for every account it touches: the newest booking date in
        // the file. An account with few payments counts as up to date after a complete import, not
        // only up to its own newest row.
        if (rows.Count > 0)
        {
            var fileUpTo = rows.Max(row => row.BookingDate);
            foreach (var (account, _) in touched)
            {
                session.SetFileDataUpTo(account.Id, fileUpTo);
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

            accountReport.BalanceGaps = BalanceCheck.FindGaps(session.ListBalanceRows(account));
        }

        return report;
    }

    private static NewAccountChoice Default => new(AccountOwner.Me, AccountLevel.Everything);

    /// <summary>What the import does with one row, read against the stored content hash.</summary>
    internal enum RowMatch
    {
        New,
        Known,
        FillIn,
        Conflict,
    }

    /// <summary>
    /// What the import does with one row: new, already there with the same content, filled in from
    /// the stricter level, or a conflict that stops the file. The preview reads the same choice, so
    /// the two cannot drift apart.
    /// </summary>
    internal static RowMatch Match(string? storedHash, KeyedRow item, AccountLevel level)
    {
        if (storedHash is null)
        {
            return RowMatch.New;
        }

        if (storedHash == item.ContentHash)
        {
            return RowMatch.Known;
        }

        if (level == AccountLevel.Everything
            && storedHash == ImportKey.ContentHashOf(item.Row, AccountLevel.AmountsAndCategories))
        {
            return RowMatch.FillIn;
        }

        return RowMatch.Conflict;
    }

    // The account that holds the file's rows, else the one of the picked person, else a new one.
    private static Account TradeRepublicAccount(VaultSession session, IReadOnlyList<ImportRow> rows, string currency, NewAccountChoice choice)
    {
        if (HolderOf(session, rows, currency) is { } holder)
        {
            return holder;
        }

        if (FindOwnAccount(session, currency, choice.Owner) is { } own)
        {
            return own;
        }

        var name = TradeRepublicCsvReader.AccountName;
        for (var number = 2; session.FindAccount(name, currency) is not null; number++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{TradeRepublicCsvReader.AccountName} {number}");
        }

        return Add(session, name, currency, Bank.TradeRepublic, choice);
    }

    private static Account Add(VaultSession session, string iban, string currency, Bank bank, NewAccountChoice choice)
    {
        var account = new Account { Iban = iban, Currency = currency, Owner = choice.Owner, Level = choice.Level, Bank = bank, Name = choice.Name };
        session.AddAccount(account);
        return account;
    }

    internal static BalanceRow BalanceRowOf(ImportRow row, long id) =>
        new(row.BookingDate, row.AmountCents, row.BalanceAfterCents, BalanceRow.SequenceOf(row.Volgnr), id);

    /// <summary>
    /// Whether a re-import of this row recomputes its saved category: at the level that hides the
    /// texts, unless the row's type settles it. The preview reads the same gate, so the two cannot
    /// drift apart.
    /// </summary>
    internal static bool RecomputesSavedCategory(AccountLevel level, ImportRow row) =>
        level == AccountLevel.AmountsAndCategories && row.FixedCategory is null;

    private static void ComputeCategoryLater(List<(Transaction Transaction, ImportRow Row)> rows, Account account, Transaction transaction, ImportRow row)
    {
        if (RecomputesSavedCategory(account.Level, row))
        {
            rows.Add((transaction, row));
        }
    }

    // At the level that hides the texts, the category is computed now, from the full row, and saved
    // with the payment: on read the texts are gone, so no rule could find the row again. The
    // computation runs after the whole file is in, so an own transfer sees every account. A row
    // nothing is computed for keeps what it has saved.
    private static void SaveComputedCategories(VaultSession session, List<(Transaction Transaction, ImportRow Row)> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var (_, ibanKeys, rules) = CategorizationInputs.Of(session);
        foreach (var (transaction, row) in rows)
        {
            var fields = CategorizationInputs.FieldsOf(row);
            var category = Categorizer.Of(fields, ibanKeys, rules, null, null).Category;
            if (category is { } saved)
            {
                session.SetSavedCategory(transaction.Id, saved);
            }
        }
    }

    // One balance per month: the balance after the last row of that month that has one.
    private static void SaveMonthlyBalances(VaultSession session, long accountId, IReadOnlyList<BalanceRow> rows)
    {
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
            SavedCategory = row.FixedCategory,
        };
    }
}
