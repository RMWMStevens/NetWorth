using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace NetWorth.DAL;

/// <summary>
/// Applies the cipher and the key to a connection. The cipher is named explicitly, so a later
/// default of the package cannot change how existing databases are read. The key is hex only,
/// made by <see cref="Convert.ToHexString(byte[])"/>; it never comes from a user.
/// </summary>
internal static class DatabaseKey
{
    // The key is hex from Convert.ToHexString of a random key; no user input can reach this text.
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The key is hex made by the app, never user input.")]
    internal static void Apply(DbConnection connection, string hexKey)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA cipher = 'chacha20'";
        command.ExecuteNonQuery();
        command.CommandText = $"PRAGMA key = \"x'{hexKey}'\"";
        command.ExecuteNonQuery();
    }
}
