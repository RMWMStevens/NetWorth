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

    public Bank Bank { get; set; }

    /// <summary>
    /// The IBAN money is sent to, for an account whose files do not name it (Trade Republic), so a
    /// transfer to it counts as an own transfer. Null when not typed in.
    /// </summary>
    public string? TransferIban { get; set; }

    /// <summary>The name the user gave the account, or null. Screens show it instead of the IBAN.</summary>
    public string? Name { get; set; }

    public AccountKind Kind { get; set; }

    /// <summary>How far the imported files' data goes for this account, or null when no file covered it yet.</summary>
    public DateOnly? FileDataUpTo { get; set; }
}
