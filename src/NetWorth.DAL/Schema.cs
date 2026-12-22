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
