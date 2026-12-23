namespace NetWorth.Lib;

/// <summary>One stored payment, as the balance check reads it.</summary>
public sealed record BalanceRow(DateOnly Date, long AmountCents, long? BalanceAfterCents, long? Sequence, long Id);
