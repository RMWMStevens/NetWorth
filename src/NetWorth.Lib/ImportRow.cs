namespace NetWorth.Lib;

/// <summary>One row of a bank export, read by column name. Amounts are whole cents.</summary>
public sealed record ImportRow
{
    public required string Iban { get; init; }

    public required string Currency { get; init; }

    /// <summary>The sequence number, null when the column is absent or the row leaves it empty.</summary>
    public string? Volgnr { get; init; }

    public required DateOnly BookingDate { get; init; }

    public DateOnly? ValueDate { get; init; }

    public required long AmountCents { get; init; }

    public long? BalanceAfterCents { get; init; }

    public string? CounterpartyIban { get; init; }

    public string? CounterpartyName { get; init; }

    public string? CreditorId { get; init; }

    /// <summary>For Rabobank the three description columns joined, null when all three are empty.</summary>
    public string? Description { get; init; }

    /// <summary>The bank's own id of the row (Trade Republic), null when the file has none.</summary>
    public string? TransactionId { get; init; }

    /// <summary>The category the row's type alone settles (a Trade Republic trade or dividend), else null.</summary>
    public Category? FixedCategory { get; init; }
}
