using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>Adds made-up accounts and payments straight to a vault, for dates the test decides.</summary>
internal static class MadeUpPayments
{
    public static Account AddAccount(this VaultSession session, int number, AccountOwner owner = AccountOwner.Me, AccountLevel level = AccountLevel.Everything)
    {
        var account = new Account { Iban = FakeData.Account(number), Currency = "EUR", Owner = owner, Level = level };
        session.AddAccount(account);
        return account;
    }

    public static void Pay(this VaultSession session, Account account, DateOnly date, long cents, Category? category = null, string? payee = "Winkel Voorbeeld", string? otherIban = null, string? description = null, long? balanceAfterCents = null)
    {
        var transaction = new Transaction
        {
            AccountId = account.Id,
            DedupKey = Guid.NewGuid().ToString("N"),
            ContentHash = "made-up",
            BookingDate = date,
            AmountCents = cents,
            BalanceAfterCents = balanceAfterCents,
            CounterpartyName = payee,
            CounterpartyIban = otherIban,
            Description = description,
        };
        session.AddTransaction(transaction);
        if (category is { } picked)
        {
            session.SetManualCategory(transaction.Id, picked);
        }
    }
}
