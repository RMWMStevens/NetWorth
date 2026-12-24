namespace NetWorth.Lib;

/// <summary>One payment as the totals count it: its date, its category and the counted amount.</summary>
public readonly record struct Flow(DateOnly Date, Category? Category, long AmountCents);
