using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// One imported payment. Dates are stored as text (yyyy-MM-dd), amounts as whole cents, so EF Core
/// can map the same table later without a data change. What the account's level hides stays null.
/// </summary>
public sealed class Transaction
{
    public long Id { get; set; }

    public required long AccountId { get; set; }

    public required string DedupKey { get; set; }

    public required string ContentHash { get; set; }

    public required DateOnly BookingDate { get; set; }

    public DateOnly? ValueDate { get; set; }

    public required long AmountCents { get; set; }

    public long? BalanceAfterCents { get; set; }

    public string? Volgnr { get; set; }

    public string? CounterpartyIban { get; set; }

    public string? CounterpartyName { get; set; }

    public string? CreditorId { get; set; }

    public string? Description { get; set; }

    /// <summary>The category a correction gave this one payment; null while no correction touches it. A rule never overrules it.</summary>
    public Category? ManualCategory { get; set; }

    /// <summary>
    /// The category saved with the row: the one a Trade Republic row type settles, or else the one
    /// computed at a level that hides the texts, so that level can still show categories. A rule
    /// never overrules it.
    /// </summary>
    public Category? SavedCategory { get; set; }
}
