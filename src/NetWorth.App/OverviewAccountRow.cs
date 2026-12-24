namespace NetWorth.App;

/// <summary>One account in the overview table: its IBAN, owner, how far the data goes and its balance.</summary>
public sealed record OverviewAccountRow(string Iban, string OwnerName, string DataUpTo, string Balance);
