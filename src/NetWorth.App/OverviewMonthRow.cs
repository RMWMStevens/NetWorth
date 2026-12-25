namespace NetWorth.App;

/// <summary>
/// One row of the table next to the net worth chart: the month, the amount of each band and the
/// total. The band cells are four, in the bands' fixed order; a band that is not there gives an
/// empty cell, so the columns line up with the header.
/// </summary>
public sealed record OverviewMonthRow(string Month, IReadOnlyList<string> BandAmounts, string Total);
