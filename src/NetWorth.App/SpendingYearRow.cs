namespace NetWorth.App;

/// <summary>One row of the twelve-month table: a category or the total, twelve month amounts and their sum.</summary>
public sealed record SpendingYearRow(string Name, IReadOnlyList<string> Cells, string Total, bool IsTotal);
