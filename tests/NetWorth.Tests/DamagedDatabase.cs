using System.Globalization;
using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>
/// Corrupts one table's root page in the database file, so the database still opens (the schema
/// page stays intact) but reading that table fails, like a damaged data page on a real disk.
/// </summary>
internal static class DamagedDatabase
{
    public static VaultSession ReopenWithTableDamaged(Vault vault, VaultSession session, string databasePath, string table)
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

        session.Dispose();
        var bytes = File.ReadAllBytes(databasePath);
        var offset = checked((int)((rootPage - 1) * pageSize));
        for (var index = offset; index < Math.Min(offset + pageSize, bytes.Length); index++)
        {
            bytes[index] ^= 0xFF;
        }

        File.WriteAllBytes(databasePath, bytes);
        return vault.OpenWithWindowsKey();
    }
}
