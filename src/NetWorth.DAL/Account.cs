using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>An account the app knows: its IBAN and currency, its owner and what the household sees.</summary>
public sealed class Account
{
    public long Id { get; set; }

    public required string Iban { get; set; }

    public required string Currency { get; set; }

    public AccountOwner Owner { get; set; }

    public AccountLevel Level { get; set; }
}
