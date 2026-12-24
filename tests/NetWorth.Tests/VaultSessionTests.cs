using Microsoft.Data.Sqlite;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The queries of an open session, through the real encrypted database.</summary>
public sealed class VaultSessionTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();

    public void Dispose() => _temp.Dispose();

    private Vault NewVault() => new(_temp.PathTo("data"), _protector);

    [Fact]
    public void AddMetaValue_ThenFindMetaValue_ReadsBackWhatWasWritten()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();

        // Quotes in the key and the value: they go in as parameters, never glued into the SQL text.
        session.AddMetaValue(new MetaValue { Key = "mark's", Value = "Jane \"Example\" O'Brien" });

        Assert.Equal("Jane \"Example\" O'Brien", session.FindMetaValue("mark's")?.Value);
    }

    [Fact]
    public void FindMetaValue_WithoutAMatch_ReturnsNull()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();

        Assert.Null(session.FindMetaValue("missing"));
    }

    [Fact]
    public void Account_RoundTrip_ReadsBackWhatWasWritten()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var account = new Account { Iban = "NL00TEST0000000001", Currency = "EUR", Owner = AccountOwner.Partner, Level = AccountLevel.AmountsAndCategories };

        session.AddAccount(account);

        Assert.True(account.Id > 0);
        var found = session.FindAccount("NL00TEST0000000001", "EUR");
        Assert.NotNull(found);
        Assert.Equal(account.Id, found.Id);
        Assert.Equal(AccountOwner.Partner, found.Owner);
        Assert.Equal(AccountLevel.AmountsAndCategories, found.Level);
        Assert.Null(session.FindAccount("NL00TEST0000000009", "EUR"));
        Assert.Equal([account.Id], session.ListAccounts().Select(item => item.Id).ToList());
    }

    [Fact]
    public void Transaction_RoundTrip_KeepsQuotesAndNulls()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var account = new Account { Iban = "NL00TEST0000000001", Currency = "EUR" };
        session.AddAccount(account);
        var transaction = new Transaction
        {
            AccountId = account.Id,
            DedupKey = "V:1",
            ContentHash = "abc",
            BookingDate = new DateOnly(2026, 1, 2),
            AmountCents = -4217,
            Description = "Jane \"Example\" O'Brien",
        };

        session.AddTransaction(transaction);

        var found = session.FindTransaction(account.Id, "V:1");
        Assert.NotNull(found);
        Assert.Equal("Jane \"Example\" O'Brien", found.Description);
        Assert.Null(found.ValueDate);
        Assert.Null(found.BalanceAfterCents);
        Assert.Null(found.CounterpartyIban);
        Assert.Null(session.FindTransaction(account.Id, "V:2"));
    }

    [Fact]
    public void AddTransaction_SameKeyTwice_RefusesTheSecond()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var account = new Account { Iban = "NL00TEST0000000001", Currency = "EUR" };
        session.AddAccount(account);
        var transaction = new Transaction { AccountId = account.Id, DedupKey = "V:1", ContentHash = "abc", BookingDate = new DateOnly(2026, 1, 2), AmountCents = 1 };
        session.AddTransaction(transaction);

        Assert.Throws<SqliteException>(() => session.AddTransaction(new Transaction { AccountId = account.Id, DedupKey = "V:1", ContentHash = "abd", BookingDate = new DateOnly(2026, 1, 2), AmountCents = 2 }));
    }

    [Fact]
    public void AddTransaction_WithAnUnknownAccount_IsRefused()
    {
        // Guards the default: the app's SQLite package reports foreign_keys = 1 on a plain
        // connection, so no PRAGMA is needed and a payment cannot point at a missing account.
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var transaction = new Transaction { AccountId = 999, DedupKey = "V:1", ContentHash = "abc", BookingDate = new DateOnly(2026, 1, 2), AmountCents = 1 };

        Assert.Throws<SqliteException>(() => session.AddTransaction(transaction));
    }

    [Fact]
    public void BeginTransaction_WithoutCommit_RollsBack()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();

        using (var transaction = session.BeginTransaction())
        {
            session.AddAccount(new Account { Iban = "NL00TEST0000000001", Currency = "EUR" });
        }

        Assert.Null(session.FindAccount("NL00TEST0000000001", "EUR"));
    }

    [Fact]
    public void SetMonthlyBalance_WithALaterDate_Wins()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var account = new Account { Iban = "NL00TEST0000000001", Currency = "EUR" };
        session.AddAccount(account);
        session.SetMonthlyBalance(new MonthlyBalance { AccountId = account.Id, Month = "2026-01", BalanceDate = new DateOnly(2026, 1, 15), BalanceCents = 100 });

        session.SetMonthlyBalance(new MonthlyBalance { AccountId = account.Id, Month = "2026-01", BalanceDate = new DateOnly(2026, 1, 10), BalanceCents = 50 });
        session.SetMonthlyBalance(new MonthlyBalance { AccountId = account.Id, Month = "2026-01", BalanceDate = new DateOnly(2026, 1, 20), BalanceCents = 200 });

        var balance = Assert.Single(session.ListMonthlyBalances(account.Id));
        Assert.Equal(new DateOnly(2026, 1, 20), balance.BalanceDate);
        Assert.Equal(200, balance.BalanceCents);
    }

    [Fact]
    public void ListBalanceRows_WithPayments_ReadsDateAmountAndBalance()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var account = new Account { Iban = "NL00TEST0000000001", Currency = "EUR" };
        session.AddAccount(account);
        session.AddTransaction(new Transaction { AccountId = account.Id, DedupKey = "V:1", ContentHash = "abc", BookingDate = new DateOnly(2026, 1, 2), AmountCents = 100000, BalanceAfterCents = 100000, Volgnr = "1" });
        session.AddTransaction(new Transaction { AccountId = account.Id, DedupKey = "V:2", ContentHash = "def", BookingDate = new DateOnly(2026, 1, 5), AmountCents = -4217 });

        var rows = session.ListBalanceRows(account.Id);

        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2026, 1, 2), rows[0].Date);
        Assert.Equal(100000, rows[0].AmountCents);
        Assert.Equal(100000, rows[0].BalanceAfterCents);
        Assert.Equal(1L, rows[0].Sequence);
        Assert.Equal(new DateOnly(2026, 1, 5), rows[1].Date);
        Assert.Null(rows[1].BalanceAfterCents);
        Assert.Null(rows[1].Sequence);
    }

    [Fact]
    public void ClearHiddenDetailsAndDeleteTransactions_TouchOnlyTheChosenAccount()
    {
        var vault = NewVault();
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var one = new Account { Iban = "NL00TEST0000000001", Currency = "EUR" };
        var two = new Account { Iban = "NL00TEST0000000002", Currency = "EUR" };
        session.AddAccount(one);
        session.AddAccount(two);
        foreach (var account in new[] { one, two })
        {
            session.AddTransaction(new Transaction { AccountId = account.Id, DedupKey = "V:1", ContentHash = "abc", BookingDate = new DateOnly(2026, 1, 2), AmountCents = 1, Description = "text" });
        }

        session.ClearHiddenDetails(one.Id);
        Assert.Null(session.ListTransactions(one.Id)[0].Description);
        Assert.Equal("text", session.ListTransactions(two.Id)[0].Description);

        session.DeleteTransactions(one.Id);
        Assert.Empty(session.ListTransactions(one.Id));
        Assert.Single(session.ListTransactions(two.Id));
    }
}
