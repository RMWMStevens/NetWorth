using System.Data.Common;
using System.Globalization;
using Microsoft.Data.Sqlite;
using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// An open database: the connection <see cref="Vault"/> opened and keyed, and the queries the app
/// runs on it. All SQL stays in NetWorth.DAL and every value goes in as a parameter, so a quote in
/// a value needs no escaping. Dates go as text (yyyy-MM-dd) and amounts as whole cents.
/// </summary>
public sealed class VaultSession : IDisposable
{
    // Keys in MetaValues.
    private const string SuggestionsAnsweredKey = "SuggestionsAnswered";
    private const string SuggestionsRightKey = "SuggestionsRight";

    private readonly SqliteConnection _connection;

    internal VaultSession(SqliteConnection connection) => _connection = connection;

    /// <summary>The connection, for the vault's own commands (the backup copy, the integrity check).</summary>
    internal SqliteConnection Connection => _connection;

    /// <summary>
    /// Starts one atomic unit of work. A command of this connection already runs in the open
    /// transaction, and disposing the transaction without <see cref="DbTransaction.Commit"/> rolls
    /// the work back.
    /// </summary>
    public DbTransaction BeginTransaction() => _connection.BeginTransaction();

    /// <summary>Adds one small fact about the database. The tests also use the table as canary rows.</summary>
    public void AddMetaValue(MetaValue value)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO MetaValues (Key, Value) VALUES ($key, $value)";
        command.Parameters.AddWithValue("$key", value.Key);
        command.Parameters.AddWithValue("$value", value.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Finds one small fact by its key, or null when it is not there.</summary>
    public MetaValue? FindMetaValue(string key)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Key, Value FROM MetaValues WHERE Key = $key";
        command.Parameters.AddWithValue("$key", key);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new MetaValue { Key = reader.GetString(0), Value = reader.GetString(1) } : null;
    }

    /// <summary>Saves one setting under its key; null or blank removes it.</summary>
    public void SetMetaValue(string key, string? value)
    {
        using var command = _connection.CreateCommand();
        if (string.IsNullOrWhiteSpace(value))
        {
            command.CommandText = "DELETE FROM MetaValues WHERE Key = $key";
        }
        else
        {
            command.CommandText = "INSERT INTO MetaValues (Key, Value) VALUES ($key, $value) ON CONFLICT (Key) DO UPDATE SET Value = $value";
        }

        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value ?? "");
        command.ExecuteNonQuery();
    }

    /// <summary>How many suggested categories were answered, and how many of those were right.</summary>
    public (int Right, int Answered) SuggestionScore() => (ReadCount(SuggestionsRightKey), ReadCount(SuggestionsAnsweredKey));

    /// <summary>Counts one answered suggestion.</summary>
    public void CountSuggestionAnswer(bool right)
    {
        AddToCount(SuggestionsAnsweredKey, 1);
        AddToCount(SuggestionsRightKey, right ? 1 : 0);
    }

    private int ReadCount(string key) =>
        FindMetaValue(key) is { } found ? int.Parse(found.Value, CultureInfo.InvariantCulture) : 0;

    private void AddToCount(string key, int count)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO MetaValues (Key, Value) VALUES ($key, $count) ON CONFLICT (Key) DO UPDATE SET Value = CAST(Value AS INTEGER) + $count";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$count", count);
        command.ExecuteNonQuery();
    }

    /// <summary>Finds an account by its IBAN and currency, or null when it is not there yet.</summary>
    public Account? FindAccount(string iban, string currency)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT {AccountColumns} FROM Accounts WHERE Iban = $iban AND Currency = $currency";
        command.Parameters.AddWithValue("$iban", iban);
        command.Parameters.AddWithValue("$currency", currency);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadAccount(reader) : null;
    }

    /// <summary>Adds an account and sets its <see cref="Account.Id"/>.</summary>
    public void AddAccount(Account account)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO Accounts (Iban, Currency, Owner, Level, Bank, Name, Kind) VALUES ($iban, $currency, $owner, $level, $bank, $name, $kind)";
        command.Parameters.AddWithValue("$iban", account.Iban);
        command.Parameters.AddWithValue("$currency", account.Currency);
        command.Parameters.AddWithValue("$owner", (long)account.Owner);
        command.Parameters.AddWithValue("$level", (long)account.Level);
        command.Parameters.AddWithValue("$bank", (long)account.Bank);
        command.Parameters.AddWithValue("$name", account.Name is { } name ? name : DBNull.Value);
        command.Parameters.AddWithValue("$kind", (long)account.Kind);
        command.ExecuteNonQuery();
        account.Id = ReadLastId();
    }

    /// <summary>Every account, ordered by IBAN and currency.</summary>
    public IReadOnlyList<Account> ListAccounts()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT {AccountColumns} FROM Accounts ORDER BY Iban, Currency";
        using var reader = command.ExecuteReader();
        var accounts = new List<Account>();
        while (reader.Read())
        {
            accounts.Add(ReadAccount(reader));
        }

        return accounts;
    }

    /// <summary>Saves the name, kind, owner, level and transfer IBAN of an account. Deleting what a stricter level hides is separate.</summary>
    public void UpdateAccount(Account account)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET Name = $name, Kind = $kind, Owner = $owner, Level = $level, TransferIban = $transferIban WHERE Id = $id";
        command.Parameters.AddWithValue("$name", account.Name is { } name ? name : DBNull.Value);
        command.Parameters.AddWithValue("$kind", (long)account.Kind);
        command.Parameters.AddWithValue("$owner", (long)account.Owner);
        command.Parameters.AddWithValue("$level", (long)account.Level);
        command.Parameters.AddWithValue("$transferIban", account.TransferIban is { } iban ? iban : DBNull.Value);
        command.Parameters.AddWithValue("$id", account.Id);
        command.ExecuteNonQuery();
    }

    /// <summary>Sets how far the imported files' data goes for an account, never moving it back.</summary>
    public void SetFileDataUpTo(long accountId, DateOnly upTo)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET FileDataUpTo = $upTo WHERE Id = $accountId AND (FileDataUpTo IS NULL OR FileDataUpTo < $upTo)";
        command.Parameters.AddWithValue("$upTo", TextOf(upTo));
        command.Parameters.AddWithValue("$accountId", accountId);
        command.ExecuteNonQuery();
    }

    /// <summary>Finds a payment by its dedup key within an account, or null when it is not there.</summary>
    public Transaction? FindTransaction(long accountId, string dedupKey)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT {TransactionColumns} FROM Transactions WHERE AccountId = $accountId AND DedupKey = $key";
        command.Parameters.AddWithValue("$accountId", accountId);
        command.Parameters.AddWithValue("$key", dedupKey);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadTransaction(reader) : null;
    }

    /// <summary>Adds a payment. The unique key on (AccountId, DedupKey) refuses a second one.</summary>
    public void AddTransaction(Transaction transaction)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO Transactions (AccountId, DedupKey, ContentHash, BookingDate, ValueDate, AmountCents, BalanceAfterCents, Volgnr, CounterpartyIban, CounterpartyName, CreditorId, Description, SavedCategory) " +
            "VALUES ($accountId, $key, $hash, $bookingDate, $valueDate, $amount, $balance, $volgnr, $counterpartyIban, $counterpartyName, $creditorId, $description, $savedCategory)";
        command.Parameters.AddWithValue("$savedCategory", transaction.SavedCategory is { } saved ? (long)saved : DBNull.Value);
        command.Parameters.AddWithValue("$accountId", transaction.AccountId);
        command.Parameters.AddWithValue("$key", transaction.DedupKey);
        command.Parameters.AddWithValue("$hash", transaction.ContentHash);
        command.Parameters.AddWithValue("$bookingDate", TextOf(transaction.BookingDate));
        command.Parameters.AddWithValue("$valueDate", transaction.ValueDate is { } valueDate ? TextOf(valueDate) : DBNull.Value);
        command.Parameters.AddWithValue("$amount", transaction.AmountCents);
        command.Parameters.AddWithValue("$balance", transaction.BalanceAfterCents is { } balance ? balance : DBNull.Value);
        command.Parameters.AddWithValue("$volgnr", transaction.Volgnr is { } volgnr ? volgnr : DBNull.Value);
        command.Parameters.AddWithValue("$counterpartyIban", transaction.CounterpartyIban is { } counterpartyIban ? counterpartyIban : DBNull.Value);
        command.Parameters.AddWithValue("$counterpartyName", transaction.CounterpartyName is { } counterpartyName ? counterpartyName : DBNull.Value);
        command.Parameters.AddWithValue("$creditorId", transaction.CreditorId is { } creditorId ? creditorId : DBNull.Value);
        command.Parameters.AddWithValue("$description", transaction.Description is { } description ? description : DBNull.Value);
        command.ExecuteNonQuery();
        transaction.Id = ReadLastId();
    }

    /// <summary>Every payment of an account, in insertion order.</summary>
    public IReadOnlyList<Transaction> ListTransactions(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT {TransactionColumns} FROM Transactions WHERE AccountId = $accountId ORDER BY Id";
        command.Parameters.AddWithValue("$accountId", accountId);
        using var reader = command.ExecuteReader();
        var transactions = new List<Transaction>();
        while (reader.Read())
        {
            transactions.Add(ReadTransaction(reader));
        }

        return transactions;
    }

    /// <summary>The first date of an account's payments and saved month balances, and the last date of those and its file coverage; null without any.</summary>
    public (DateOnly? From, DateOnly? UpTo) FindDates(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText =
            "SELECT MIN(First), MAX(Last) FROM (" +
            "SELECT MIN(BookingDate) AS First, MAX(BookingDate) AS Last FROM Transactions WHERE AccountId = $accountId " +
            "UNION ALL SELECT MIN(BalanceDate), MAX(BalanceDate) FROM MonthlyBalances WHERE AccountId = $accountId " +
            "UNION ALL SELECT NULL, FileDataUpTo FROM Accounts WHERE Id = $accountId)";
        command.Parameters.AddWithValue("$accountId", accountId);
        using var reader = command.ExecuteReader();
        reader.Read();
        var from = reader.IsDBNull(0) ? (DateOnly?)null : DateOf(reader.GetString(0));
        var upTo = reader.IsDBNull(1) ? (DateOnly?)null : DateOf(reader.GetString(1));
        return (from, upTo);
    }

    /// <summary>
    /// The date and balance of every payment of an account, for the month balances of the overview.
    /// Trade Republic gives no balance, so there it is the sum of the rows.
    /// </summary>
    public IReadOnlyList<BalanceRow> ListBalanceRows(Account account) =>
        account.Bank == Bank.TradeRepublic ? RunningBalances.Of(ListStoredBalanceRows(account.Id)) : ListStoredBalanceRows(account.Id);

    private List<BalanceRow> ListStoredBalanceRows(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT BookingDate, AmountCents, BalanceAfterCents, Volgnr, Id FROM Transactions WHERE AccountId = $accountId ORDER BY Id";
        command.Parameters.AddWithValue("$accountId", accountId);
        using var reader = command.ExecuteReader();
        var rows = new List<BalanceRow>();
        while (reader.Read())
        {
            rows.Add(new BalanceRow(
                DateOf(reader.GetString(0)),
                reader.GetInt64(1),
                reader.IsDBNull(2) ? null : reader.GetInt64(2),
                reader.IsDBNull(3) ? null : BalanceRow.SequenceOf(reader.GetString(3)),
                reader.GetInt64(4)));
        }

        return rows;
    }

    /// <summary>Empties the fields that the level Amounts and categories hides.</summary>
    public void ClearHiddenDetails(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Transactions SET CounterpartyIban = NULL, CounterpartyName = NULL, CreditorId = NULL, Description = NULL WHERE AccountId = $accountId";
        command.Parameters.AddWithValue("$accountId", accountId);
        command.ExecuteNonQuery();
    }

    /// <summary>Stores the content hash of a payment again, after a stricter level changed what it saves.</summary>
    public void UpdateContentHash(long id, string contentHash)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Transactions SET ContentHash = $hash WHERE Id = $id";
        command.Parameters.AddWithValue("$hash", contentHash);
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    /// <summary>Fills in the fields a wider level saves again, with the new content hash. The saved
    /// category becomes the one the payment carries: null, so it is computed on read again, unless
    /// the row's type settles it.</summary>
    public void FillInDetails(Transaction transaction)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Transactions SET ContentHash = $hash, CounterpartyIban = $counterpartyIban, CounterpartyName = $counterpartyName, CreditorId = $creditorId, Description = $description, SavedCategory = $savedCategory WHERE Id = $id";
        command.Parameters.AddWithValue("$savedCategory", transaction.SavedCategory is { } saved ? (long)saved : DBNull.Value);
        command.Parameters.AddWithValue("$hash", transaction.ContentHash);
        command.Parameters.AddWithValue("$counterpartyIban", transaction.CounterpartyIban is { } counterpartyIban ? counterpartyIban : DBNull.Value);
        command.Parameters.AddWithValue("$counterpartyName", transaction.CounterpartyName is { } counterpartyName ? counterpartyName : DBNull.Value);
        command.Parameters.AddWithValue("$creditorId", transaction.CreditorId is { } creditorId ? creditorId : DBNull.Value);
        command.Parameters.AddWithValue("$description", transaction.Description is { } description ? description : DBNull.Value);
        command.Parameters.AddWithValue("$id", transaction.Id);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Saves the category computed for a row at a level that hides the texts; null when no step
    /// gives one.
    /// </summary>
    public void SetSavedCategory(long transactionId, Category? category)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Transactions SET SavedCategory = $category WHERE Id = $id";
        command.Parameters.AddWithValue("$category", category is { } value ? (long)value : DBNull.Value);
        command.Parameters.AddWithValue("$id", transactionId);
        command.ExecuteNonQuery();
    }

    /// <summary>Deletes every payment of an account, for the level that saves no payments.</summary>
    public void DeleteTransactions(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM Transactions WHERE AccountId = $accountId";
        command.Parameters.AddWithValue("$accountId", accountId);
        command.ExecuteNonQuery();
    }

    /// <summary>Every learned rule, in insertion order.</summary>
    public IReadOnlyList<CategoryRule> ListRules()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Id, AccountId, Kind, Key, Category, PayeeName FROM CategoryRules ORDER BY Id";
        using var reader = command.ExecuteReader();
        var rules = new List<CategoryRule>();
        while (reader.Read())
        {
            rules.Add(new CategoryRule(
                reader.GetInt64(0),
                reader.GetInt64(1),
                (RuleKind)reader.GetInt64(2),
                reader.GetString(3),
                (Category)reader.GetInt64(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return rules;
    }

    /// <summary>
    /// Saves a learned rule. It takes the place of a rule with the same kind, key and payee name,
    /// and gets a new, higher ID: the rule saved last wins over another rule that matches too.
    /// "Same" is decided by <see cref="RuleKey.IsSame"/> and <see cref="RuleKey.IsSamePayee"/>: the
    /// case is ignored, and an IBAN is compared without its spaces. A caller that may not lose the
    /// old rule when the save fails runs this inside <see cref="BeginTransaction"/>.
    /// </summary>
    public void AddOrUpdateRule(long accountId, RuleKind kind, string key, Category category, string? payeeName = null)
    {
        var existing = ListRules().FirstOrDefault(rule =>
            rule.Kind == kind && RuleKey.IsSame(kind, rule.Key, key) && RuleKey.IsSamePayee(rule.PayeeName, payeeName));
        if (existing is not null)
        {
            using var delete = _connection.CreateCommand();
            delete.CommandText = "DELETE FROM CategoryRules WHERE Id = $id";
            delete.Parameters.AddWithValue("$id", existing.Id);
            delete.ExecuteNonQuery();
        }

        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO CategoryRules (AccountId, Kind, Key, Category, PayeeName) VALUES ($accountId, $kind, $key, $category, $payeeName)";
        command.Parameters.AddWithValue("$accountId", accountId);
        command.Parameters.AddWithValue("$kind", (long)kind);
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$category", (long)category);
        command.Parameters.AddWithValue("$payeeName", payeeName is null ? DBNull.Value : payeeName);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Deletes the rules that came from corrections on one account. A stricter level on that account
    /// hides the texts those rules key on, and what the level hides is not saved.
    /// </summary>
    public void DeleteRulesOfAccount(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM CategoryRules WHERE AccountId = $accountId";
        command.Parameters.AddWithValue("$accountId", accountId);
        command.ExecuteNonQuery();
    }

    /// <summary>Saves the category a correction gave one payment.</summary>
    public void SetManualCategory(long transactionId, Category category)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Transactions SET ManualCategory = $category WHERE Id = $id";
        command.Parameters.AddWithValue("$category", (long)category);
        command.Parameters.AddWithValue("$id", transactionId);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Saves the balance of a month. When the month is already there, the row with the later date
    /// wins, so importing an overlap cannot move a balance back to an earlier row.
    /// </summary>
    public void SetMonthlyBalance(MonthlyBalance balance)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO MonthlyBalances (AccountId, Month, BalanceDate, BalanceCents) VALUES ($accountId, $month, $date, $cents) " +
            "ON CONFLICT (AccountId, Month) DO UPDATE SET BalanceDate = excluded.BalanceDate, BalanceCents = excluded.BalanceCents " +
            "WHERE excluded.BalanceDate >= MonthlyBalances.BalanceDate";
        command.Parameters.AddWithValue("$accountId", balance.AccountId);
        command.Parameters.AddWithValue("$month", balance.Month);
        command.Parameters.AddWithValue("$date", TextOf(balance.BalanceDate));
        command.Parameters.AddWithValue("$cents", balance.BalanceCents);
        command.ExecuteNonQuery();
    }

    /// <summary>The saved monthly balances of an account, ordered by month.</summary>
    public IReadOnlyList<MonthlyBalance> ListMonthlyBalances(long accountId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT AccountId, Month, BalanceDate, BalanceCents FROM MonthlyBalances WHERE AccountId = $accountId ORDER BY Month";
        command.Parameters.AddWithValue("$accountId", accountId);
        using var reader = command.ExecuteReader();
        var balances = new List<MonthlyBalance>();
        while (reader.Read())
        {
            balances.Add(new MonthlyBalance
            {
                AccountId = reader.GetInt64(0),
                Month = reader.GetString(1),
                BalanceDate = DateOf(reader.GetString(2)),
                BalanceCents = reader.GetInt64(3),
            });
        }

        return balances;
    }

    /// <summary>Adds an IBAN of an own account without a bank file.</summary>
    public void AddOwnIban(OwnIban own)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO OwnIbans (Iban, Name, Owner) VALUES ($iban, $name, $owner)";
        command.Parameters.AddWithValue("$iban", own.Iban);
        command.Parameters.AddWithValue("$name", own.Name);
        command.Parameters.AddWithValue("$owner", own.Owner is { } owner ? (int)owner : DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Says whose an own account without a bank file is; null when that is not said.</summary>
    public void SetOwnIbanOwner(string iban, AccountOwner? owner)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE OwnIbans SET Owner = $owner WHERE Iban = $iban";
        command.Parameters.AddWithValue("$iban", iban);
        command.Parameters.AddWithValue("$owner", owner is { } said ? (int)said : DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Every IBAN typed for an own account without a bank file, ordered by name and IBAN.</summary>
    public IReadOnlyList<OwnIban> ListOwnIbans()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Iban, Name, Owner FROM OwnIbans ORDER BY Name, Iban";
        using var reader = command.ExecuteReader();
        var ibans = new List<OwnIban>();
        while (reader.Read())
        {
            AccountOwner? owner = reader.IsDBNull(2) ? null : (AccountOwner)reader.GetInt32(2);
            ibans.Add(new OwnIban(reader.GetString(0), reader.GetString(1), owner));
        }

        return ibans;
    }

    /// <summary>Removes an IBAN from the list of own accounts without a bank file.</summary>
    public void DeleteOwnIban(string iban)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM OwnIbans WHERE Iban = $iban";
        command.Parameters.AddWithValue("$iban", iban);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// The number of saved payments per counterparty IBAN, as the files write it. A payment saved
    /// without its details has no counterparty IBAN and is not counted.
    /// </summary>
    public IReadOnlyList<(string Iban, int Payments)> CountPaymentsPerCounterpartyIban()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT CounterpartyIban, count(*) FROM Transactions WHERE CounterpartyIban IS NOT NULL GROUP BY CounterpartyIban";
        using var reader = command.ExecuteReader();
        var counts = new List<(string Iban, int Payments)>();
        while (reader.Read())
        {
            counts.Add((reader.GetString(0), reader.GetInt32(1)));
        }

        return counts;
    }

    /// <summary>Saves a value typed by hand; a value of the same item on the same date is replaced.</summary>
    public void SetHandValue(HandValue value)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO HandValues (Kind, Owner, Date, Cents) VALUES ($kind, $owner, $date, $cents) " +
            "ON CONFLICT (Kind, Owner, Date) DO UPDATE SET Cents = excluded.Cents";
        command.Parameters.AddWithValue("$kind", (long)value.Kind);
        command.Parameters.AddWithValue("$owner", (long)value.Owner);
        command.Parameters.AddWithValue("$date", TextOf(value.Date));
        command.Parameters.AddWithValue("$cents", value.Cents);
        command.ExecuteNonQuery();
    }

    /// <summary>Every value typed by hand, oldest first.</summary>
    public IReadOnlyList<HandValue> ListHandValues()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT Kind, Owner, Date, Cents FROM HandValues ORDER BY Date, Kind, Owner";
        using var reader = command.ExecuteReader();
        var values = new List<HandValue>();
        while (reader.Read())
        {
            values.Add(new HandValue((HandValueKind)reader.GetInt64(0), (AccountOwner)reader.GetInt64(1), DateOf(reader.GetString(2)), reader.GetInt64(3)));
        }

        return values;
    }

    /// <summary>Deletes one value typed by hand.</summary>
    public void DeleteHandValue(HandValue value)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM HandValues WHERE Kind = $kind AND Owner = $owner AND Date = $date";
        command.Parameters.AddWithValue("$kind", (long)value.Kind);
        command.Parameters.AddWithValue("$owner", (long)value.Owner);
        command.Parameters.AddWithValue("$date", TextOf(value.Date));
        command.ExecuteNonQuery();
    }

    /// <summary>Closes the connection and releases the lock on the database file.</summary>
    public void Dispose() => _connection.Dispose();

    private const string AccountColumns = "Id, Iban, Currency, Owner, Level, Bank, TransferIban, Name, Kind, FileDataUpTo";

    private const string TransactionColumns = "Id, AccountId, DedupKey, ContentHash, BookingDate, ValueDate, AmountCents, BalanceAfterCents, Volgnr, CounterpartyIban, CounterpartyName, CreditorId, Description, ManualCategory, SavedCategory";

    private long ReadLastId()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT last_insert_rowid()";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static Account ReadAccount(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        Iban = reader.GetString(1),
        Currency = reader.GetString(2),
        Owner = (AccountOwner)reader.GetInt64(3),
        Level = (AccountLevel)reader.GetInt64(4),
        Bank = (Bank)reader.GetInt64(5),
        TransferIban = reader.IsDBNull(6) ? null : reader.GetString(6),
        Name = reader.IsDBNull(7) ? null : reader.GetString(7),
        Kind = (AccountKind)reader.GetInt64(8),
        FileDataUpTo = reader.IsDBNull(9) ? null : DateOf(reader.GetString(9)),
    };

    private static Transaction ReadTransaction(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        AccountId = reader.GetInt64(1),
        DedupKey = reader.GetString(2),
        ContentHash = reader.GetString(3),
        BookingDate = DateOf(reader.GetString(4)),
        ValueDate = reader.IsDBNull(5) ? null : DateOf(reader.GetString(5)),
        AmountCents = reader.GetInt64(6),
        BalanceAfterCents = reader.IsDBNull(7) ? null : reader.GetInt64(7),
        Volgnr = reader.IsDBNull(8) ? null : reader.GetString(8),
        CounterpartyIban = reader.IsDBNull(9) ? null : reader.GetString(9),
        CounterpartyName = reader.IsDBNull(10) ? null : reader.GetString(10),
        CreditorId = reader.IsDBNull(11) ? null : reader.GetString(11),
        Description = reader.IsDBNull(12) ? null : reader.GetString(12),
        ManualCategory = reader.IsDBNull(13) ? null : (Category)reader.GetInt64(13),
        SavedCategory = reader.IsDBNull(14) ? null : (Category)reader.GetInt64(14),
    };

    private static string TextOf(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateOnly DateOf(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
