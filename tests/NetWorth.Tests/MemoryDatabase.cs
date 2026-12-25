using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using NetWorth.DAL;
using SQLitePCL;

namespace NetWorth.Tests;

/// <summary>
/// An open database in memory, with the real schema: what a test uses unless it is about the file,
/// the keys, a backup or the time a file takes. It is not encrypted; VaultTests covers that.
/// </summary>
internal static class MemoryDatabase
{
    public static VaultSession Open()
    {
        var connection = Connect();
        Schema.Apply(connection);
        return new VaultSession(connection);
    }

    /// <summary>
    /// Corrupts one table's root page, so the database still opens (the schema page stays intact) but
    /// reading that table fails, like a damaged data page on a real disk. Closes the given session
    /// and returns a new one on the damaged copy.
    /// </summary>
    public static VaultSession DamageTable(VaultSession session, string table)
    {
        int pageSize;
        long rootPage;
        using (var command = session.Connection.CreateCommand())
        {
            command.CommandText = "PRAGMA page_size";
            pageSize = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            command.CommandText = "SELECT rootpage FROM sqlite_master WHERE name = $name";
            command.Parameters.AddWithValue("$name", table);
            rootPage = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        var copy = raw.sqlite3_serialize(session.Connection.Handle, "main", out var size, 0);
        session.Dispose();

        var page = copy + checked((int)((rootPage - 1) * pageSize));
        var bytes = new byte[pageSize];
        Marshal.Copy(page, bytes, 0, pageSize);
        for (var index = 0; index < pageSize; index++)
        {
            bytes[index] ^= 0xFF;
        }

        Marshal.Copy(bytes, 0, page, pageSize);

        // The new connection owns the copy from here: SQLite frees it when the connection closes,
        // and also when this call fails.
        var damaged = Connect();
        var result = raw.sqlite3_deserialize(
            damaged.Handle, "main", copy, size, size, raw.SQLITE_DESERIALIZE_FREEONCLOSE | raw.SQLITE_DESERIALIZE_RESIZEABLE);
        Assert.Equal(raw.SQLITE_OK, result);
        return new VaultSession(damaged);
    }

    /// <summary>An empty database in memory, without the schema.</summary>
    public static SqliteConnection Connect()
    {
        var connection = new SqliteConnection("Data Source=:memory:;Pooling=False");
        connection.Open();
        return connection;
    }
}
