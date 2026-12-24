namespace NetWorth.Lib;

/// <summary>The fields of a payment the categorization reads. What the account's level hides is null.</summary>
public sealed record PaymentFields(string? CounterpartyIban, string? CounterpartyName, string? CreditorId, string? Description);
