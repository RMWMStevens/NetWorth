namespace NetWorth.Lib;

/// <summary>A payment that costs money, as the search for fixed costs reads it. The cost is positive.</summary>
public sealed record CostPayment(long Id, long AccountId, PaymentFields Fields, DateOnly Date, long CostCents);
