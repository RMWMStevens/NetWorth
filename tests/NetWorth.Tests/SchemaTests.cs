using Microsoft.Data.Sqlite;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The schema scripts and the version that records how many of them have run.</summary>
public sealed class SchemaTests
{
    private static int ReadVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static bool TableExists(SqliteConnection connection, string name)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
        command.Parameters.AddWithValue("$name", name);
        return Convert.ToInt64(command.ExecuteScalar()) == 1;
    }

    [Fact]
    public void Apply_OnANewDatabase_CreatesTheTablesAndRecordsTheVersion()
    {
        using var connection = MemoryDatabase.Connect();

        Schema.Apply(connection);

        // The count is pinned so a new script updates this test on purpose.
        Assert.Equal(16, ReadVersion(connection));
        Assert.True(TableExists(connection, "OwnIbans"));
        Assert.True(TableExists(connection, "HandValues"));
        Assert.True(TableExists(connection, "MetaValues"));
        Assert.True(TableExists(connection, "Accounts"));
        Assert.True(TableExists(connection, "Transactions"));
        Assert.True(TableExists(connection, "MonthlyBalances"));
        Assert.True(TableExists(connection, "CategoryRules"));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM MetaValues";
        Assert.Equal(0L, command.ExecuteScalar());
    }

    [Fact]
    public void Apply_CreatesTheColumnsEfCoreMapped()
    {
        using var connection = MemoryDatabase.Connect();

        Schema.Apply(connection);

        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(MetaValues)";
        using var reader = command.ExecuteReader();
        var columns = new List<(string Name, string Type, long NotNull, long PrimaryKey)>();
        while (reader.Read())
        {
            columns.Add((reader.GetString(1), reader.GetString(2), reader.GetInt64(3), reader.GetInt64(5)));
        }

        Assert.Equal(2, columns.Count);
        Assert.Equal(("Key", "TEXT", 1L, 1L), columns[0]);
        Assert.Equal(("Value", "TEXT", 1L, 0L), columns[1]);
    }

    [Fact]
    public void Apply_WhenTheVersionIsCurrent_LeavesTheDataAlone()
    {
        using var connection = MemoryDatabase.Connect();
        Schema.Apply(connection);
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO MetaValues (Key, Value) VALUES ('mark', 'Jane Example')";
            insert.ExecuteNonQuery();
        }

        // A reopen runs this again; the script must not run a second time.
        Schema.Apply(connection);

        Assert.Equal(16, ReadVersion(connection));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM MetaValues WHERE Key = 'mark'";
        Assert.Equal("Jane Example", command.ExecuteScalar());
    }

    [Fact]
    public void Apply_WhenTheTableExistsWithoutAVersion_FailsAndRecordsNothing()
    {
        using var connection = MemoryDatabase.Connect();
        // The table without a version: what a database built by EF Core looked like. The script
        // fails rather than silently adopting the table, and the failed run records nothing.
        using (var create = connection.CreateCommand())
        {
            create.CommandText = "CREATE TABLE MetaValues (Key TEXT NOT NULL PRIMARY KEY, Value TEXT NOT NULL)";
            create.ExecuteNonQuery();
        }

        Assert.Throws<SqliteException>(() => Schema.Apply(connection));

        Assert.Equal(0, ReadVersion(connection));
    }

    [Fact]
    public void Apply_WhenAScriptFailsAfterAnotherRan_RollsBackAndRecordsNothing()
    {
        using var connection = MemoryDatabase.Connect();

        Assert.Throws<SqliteException>(() => Schema.Apply(connection,
            ["CREATE TABLE Good (Id INTEGER NOT NULL PRIMARY KEY)", "THIS IS NOT SQL"]));

        // The first script ran inside the transaction, so the rollback must undo it too.
        Assert.False(TableExists(connection, "Good"));
        Assert.Equal(0, ReadVersion(connection));
    }

    [Fact]
    public void Apply_WhenTheDatabaseIsOlder_RunsOnlyTheOpenScripts()
    {
        using var connection = MemoryDatabase.Connect();
        using (var set = connection.CreateCommand())
        {
            set.CommandText = "PRAGMA user_version = 1";
            set.ExecuteNonQuery();
        }

        Schema.Apply(connection,
            ["CREATE TABLE AlreadyRan (Id INTEGER NOT NULL PRIMARY KEY)", "CREATE TABLE NewTable (Id INTEGER NOT NULL PRIMARY KEY)"]);

        Assert.False(TableExists(connection, "AlreadyRan"));
        Assert.True(TableExists(connection, "NewTable"));
        Assert.Equal(2, ReadVersion(connection));
    }

    [Fact]
    public void Apply_ToADatabaseWithoutAccountNamesAndKinds_KeepsItsData()
    {
        var connection = MemoryDatabase.Connect();
        Schema.Apply(connection);
        using var session = new VaultSession(connection);
        var account = session.AddAccount(1);
        session.Pay(account, new DateOnly(2026, 3, 1), -1250);
        var version = ReadVersion(connection);
        // The shape the version before made: no columns for the name, the kind and the file coverage.
        using (var older = connection.CreateCommand())
        {
            older.CommandText = "ALTER TABLE Accounts DROP COLUMN Name; ALTER TABLE Accounts DROP COLUMN Kind; ALTER TABLE Accounts DROP COLUMN FileDataUpTo";
            older.ExecuteNonQuery();
        }

        using (var set = connection.CreateCommand())
        {
            set.CommandText = "PRAGMA user_version = 13";
            set.ExecuteNonQuery();
        }

        Schema.Apply(connection);

        var opened = Assert.Single(session.ListAccounts());
        Assert.Equal(account.Iban, opened.Iban);
        Assert.Null(opened.Name);
        Assert.Equal(AccountKind.Current, opened.Kind);
        Assert.Equal(-1250, Assert.Single(session.ListTransactions(opened.Id)).AmountCents);
        Assert.Equal(version, ReadVersion(connection));
        Assert.Equal(16, version);
    }

    [Fact]
    public void Apply_ToADatabaseWithoutFileCoverage_KeepsItsData()
    {
        var connection = MemoryDatabase.Connect();
        Schema.Apply(connection);
        using var session = new VaultSession(connection);
        var account = session.AddAccount(1);
        session.Pay(account, new DateOnly(2026, 3, 1), -1250);
        session.SetFileDataUpTo(account.Id, new DateOnly(2026, 3, 1));
        // The shape the version before made: no column for the file coverage.
        using (var older = connection.CreateCommand())
        {
            older.CommandText = "ALTER TABLE Accounts DROP COLUMN FileDataUpTo";
            older.ExecuteNonQuery();
        }

        using (var set = connection.CreateCommand())
        {
            set.CommandText = "PRAGMA user_version = 15";
            set.ExecuteNonQuery();
        }

        Schema.Apply(connection);

        var opened = Assert.Single(session.ListAccounts());
        Assert.Equal(account.Iban, opened.Iban);
        Assert.Null(opened.FileDataUpTo);
        Assert.Equal(-1250, Assert.Single(session.ListTransactions(opened.Id)).AmountCents);
        Assert.Equal(16, ReadVersion(connection));
    }

    [Fact]
    public void FindDates_SpansThePaymentsAndTheSavedMonthBalances()
    {
        using var session = MemoryDatabase.Open();
        var account = session.AddAccount(1);
        Assert.Equal((null, null), session.FindDates(account.Id));

        var march = new DateOnly(2026, 3, 1);
        session.Pay(account, march, -1250);
        Assert.Equal((march, march), session.FindDates(account.Id));

        var november = new DateOnly(2025, 11, 30);
        session.SetMonthlyBalance(new MonthlyBalance { AccountId = account.Id, Month = "2025-11", BalanceDate = november, BalanceCents = 1000 });
        Assert.Equal((november, march), session.FindDates(account.Id));

        var april = new DateOnly(2026, 4, 30);
        session.SetMonthlyBalance(new MonthlyBalance { AccountId = account.Id, Month = "2026-04", BalanceDate = april, BalanceCents = 2000 });
        Assert.Equal((november, april), session.FindDates(account.Id));
    }

    [Fact]
    public void FindDates_WithFileCoverage_UsesTheLaterUpTo()
    {
        using var session = MemoryDatabase.Open();
        var account = session.AddAccount(1);
        var march = new DateOnly(2026, 3, 1);
        session.Pay(account, march, -1250);
        var covered = new DateOnly(2026, 4, 15);
        session.SetFileDataUpTo(account.Id, covered);
        Assert.Equal((march, covered), session.FindDates(account.Id));

        // Coverage alone says nothing about where the data starts.
        var other = session.AddAccount(2);
        var may = new DateOnly(2026, 5, 1);
        session.SetFileDataUpTo(other.Id, may);
        Assert.Equal((null, may), session.FindDates(other.Id));
    }

    [Fact]
    public void SetMetaValue_ReplacesAValue_AndABlankOneRemovesIt()
    {
        using var session = MemoryDatabase.Open();
        session.SetMetaValue("key", "first");
        session.SetMetaValue("key", "second");
        Assert.Equal("second", session.FindMetaValue("key")!.Value);

        session.SetMetaValue("key", "  ");
        Assert.Null(session.FindMetaValue("key"));
    }

    [Fact]
    public void Apply_WhenTheDatabaseIsNewer_Throws()
    {
        using var connection = MemoryDatabase.Connect();
        using (var set = connection.CreateCommand())
        {
            set.CommandText = "PRAGMA user_version = 17";
            set.ExecuteNonQuery();
        }

        var error = Assert.Throws<KnownErrorException>(() => Schema.Apply(connection));

        Assert.Equal(ErrorKind.DatabaseNewerThanApp, error.Kind);
        Assert.Equal("This database was made by a newer version of NetWorth. Update the app.", error.Message);
        Assert.Equal(17, ReadVersion(connection));
    }

    [Fact]
    public void Apply_OnADatabaseFromBeforeTheCategories_AddsTheRuleTableAndTheManualCategory()
    {
        using var connection = MemoryDatabase.Connect();
        // The four scripts of the app before the categories, as a database of that version holds them.
        string[] oldScripts =
        [
            "CREATE TABLE MetaValues (Key TEXT NOT NULL CONSTRAINT PK_MetaValues PRIMARY KEY, Value TEXT NOT NULL)",
            "CREATE TABLE Accounts (Id INTEGER NOT NULL CONSTRAINT PK_Accounts PRIMARY KEY AUTOINCREMENT, Iban TEXT NOT NULL, Currency TEXT NOT NULL, Owner INTEGER NOT NULL, Level INTEGER NOT NULL, CONSTRAINT UK_Accounts_Iban_Currency UNIQUE (Iban, Currency))",
            "CREATE TABLE Transactions (Id INTEGER NOT NULL CONSTRAINT PK_Transactions PRIMARY KEY AUTOINCREMENT, AccountId INTEGER NOT NULL CONSTRAINT FK_Transactions_Accounts REFERENCES Accounts (Id), DedupKey TEXT NOT NULL, ContentHash TEXT NOT NULL, BookingDate TEXT NOT NULL, ValueDate TEXT NULL, AmountCents INTEGER NOT NULL, BalanceAfterCents INTEGER NULL, Volgnr TEXT NULL, CounterpartyIban TEXT NULL, CounterpartyName TEXT NULL, CreditorId TEXT NULL, Description TEXT NULL, CONSTRAINT UK_Transactions_Account_DedupKey UNIQUE (AccountId, DedupKey))",
            "CREATE TABLE MonthlyBalances (AccountId INTEGER NOT NULL CONSTRAINT FK_MonthlyBalances_Accounts REFERENCES Accounts (Id), Month TEXT NOT NULL, BalanceDate TEXT NOT NULL, BalanceCents INTEGER NOT NULL, CONSTRAINT PK_MonthlyBalances PRIMARY KEY (AccountId, Month))",
        ];
        Schema.Apply(connection, oldScripts);
        Assert.Equal(4, ReadVersion(connection));

        Schema.Apply(connection);

        Assert.Equal(16, ReadVersion(connection));
        Assert.True(TableExists(connection, "CategoryRules"));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM pragma_table_info('Transactions') WHERE name IN ('ManualCategory', 'SavedCategory')";
        Assert.Equal(2L, command.ExecuteScalar());
    }

    [Fact]
    public void Apply_OnADatabaseFromBeforeThePayeeName_OpensWithAllDataAndRules()
    {
        using var connection = MemoryDatabase.Connect();
        // The twelve scripts of the app before the payee name, as a database of that version holds
        // them, with a rule and a payment already saved.
        string[] oldScripts =
        [
            "CREATE TABLE MetaValues (Key TEXT NOT NULL CONSTRAINT PK_MetaValues PRIMARY KEY, Value TEXT NOT NULL)",
            "CREATE TABLE Accounts (Id INTEGER NOT NULL CONSTRAINT PK_Accounts PRIMARY KEY AUTOINCREMENT, Iban TEXT NOT NULL, Currency TEXT NOT NULL, Owner INTEGER NOT NULL, Level INTEGER NOT NULL, CONSTRAINT UK_Accounts_Iban_Currency UNIQUE (Iban, Currency))",
            "CREATE TABLE Transactions (Id INTEGER NOT NULL CONSTRAINT PK_Transactions PRIMARY KEY AUTOINCREMENT, AccountId INTEGER NOT NULL CONSTRAINT FK_Transactions_Accounts REFERENCES Accounts (Id), DedupKey TEXT NOT NULL, ContentHash TEXT NOT NULL, BookingDate TEXT NOT NULL, ValueDate TEXT NULL, AmountCents INTEGER NOT NULL, BalanceAfterCents INTEGER NULL, Volgnr TEXT NULL, CounterpartyIban TEXT NULL, CounterpartyName TEXT NULL, CreditorId TEXT NULL, Description TEXT NULL, CONSTRAINT UK_Transactions_Account_DedupKey UNIQUE (AccountId, DedupKey))",
            "CREATE TABLE MonthlyBalances (AccountId INTEGER NOT NULL CONSTRAINT FK_MonthlyBalances_Accounts REFERENCES Accounts (Id), Month TEXT NOT NULL, BalanceDate TEXT NOT NULL, BalanceCents INTEGER NOT NULL, CONSTRAINT PK_MonthlyBalances PRIMARY KEY (AccountId, Month))",
            "ALTER TABLE Transactions ADD COLUMN ManualCategory INTEGER NULL",
            "CREATE TABLE CategoryRules (Id INTEGER NOT NULL CONSTRAINT PK_CategoryRules PRIMARY KEY AUTOINCREMENT, AccountId INTEGER NOT NULL CONSTRAINT FK_CategoryRules_Accounts REFERENCES Accounts (Id), Kind INTEGER NOT NULL, Key TEXT NOT NULL, Category INTEGER NOT NULL)",
            "ALTER TABLE Transactions ADD COLUMN SavedCategory INTEGER NULL",
            "ALTER TABLE Accounts ADD COLUMN Bank INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Accounts ADD COLUMN TransferIban TEXT NULL",
            "CREATE TABLE HandValues (Kind INTEGER NOT NULL, Owner INTEGER NOT NULL, Date TEXT NOT NULL, Cents INTEGER NOT NULL, CONSTRAINT PK_HandValues PRIMARY KEY (Kind, Owner, Date))",
            "CREATE TABLE OwnIbans (Iban TEXT NOT NULL CONSTRAINT PK_OwnIbans PRIMARY KEY, Name TEXT NOT NULL)",
            "ALTER TABLE OwnIbans ADD COLUMN Owner INTEGER NULL",
        ];
        Schema.Apply(connection, oldScripts);
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO Accounts (Iban, Currency, Owner, Level) VALUES ('NL00TEST0000000001', 'EUR', 0, 0)";
            insert.ExecuteNonQuery();
        }
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO CategoryRules (AccountId, Kind, Key, Category) VALUES (1, 1, 'NL00TEST0000000005', 8)";
            insert.ExecuteNonQuery();
        }

        Schema.Apply(connection);

        Assert.Equal(16, ReadVersion(connection));
        using (var account = connection.CreateCommand())
        {
            // The account from before has no name of its own and is a current account.
            account.CommandText = "SELECT count(*) FROM Accounts WHERE Iban = 'NL00TEST0000000001' AND Name IS NULL AND Kind = 0";
            Assert.Equal(1L, account.ExecuteScalar());
        }

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Key, Category, PayeeName FROM CategoryRules";
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal("NL00TEST0000000005", reader.GetString(0));
        Assert.Equal(8L, reader.GetInt64(1));
        Assert.True(reader.IsDBNull(2));
        Assert.False(reader.Read());
    }
}
