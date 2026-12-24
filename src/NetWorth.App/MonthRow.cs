namespace NetWorth.App;

/// <summary>One row of the table next to the chart: a month in the words of the current language, and its total.</summary>
public sealed record MonthRow(string Month, string Amount);
