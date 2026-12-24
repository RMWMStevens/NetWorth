namespace NetWorth.App;

/// <summary>
/// One line of the balances on 1 January. <see cref="DataUpTo"/> is filled only when the account's
/// data stops before that day, so the balance may be old.
/// </summary>
public sealed record JanuaryRow(string Name, string OwnerName, string DataUpTo, string Balance);
