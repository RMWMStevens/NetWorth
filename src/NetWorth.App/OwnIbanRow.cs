namespace NetWorth.App;

/// <summary>
/// One row of the own accounts without a bank file: the typed IBAN and name, whose it is, the
/// payments to or from it, and the name a screen reader announces for the row.
/// </summary>
public sealed record OwnIbanRow(string Iban, string Name, string Owner, string Payments, string AutomationName);
