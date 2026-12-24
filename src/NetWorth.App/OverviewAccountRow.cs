namespace NetWorth.App;

/// <summary>
/// One line of the overview table, an account (named by its IBAN) or a value typed by hand: its
/// owner, how far the data goes and its balance.
/// </summary>
public sealed record OverviewAccountRow(string Name, string OwnerName, string DataUpTo, string Balance);
