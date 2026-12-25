namespace NetWorth.App;

/// <summary>
/// One row of the own accounts without a bank file: the typed IBAN, the same as shown, the name,
/// whose it is, the payments to or from it, and what a screen reader announces for the row.
/// </summary>
public sealed record OwnIbanRow(string Iban, string IbanText, string Name, string Owner, string Payments, string AutomationName);
