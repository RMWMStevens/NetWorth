namespace NetWorth.App;

/// <summary>A line of the fixed costs table.</summary>
public sealed record FixedCostRow(
    string Payee,
    string Category,
    string Account,
    string Day,
    string Change,
    bool IsMore,
    bool IsLess,
    string PerMonth,
    string PerYear);
