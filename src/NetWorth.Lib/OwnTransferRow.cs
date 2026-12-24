namespace NetWorth.Lib;

/// <summary>One side of a possible own transfer, for <see cref="OwnTransferLinks"/>.</summary>
public sealed record OwnTransferRow(long Id, long AccountId, long AmountCents, DateOnly BookingDate, string? CounterpartyIban);
