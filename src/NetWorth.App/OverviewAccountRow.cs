namespace NetWorth.App;

/// <summary>
/// One line of the overview table, an account or a value typed by hand: its
/// owner, how far the data goes and its balance. IsBehind marks a euro account whose data stops
/// more than 14 days before the newest euro account, so its date shows amber.
/// </summary>
public sealed record OverviewAccountRow(string Name, string OwnerName, string DataUpTo, string Balance, bool IsBehind = false);
