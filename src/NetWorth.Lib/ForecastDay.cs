namespace NetWorth.Lib;

/// <summary>The expected balance at the end of a day.</summary>
public sealed record ForecastDay(DateOnly Date, long BalanceCents);
