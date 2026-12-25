namespace NetWorth.App;

/// <summary>A fixed cost still expected this month.</summary>
public sealed record UpcomingCostRow(string Day, string Payee, string Amount);
