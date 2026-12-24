namespace NetWorth.Lib;

/// <summary>One account's balances per month, with the share a person filter counts of them.</summary>
public sealed record AccountSeries(IReadOnlyList<MonthBalance> Balances, double Share);
