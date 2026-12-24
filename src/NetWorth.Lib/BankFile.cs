namespace NetWorth.Lib;

/// <summary>The rows of one file and the bank that made it.</summary>
public sealed record BankFile(Bank Bank, IReadOnlyList<ImportRow> Rows);
