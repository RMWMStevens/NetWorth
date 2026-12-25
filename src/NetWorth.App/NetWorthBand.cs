using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// One band of the stacked net worth chart: a group of accounts or typed values (house, savings,
/// current, investments), its colour, its amount now for the label, and its total per month. The
/// points of every band sit on the same months, so the chart stacks them.
/// </summary>
public sealed record NetWorthBand(string Name, string Amount, string ColorKey, IReadOnlyList<MonthBalance> Points);
