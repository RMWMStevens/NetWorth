namespace NetWorth.DAL;

/// <summary>
/// An account of the household that has no bank file: its IBAN as <c>Ibans.KeyOf</c> gives it, and
/// the name typed for it, empty when none was typed.
/// </summary>
public sealed record OwnIban(string Iban, string Name);
