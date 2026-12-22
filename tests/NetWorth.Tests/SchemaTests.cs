using Microsoft.Data.Sqlite;
using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>The schema scripts and the version that records how many of them have run.</summary>
public sealed class SchemaTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private SqliteConnection OpenNew()
    {
        var connection = new SqliteConnection($"Data Source={_temp.PathTo("test.db")};Pooling=False");
        connection.Open();
        return connection;
    }

    private static int ReadVersion(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    [Fact]
    public void Apply_OnANewDatabase_CreatesTheTableAndRecordsTheVersion()
    {
        using var connection = OpenNew();

        Schema.Apply(connection);

        // One script today; the count is pinned so a new script updates this test on purpose.
        Assert.Equal(1, ReadVersion(connection));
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

        Assert.Equal(1, ReadVersion(connection));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM MetaValues WHERE Key = 'mark'";
        Assert.Equal("Jane Example", command.ExecuteScalar());
    }

    [Fact]
    public void Apply_WhenAScriptFails_RollsBackAndRecordsNothing()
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
}
