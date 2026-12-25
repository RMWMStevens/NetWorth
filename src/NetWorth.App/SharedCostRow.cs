namespace NetWorth.App;

/// <summary>One category the joint accounts paid for: its part of all their costs, and the amount.</summary>
public sealed record SharedCostRow(string Name, double Part, string Amount);
