namespace NetWorth.Lib;

/// <summary>A payment as the forecast reads it, with the whole amount whatever the person filter is.</summary>
public sealed record ForecastPayment(long Id, long AccountId, PaymentFields Fields, DateOnly Date, long AmountCents, FlowKind Kind);
