using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The IBAN and currency that together name an account in a file.</summary>
public readonly record struct AccountKey(string Iban, string Currency);

/// <summary>The owner and level chosen for an account that is new to the database.</summary>
public readonly record struct NewAccountChoice(AccountOwner Owner, AccountLevel Level);

/// <summary>What one account gave in one file.</summary>
public sealed class AccountImportReport
{
    public required AccountKey Account { get; init; }

    public int Imported { get; set; }

    public int AlreadyThere { get; set; }

    public bool NoPaymentsSaved { get; set; }

    public IReadOnlyList<DateOnly> BalanceGaps { get; set; } = [];
}

/// <summary>What one file gave. A stopped file saved nothing at all.</summary>
public sealed class FileImportReport
{
    public required string FileName { get; init; }

    public bool Stopped { get; set; }

    public DateOnly? ConflictDate { get; set; }

    public List<AccountImportReport> Accounts { get; } = [];
}

/// <summary>
/// Imports one Rabobank CSV file into the open database, all or nothing. The reader, the keys and
/// the balance check are pure functions in NetWorth.Lib; this class composes them with the session.
/// A row whose key is already there with other content stops the whole file.
/// </summary>
internal sealed class RabobankImporter
{
    private readonly Func<string, string> _pathGuard;

    public RabobankImporter() : this(null)
    {
    }

    // A test can hand in a guard with its own STACK folders; the app uses the real one.
    internal RabobankImporter(Func<string, string>? pathGuard) =>
        _pathGuard = pathGuard ?? (path => DataPath.OutsideStack(DataPath.OutsideGit(path)));

    /// <summary>Validates the path and reads the rows, for the preview before the import.</summary>
    public IReadOnlyList<RabobankRow> ReadRows(string path) => RabobankCsvReader.Read(_pathGuard(path));

    public FileImportReport ImportFile(VaultSession session, string path, IReadOnlyDictionary<AccountKey, NewAccountChoice> newAccounts)
    {
        var rows = ReadRows(path);
        var report = new FileImportReport { FileName = Path.GetFileName(path) };
        var touched = new List<(Account Account, AccountImportReport Report)>();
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
                continue;
            }

            foreach (var item in keyed)
            {
                var existing = session.FindTransaction(account.Id, item.DedupKey);
                if (existing is null)
                {
                    session.AddTransaction(ToTransaction(account.Id, item, account.Level));
                    accountReport.Imported++;
                }
                else if (existing.ContentHash == item.ContentHash)
                {
                    accountReport.AlreadyThere++;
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

        transaction.Commit();

        // The completeness check runs over everything the account holds now, not only this file.
        foreach (var (account, accountReport) in touched)
        {
            if (accountReport.NoPaymentsSaved)
            {
                continue;
            }

            accountReport.BalanceGaps = BalanceCheck.FindGaps(session.ListTransactions(account.Id)
                .Select(row => new BalanceRow(row.BookingDate, row.AmountCents, row.BalanceAfterCents, SequenceOf(row.Volgnr), row.Id))
                .ToList());
        }

        return report;
    }

    private static long? SequenceOf(string? volgnr) => volgnr is not null && long.TryParse(volgnr, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    // One balance per month: the balance after the last row of that month.
    private static void SaveMonthlyBalances(VaultSession session, long accountId, IReadOnlyList<KeyedRow> keyed)
    {
        foreach (var month in keyed.GroupBy(item => item.Row.BookingDate.ToString("yyyy-MM", CultureInfo.InvariantCulture)))
        {
            var last = month.OrderBy(item => item.Row.BookingDate)
                .ThenBy(item => SequenceOf(item.Row.Volgnr) ?? long.MaxValue)
                .Last();
            if (last.Row.BalanceAfterCents is { } balance)
            {
                session.SetMonthlyBalance(new MonthlyBalance
                {
                    AccountId = accountId,
                    Month = month.Key,
                    BalanceDate = last.Row.BookingDate,
                    BalanceCents = balance,
                });
            }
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
