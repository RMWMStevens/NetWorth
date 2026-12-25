using Microsoft.Data.Sqlite;
using NetWorth.DAL;

namespace NetWorth.Tests;

/// <summary>The database most tests use: the real schema, and damage that SQLite itself reports.</summary>
public sealed class MemoryDatabaseTests
{
    [Fact]
    public void DamageTable_ReadingThatTable_FailsWithSqlitesDamagedError()
    {
        using var damaged = DamagedAccounts();

        var error = Assert.Throws<SqliteException>(() => damaged.ListAccounts());

        // 11 is SQLITE_CORRUPT, "database disk image is malformed".
        Assert.Equal(11, error.SqliteErrorCode);
    }

    [Fact]
    public void DamageTable_ReadingAnotherTable_StillWorks()
    {
        using var damaged = DamagedAccounts();

        Assert.Empty(damaged.ListOwnIbans());
    }

    private static VaultSession DamagedAccounts()
    {
        var session = MemoryDatabase.Open();
        session.AddAccount(new Account { Iban = "NL00TEST0000000001", Currency = "EUR" });
        return MemoryDatabase.DamageTable(session, "Accounts");
    }
}
