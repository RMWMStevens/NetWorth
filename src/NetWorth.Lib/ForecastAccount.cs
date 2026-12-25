namespace NetWorth.Lib;

/// <summary>
/// An account the forecast may count: its latest balance, how far its payments go, the share the
/// person filter counts of it and the IBAN keys a transfer to it shows.
/// </summary>
public sealed record ForecastAccount(long Id, double Share, long BalanceCents, DateOnly DataUpTo, IReadOnlyList<string> IbanKeys);
