using Microsoft.Data.Sqlite;

namespace NetWorth.DAL;

/// <summary>
/// An open database: the connection <see cref="Vault"/> opened and keyed, and the queries the app
/// runs on it. All SQL stays in NetWorth.DAL and every value goes in as a parameter, so a quote in
/// a value needs no escaping.
/// </summary>
public sealed class VaultSession : IDisposable
{
    private readonly SqliteConnection _connection;

    internal VaultSession(SqliteConnection connection) => _connection = connection;

    /// <summary>The connection, for the vault's own commands (the backup copy, the integrity check).</summary>
    internal SqliteConnection Connection => _connection;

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

    /// <summary>Closes the connection and releases the lock on the database file.</summary>
    public void Dispose() => _connection.Dispose();
}
