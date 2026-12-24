namespace NetWorth.App;

/// <summary>One point of the net worth chart: a month (yyyy-MM) and the total in whole cents.</summary>
public sealed record ChartPoint(string Month, long Cents);
