using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// The schema of the database as a numbered list of SQL scripts. <c>PRAGMA user_version</c> records
/// how many have run; the scripts that are still open run in one transaction on every open, so an
/// older database catches up by itself. A database made by a newer version of the app is refused
/// with a message. Script 1 creates the table the way EF Core mapped it, so EF Core can come back
/// later without a data change.
/// </summary>
internal static class Schema
{
    // Constants of this class only: no user input ever reaches the SQL text.
    private static readonly string[] Scripts =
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
        "ALTER TABLE CategoryRules ADD COLUMN PayeeName TEXT NULL",
        "ALTER TABLE Accounts ADD COLUMN Name TEXT NULL",
        "ALTER TABLE Accounts ADD COLUMN Kind INTEGER NOT NULL DEFAULT 0",
        "ALTER TABLE Accounts ADD COLUMN FileDataUpTo TEXT NULL",
    ];

    /// <summary>Runs the scripts that <c>PRAGMA user_version</c> says have not run yet, in one transaction.</summary>
    internal static void Apply(SqliteConnection connection) => Apply(connection, Scripts);

    /// <summary>Runs the given scripts that <c>PRAGMA user_version</c> says have not run yet, in one transaction.</summary>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The scripts are constants of this class or made-up SQL in a test, never user input.")]
    internal static void Apply(SqliteConnection connection, IReadOnlyList<string> scripts)
    {
        var ran = ReadVersion(connection);
        if (ran == scripts.Count)
        {
            return;
        }

        if (ran > scripts.Count)
        {
            throw new KnownErrorException(ErrorKind.DatabaseNewerThanApp, "This database was made by a newer version of NetWorth. Update the app.");
        }

        using var transaction = connection.BeginTransaction();
        for (var index = ran; index < scripts.Count; index++)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = scripts[index];
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = $"PRAGMA user_version = {scripts.Count}";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static int ReadVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar());
    }
}
