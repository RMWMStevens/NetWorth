namespace NetWorth.App;

/// <summary>One month of a bar chart: the filled bar, and the wider outlined bar behind it when it has one.</summary>
public sealed record MonthBar(string Month, long Cents, long? OutlineCents = null);
