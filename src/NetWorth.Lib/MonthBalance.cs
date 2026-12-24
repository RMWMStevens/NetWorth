namespace NetWorth.Lib;

/// <summary>The balance of an account at the end of a month. The month is text (yyyy-MM), so months sort as text.</summary>
public sealed record MonthBalance(string Month, long BalanceCents);
