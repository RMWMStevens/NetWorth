using Microsoft.Data.Sqlite;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The schema scripts and the version that records how many of them have run.</summary>
public sealed class SchemaTests
{
    private static SqliteConnection OpenNew()
    {
        var connection = new SqliteConnection("Data Source=:memory:;Pooling=False");
        connection.Open();
        return connection;
    }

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
        using var connection = OpenNew();

        Schema.Apply(connection);

        // Four scripts today; the count is pinned so a new script updates this test on purpose.
        Assert.Equal(4, ReadVersion(connection));
        Assert.True(TableExists(connection, "MetaValues"));
        Assert.True(TableExists(connection, "Accounts"));
        Assert.True(TableExists(connection, "Transactions"));
        Assert.True(TableExists(connection, "MonthlyBalances"));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM MetaValues";
        Assert.Equal(0L, command.ExecuteScalar());
    }

    [Fact]
    public void Apply_CreatesTheColumnsEfCoreMapped()
    {
        using var connection = OpenNew();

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
        using var connection = OpenNew();
        Schema.Apply(connection);
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO MetaValues (Key, Value) VALUES ('mark', 'Jane Example')";
            insert.ExecuteNonQuery();
        }

        // A reopen runs this again; the script must not run a second time.
        Schema.Apply(connection);

        Assert.Equal(4, ReadVersion(connection));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM MetaValues WHERE Key = 'mark'";
        Assert.Equal("Jane Example", command.ExecuteScalar());
    }

    [Fact]
    public void Apply_WhenTheTableExistsWithoutAVersion_FailsAndRecordsNothing()
    {
        using var connection = OpenNew();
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
        using var connection = OpenNew();

        Assert.Throws<SqliteException>(() => Schema.Apply(connection,
            ["CREATE TABLE Good (Id INTEGER NOT NULL PRIMARY KEY)", "THIS IS NOT SQL"]));

        // The first script ran inside the transaction, so the rollback must undo it too.
        Assert.False(TableExists(connection, "Good"));
        Assert.Equal(0, ReadVersion(connection));
    }

    [Fact]
    public void Apply_WhenTheDatabaseIsOlder_RunsOnlyTheOpenScripts()
    {
        using var connection = OpenNew();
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
    public void Apply_WhenTheDatabaseIsNewer_Throws()
    {
        using var connection = OpenNew();
        using (var set = connection.CreateCommand())
        {
            set.CommandText = "PRAGMA user_version = 5";
            set.ExecuteNonQuery();
        }

        var error = Assert.Throws<KnownErrorException>(() => Schema.Apply(connection));

        Assert.Equal(ErrorKind.DatabaseNewerThanApp, error.Kind);
        Assert.Equal("This database was made by a newer version of NetWorth. Update the app.", error.Message);
        Assert.Equal(5, ReadVersion(connection));
    }
}
