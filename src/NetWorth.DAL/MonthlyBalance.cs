namespace NetWorth.DAL;

/// <summary>
/// The balance of an account at the end of a month, for an account whose level saves no payments.
/// The date of the row the balance comes from decides which of two imports wins: the later one.
/// </summary>
public sealed class MonthlyBalance
{
    public required long AccountId { get; set; }

    /// <summary>The month as yyyy-MM.</summary>
    public required string Month { get; set; }

    public required DateOnly BalanceDate { get; set; }

    public required long BalanceCents { get; set; }
}
