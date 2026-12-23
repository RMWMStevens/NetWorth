namespace NetWorth.Lib;

/// <summary>One row of a Rabobank CSV export, read by column name. Amounts are whole cents.</summary>
public sealed record RabobankRow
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

    /// <summary>The three description columns joined, null when all three are empty.</summary>
    public string? Description { get; init; }
}
